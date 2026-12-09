using SkillHub.Domain.Model;

namespace SkillHub.Domain.Registry.Index;

/// <summary>index.json 的一個套件（contracts/index.md Package）。</summary>
public sealed record IndexPackage(CliTarget Cli, string Url, string Sha256, long Size);

/// <summary>下架資訊（contracts/index.md Version.deprecation）。</summary>
public sealed record IndexDeprecation(string Reason, DateTimeOffset DeprecatedAt);

/// <summary>index.json 的一個版本（contracts/index.md Version）。</summary>
public sealed record IndexVersion(
    SemVersion Version,
    IndexDeprecation? Deprecation,
    IReadOnlyList<CliTarget> Targets,
    IReadOnlyList<KeyValuePair<CliTarget, string>> MinCli,
    DateTimeOffset PublishedAt,
    IReadOnlyList<IndexPackage> Packages)
{
    public bool Prerelease => Version.IsPreRelease;

    public bool Deprecated => Deprecation is not null;
}

/// <summary>index.json 的一份 Skill（contracts/index.md Skill）。</summary>
public sealed record IndexSkill(
    string Name,
    string Description,
    string Owner,
    bool Stale,
    bool AllDeprecated,
    DateTimeOffset LastPublishedAt,
    IReadOnlyList<IndexVersion> Versions);

/// <summary>index.json（contracts/index.md，data-model RegistryIndex）。</summary>
public sealed record RegistryIndex(DateOnly AsOf, IReadOnlyList<IndexSkill> Skills)
{
    public const string SchemaVersion = "1.0";

    public const int StaleAfterDays = 180;

    public const string FileName = "index.json";

    /// <summary>放 index.json 的固定 Release tag（contracts/index.md「位置」）。</summary>
    public const string ReleaseTag = "registry-index";
}
