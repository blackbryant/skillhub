using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry;

/// <summary>Skill tag「<c>&lt;name&gt;@&lt;version&gt;</c>」（data-model SkillTag）。</summary>
public sealed class SkillTag
{
    private SkillTag(string name, SemVersion version)
    {
        Name = name;
        Version = version;
    }

    public string Name { get; }

    public SemVersion Version { get; }

    /// <summary>版本帶有 <c>+build</c>：可以解析，但 publish 要回 SH-E322。</summary>
    public bool HasBuild => Version.HasBuild;

    /// <summary>以第一個 <c>@</c> 分割；名稱或版本不合法時回傳 null（不是 Skill tag，略過不報錯）。</summary>
    public static SkillTag? TryParse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0)
        {
            return null;
        }

        var name = text[..at];
        if (!FieldPatterns.IsValidName(name))
        {
            return null;
        }

        var version = SemVersion.TryParse(text[(at + 1)..]);
        return version is null ? null : new SkillTag(name, version);
    }

    public override string ToString() => $"{Name}@{Version}";
}
