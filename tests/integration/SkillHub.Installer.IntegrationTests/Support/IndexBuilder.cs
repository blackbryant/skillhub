using System.Security.Cryptography;
using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>T005：以 C# 物件產生 003 格式的 index.json（含預發布、下架）。</summary>
public sealed class IndexBuilder
{
    private readonly SortedDictionary<string, SkillSpec> _skills = new(StringComparer.Ordinal);

    public sealed record PackageSpec(CliTarget Cli, string Url, string Sha256, long Size);

    public sealed record VersionSpec(string Version, IReadOnlyList<CliTarget> Targets, bool Deprecated, string? Reason, IReadOnlyDictionary<CliTarget, string> MinCli, List<PackageSpec> Packages);

    public sealed record SkillSpec(string Name, string Description, string Owner, List<VersionSpec> Versions);

    public VersionSpec AddVersion(string skill, string version, IReadOnlyList<CliTarget> targets, bool deprecated = false, string? reason = null, IReadOnlyDictionary<CliTarget, string>? minCli = null)
    {
        if (!_skills.TryGetValue(skill, out var spec))
        {
            spec = new SkillSpec(skill, $"{skill} 測試用說明", "@example-org/team-a", []);
            _skills[skill] = spec;
        }

        var v = new VersionSpec(version, targets, deprecated, reason, minCli ?? new Dictionary<CliTarget, string>(), []);
        spec.Versions.Add(v);
        return v;
    }

    public byte[] Build(string schemaVersion = "1.0") => DeterministicJson.Write(json =>
    {
        json.WriteStartObject();
        json.WriteString("schemaVersion", schemaVersion);
        json.WriteString("asOf", "2026-12-09");
        json.WriteNumber("staleAfterDays", 180);
        json.WriteStartArray("skills");
        foreach (var skill in _skills.Values)
        {
            var versions = skill.Versions.OrderBy(v => SemVersion.TryParse(v.Version)!, Comparer<SemVersion>.Create((a, b) => a.CompareTo(b))).ToList();
            json.WriteStartObject();
            json.WriteString("name", skill.Name);
            json.WriteString("description", skill.Description);
            json.WriteString("owner", skill.Owner);
            json.WriteBoolean("stale", false);
            json.WriteBoolean("allDeprecated", versions.All(v => v.Deprecated));
            json.WriteString("lastPublishedAt", "2026-12-01T00:00:00Z");
            json.WriteStartArray("versions");
            foreach (var v in versions)
            {
                WriteVersion(json, v);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    });

    private static void WriteVersion(Utf8JsonWriter json, VersionSpec v)
    {
        json.WriteStartObject();
        json.WriteString("version", v.Version);
        json.WriteBoolean("prerelease", v.Version.Contains('-', StringComparison.Ordinal));
        json.WriteBoolean("deprecated", v.Deprecated);
        if (v.Deprecated)
        {
            json.WriteStartObject("deprecation");
            json.WriteString("reason", v.Reason ?? "測試下架");
            json.WriteString("deprecatedAt", "2026-12-05T00:00:00Z");
            json.WriteEndObject();
        }
        else
        {
            json.WriteNull("deprecation");
        }

        json.WriteStartArray("targets");
        foreach (var t in v.Targets)
        {
            json.WriteStringValue(t.ToValue());
        }

        json.WriteEndArray();
        json.WriteStartObject("minCli");
        foreach (var (cli, min) in v.MinCli.OrderBy(m => m.Key))
        {
            json.WriteString(cli.ToValue(), min);
        }

        json.WriteEndObject();
        json.WriteString("publishedAt", "2026-12-01T00:00:00Z");
        json.WriteStartArray("packages");
        foreach (var p in v.Packages.OrderBy(p => p.Cli.ToValue(), StringComparer.Ordinal))
        {
            json.WriteStartObject();
            json.WriteString("cli", p.Cli.ToValue());
            json.WriteString("url", p.Url);
            json.WriteString("sha256", p.Sha256);
            json.WriteNumber("size", p.Size);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    public static string Sha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}

/// <summary>官方 Registry 位置的假 Registry：發佈版本（打包 002 快照）並提供 index.json。</summary>
public sealed class TestRegistry
{
    public const string IndexUrl = "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json";
    public const string DownloadPrefix = "https://github.com/blackbryant/skillhub/releases/download/";
    public const string AssetHost = "https://release-assets.githubusercontent.com/github-production-release-asset/";

    private readonly IndexBuilder _index = new();

    public FakeRegistry Http { get; } = new();

    public Dictionary<string, byte[]> Packages { get; } = new(StringComparer.Ordinal);

    public static string PackageUrl(string skill, string version, CliTarget cli) =>
        $"{DownloadPrefix}{skill}%40{version}/{skill}-{version}-{cli.ToValue()}.zip";

    /// <param name="snapshot">002 快照資料夾名稱（預設與 Skill 同名）。</param>
    /// <param name="redirect">像 GitHub 一樣先 302 到 release-assets.githubusercontent.com。</param>
    /// <param name="package">取代某個 CLI 的套件內容（index 記錄的是取代後的 sha256 與大小）。</param>
    public TestRegistry Publish(
        string skill,
        string version,
        CliTarget[] targets,
        string? snapshot = null,
        bool deprecated = false,
        string? reason = null,
        IReadOnlyDictionary<CliTarget, string>? minCli = null,
        bool redirect = false,
        Func<CliTarget, byte[]?>? package = null)
    {
        var spec = _index.AddVersion(skill, version, targets, deprecated, reason, minCli);
        foreach (var cli in targets)
        {
            var zip = package?.Invoke(cli) ?? PackageBuilder.Build(snapshot ?? skill, skill, cli);
            var url = PackageUrl(skill, version, cli);
            Packages[url] = zip;
            if (redirect)
            {
                var asset = $"{AssetHost}{Guid.NewGuid():N}?sig=not-a-real-signature";
                Http.Redirect(url, asset).Serve(asset, zip);
            }
            else
            {
                Http.Serve(url, zip);
            }

            spec.Packages.Add(new IndexBuilder.PackageSpec(cli, url, IndexBuilder.Sha256(zip), zip.Length));
        }

        return this;
    }

    public TestRegistry ServeIndex(string schemaVersion = "1.0")
    {
        Http.Serve(IndexUrl, _index.Build(schemaVersion));
        return this;
    }
}
