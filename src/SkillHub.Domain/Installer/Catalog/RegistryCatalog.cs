using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Domain.Installer.Catalog;

/// <summary>003 index.json 的讀取端模型（research R16）。欄位與 003 contracts/index.md 相同。</summary>
public sealed record RegistryCatalog(string SchemaVersion, IReadOnlyList<CatalogSkill> Skills)
{
    public CatalogSkill? Find(string name) => Skills.FirstOrDefault(s => s.Name == name);
}

public sealed record CatalogSkill(
    string Name,
    string Description,
    string Owner,
    bool Stale,
    bool AllDeprecated,
    IReadOnlyList<CatalogVersion> Versions)
{
    public CatalogVersion? Find(SemVersion version) => Versions.FirstOrDefault(v => v.Version.CompareTo(version) == 0);
}

public sealed record CatalogDeprecation(string Reason, string DeprecatedAt);

public sealed record CatalogVersion(
    SemVersion Version,
    bool Prerelease,
    bool Deprecated,
    CatalogDeprecation? Deprecation,
    IReadOnlyList<CliTarget> Targets,
    IReadOnlyDictionary<CliTarget, string> MinCli,
    string PublishedAt,
    IReadOnlyList<CatalogPackage> Packages)
{
    /// <summary>正式且未下架（data-model §4 的 GA）。</summary>
    public bool IsGa => !Version.IsPreRelease && !Deprecated;

    public bool Supports(CliTarget cli) => Targets.Contains(cli);

    public CatalogPackage? Package(CliTarget cli) => Packages.FirstOrDefault(p => p.Cli == cli);

    public string? MinCliFor(CliTarget cli) => MinCli.TryGetValue(cli, out var v) ? v : null;
}

public sealed record CatalogPackage(CliTarget Cli, string Url, string Sha256, long Size);
