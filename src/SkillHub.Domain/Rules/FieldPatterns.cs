using System.Text.RegularExpressions;

namespace SkillHub.Domain.Rules;

/// <summary>research R6 的欄位格式。只用 [0-9]，不用 \d，避免接受全形或其他 Unicode 數字。</summary>
public static class FieldPatterns
{
    public const int NameMaxLength = 64;
    public const int DescriptionMaxLength = 200;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly Regex Name = new("^[a-z0-9]+(-[a-z0-9]+)*$", Options, Timeout);

    // semver.org 官方 SemVer 2.0.0 regex（\d 改為 [0-9]）
    private static readonly Regex SemVer = new(
        @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)" +
        @"(?:-((?:0|[1-9][0-9]*|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*))*))?" +
        @"(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$",
        Options,
        Timeout);

    private static readonly Regex Owner = new("^@[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", Options, Timeout);

    private static readonly Regex PersonalAccount = new("^@[A-Za-z0-9][A-Za-z0-9-]*$", Options, Timeout);

    private static readonly Regex MinCliVersion = new(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*))?$", Options, Timeout);

    public static bool IsValidName(string value) => value.Length is >= 1 and <= NameMaxLength && Name.IsMatch(value);

    public static bool IsValidVersion(string value) => SemVer.IsMatch(value);

    /// <summary>以同一個 SemVer regex 取出各段（003 SemVersion 共用，不另寫規則）。結尾換行不接受。</summary>
    public static bool TryMatchSemVer(string value, out SemVerParts parts)
    {
        parts = default;
        if (value.EndsWith('\n'))
        {
            return false;
        }

        var match = SemVer.Match(value);
        if (!match.Success)
        {
            return false;
        }

        parts = new SemVerParts(
            match.Groups[1].Value,
            match.Groups[2].Value,
            match.Groups[3].Value,
            match.Groups[4].Success ? match.Groups[4].Value : null,
            match.Groups[5].Success ? match.Groups[5].Value : null);
        return true;
    }

    public static bool IsValidOwner(string value) => Owner.IsMatch(value);

    /// <summary>看起來是個人帳號（<c>@alice</c>，沒有 <c>/團隊</c>）。</summary>
    public static bool IsPersonalAccount(string value) => PersonalAccount.IsMatch(value);

    public static bool IsValidMinCliVersion(string value) => MinCliVersion.IsMatch(value);

    /// <summary>以 Unicode code point 計數（research R6）。</summary>
    public static int CodePointLength(string value) => value.EnumerateRunes().Count();
}

/// <summary>SemVer regex 的各段原文。</summary>
public readonly record struct SemVerParts(string Major, string Minor, string Patch, string? PreRelease, string? Build);
