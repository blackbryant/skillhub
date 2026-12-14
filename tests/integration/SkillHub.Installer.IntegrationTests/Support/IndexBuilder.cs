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

/// <summary>
/// 假 Registry（預設在官方位置）：發佈版本（打包 002 快照）並提供 index.json。
/// <c>githubApi</c> 時另外提供 GitHub Releases API 的路由（research R6）：<c>releases/tags/&lt;tag&gt;</c> 列出資產，
/// <c>releases/assets/&lt;id&gt;</c> 轉址到下載主機。
/// </summary>
public sealed class TestRegistry
{
    public const string IndexUrl = "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json";
    public const string DownloadPrefix = "https://github.com/blackbryant/skillhub/releases/download/";
    public const string AssetHost = "https://release-assets.githubusercontent.com/github-production-release-asset/";

    private readonly IndexBuilder _index = new();
    private readonly string _prefix;
    private readonly bool _githubApi;
    private readonly SortedDictionary<string, List<(long Id, string Name)>> _releases = new(StringComparer.Ordinal);
    private long _nextAssetId = 1000;

    public TestRegistry(FakeRegistry? http = null, string downloadPrefix = DownloadPrefix, bool githubApi = false)
    {
        Http = http ?? new FakeRegistry();
        _prefix = downloadPrefix;
        _githubApi = githubApi;
    }

    public FakeRegistry Http { get; }

    public string Index => _prefix + "registry-index/index.json";

    public Dictionary<string, byte[]> Packages { get; } = new(StringComparer.Ordinal);

    public static string PackageUrl(string skill, string version, CliTarget cli) =>
        $"{DownloadPrefix}{skill}%40{version}/{skill}-{version}-{cli.ToValue()}.zip";

    public string UrlFor(string skill, string version, CliTarget cli) =>
        $"{_prefix}{skill}%40{version}/{skill}-{version}-{cli.ToValue()}.zip";

    /// <summary><c>https://api.github.com/repos/&lt;o&gt;/&lt;r&gt;/</c>。</summary>
    public string ApiRepoPrefix
    {
        get
        {
            var segments = new Uri(_prefix).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return $"https://api.github.com/repos/{segments[0]}/{segments[1]}/";
        }
    }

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
            var url = UrlFor(skill, version, cli);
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

            AddApiAsset($"{skill}%40{version}", $"{skill}-{version}-{cli.ToValue()}.zip", zip);
            spec.Packages.Add(new IndexBuilder.PackageSpec(cli, url, IndexBuilder.Sha256(zip), zip.Length));
        }

        return this;
    }

    public TestRegistry ServeIndex(string schemaVersion = "1.0")
    {
        var content = _index.Build(schemaVersion);
        Http.Serve(Index, content);
        AddApiAsset("registry-index", "index.json", content);
        return this;
    }

    private void AddApiAsset(string tag, string name, byte[] content)
    {
        if (!_githubApi)
        {
            return;
        }

        if (!_releases.TryGetValue(tag, out var assets))
        {
            assets = [];
            _releases[tag] = assets;
        }

        assets.RemoveAll(a => a.Name == name);
        var id = _nextAssetId++;
        assets.Add((id, name));
        var signed = $"{AssetHost}{id}?sig=not-a-real-signature";
        Http.Redirect($"{ApiRepoPrefix}releases/assets/{id}", signed).Serve(signed, content);
        var release = DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("tag_name", Uri.UnescapeDataString(tag));
            json.WriteStartArray("assets");
            foreach (var (assetId, assetName) in assets)
            {
                json.WriteStartObject();
                json.WriteNumber("id", assetId);
                json.WriteString("name", assetName);
                json.WriteString("browser_download_url", $"{_prefix}{tag}/{assetName}");
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        });
        Http.Serve($"{ApiRepoPrefix}releases/tags/{tag}", release);
    }
}
