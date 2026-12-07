using System.Globalization;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry;

/// <summary>SemVer 2.0.0 版本（data-model SemVersion）。比較依 §11 優先順序，<see cref="Build"/> 不參與比較。</summary>
public sealed class SemVersion : IComparable<SemVersion>
{
    private readonly string _text;

    private SemVersion(int major, int minor, int patch, IReadOnlyList<string> preRelease, string? build, string text)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        PreRelease = preRelease;
        Build = build;
        _text = text;
    }

    public int Major { get; }

    public int Minor { get; }

    public int Patch { get; }

    /// <summary>預發布識別碼（以 <c>.</c> 分隔）；正式版為空清單。</summary>
    public IReadOnlyList<string> PreRelease { get; }

    /// <summary><c>+</c> 之後的建置資訊；沒有時為 null。</summary>
    public string? Build { get; }

    public bool IsPreRelease => PreRelease.Count > 0;

    public bool HasBuild => Build is not null;

    /// <summary>共用 001 的 SemVer regex（<see cref="FieldPatterns.TryMatchSemVer"/>）；不合法或數字超出範圍時回傳 null。</summary>
    public static SemVersion? TryParse(string? text)
    {
        if (text is null || !FieldPatterns.TryMatchSemVer(text, out var parts))
        {
            return null;
        }

        if (!TryInt(parts.Major, out var major) || !TryInt(parts.Minor, out var minor) || !TryInt(parts.Patch, out var patch))
        {
            return null;
        }

        var pre = parts.PreRelease is null ? Array.Empty<string>() : parts.PreRelease.Split('.');
        return new SemVersion(major, minor, patch, pre, parts.Build, text);
    }

    public int CompareTo(SemVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var c = Major.CompareTo(other.Major);
        if (c == 0)
        {
            c = Minor.CompareTo(other.Minor);
        }

        if (c == 0)
        {
            c = Patch.CompareTo(other.Patch);
        }

        return c != 0 ? c : ComparePreRelease(PreRelease, other.PreRelease);
    }

    public override string ToString() => _text;

    private static int ComparePreRelease(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        // 正式版高於任何預發布版（§11.3）
        if (a.Count == 0 || b.Count == 0)
        {
            return b.Count.CompareTo(a.Count) switch { < 0 => -1, > 0 => 1, _ => 0 };
        }

        for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
        {
            var c = CompareIdentifier(a[i], b[i]);
            if (c != 0)
            {
                return c;
            }
        }

        return a.Count.CompareTo(b.Count);
    }

    private static int CompareIdentifier(string x, string y)
    {
        var xNumeric = x.All(char.IsAsciiDigit);
        var yNumeric = y.All(char.IsAsciiDigit);
        if (xNumeric && yNumeric)
        {
            // regex 已保證沒有前導零：位數多者較大，位數相同時逐字比較
            var byLength = x.Length.CompareTo(y.Length);
            return byLength != 0 ? byLength : Math.Sign(string.CompareOrdinal(x, y));
        }

        if (xNumeric != yNumeric)
        {
            return xNumeric ? -1 : 1;
        }

        return Math.Sign(string.CompareOrdinal(x, y));
    }

    private static bool TryInt(string digits, out int value) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
