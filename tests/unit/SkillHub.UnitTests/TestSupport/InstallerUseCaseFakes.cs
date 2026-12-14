using System.Text;
using System.Text.Json;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.TestSupport;

// 004 安裝器 use case 測試共用的記憶體 port（由 InstallPlannerTests 移出，US3 的 update／uninstall 測試共用）

internal sealed class FixedLocator(RepoLocation? location) : IRepoLocator
{
    public RepoLocation? Locate(string startDirectory) => location;
}

internal sealed class EmptyConfig : IConfigSource
{
    public Task<ConfigFiles> ReadAsync(string? repoRoot, CancellationToken cancellationToken) =>
        Task.FromResult(new ConfigFiles(new ConfigFile("組織設定", null), new ConfigFile("使用者設定", null), repoRoot is null ? null : new ConfigFile("專案設定", null)));
}

internal sealed class NoopLock : IWriteLock
{
    public Task<IDisposable?> TryAcquireAsync(string gitDir, CancellationToken cancellationToken) => Task.FromResult<IDisposable?>(new Releaser());

    private sealed class Releaser : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

internal sealed class BusyLock : IWriteLock
{
    public Task<IDisposable?> TryAcquireAsync(string gitDir, CancellationToken cancellationToken) => Task.FromResult<IDisposable?>(null);
}

internal sealed class NoIndexCache : IIndexCache
{
    public Task<CachedIndex?> LoadAsync(RegistrySource source, CancellationToken cancellationToken) => Task.FromResult<CachedIndex?>(null);

    public Task SaveAsync(RegistrySource source, byte[] content, DateTimeOffset fetchedAt, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class NoPackageCache : IPackageCache
{
    public Task<byte[]?> LoadAsync(RegistrySource source, string sha256, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

    public Task SaveAsync(RegistrySource source, string sha256, byte[] content, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task DeleteAsync(RegistrySource source, string sha256, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class FakeAudit : IAuditLog
{
    public List<AuditEntry> Entries { get; } = [];

    public bool Fail { get; set; }

    public Task<bool> AppendAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        if (Fail)
        {
            return Task.FromResult(false);
        }

        Entries.AddRange(entries);
        return Task.FromResult(true);
    }
}

/// <summary>套件內容＝一個識別字串；<see cref="FakeArchiveReader"/> 依此取出檔案。</summary>
internal sealed class FakeRegistryClient : IRegistryClient
{
    private readonly List<string> _versions = [];

    public Dictionary<string, PackageArchive> Archives { get; } = new(StringComparer.Ordinal);

    private readonly Dictionary<string, byte[]> _packages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);

    public bool Offline { get; set; }

    /// <summary>index 與套件請求的總次數（uninstall 不連網）。</summary>
    public int Calls { get; private set; }

    /// <param name="edit">發佈前修改某個 CLI 套件的檔案（路徑 → 內容）。</param>
    public FakeRegistryClient Publish(string version, bool withScripts = true, bool tamper = false, Action<CliTarget, Dictionary<string, byte[]>>? edit = null)
    {
        _versions.Add(version);
        foreach (var cli in Catalogs.All)
        {
            var key = $"pr-check-{version}-{cli.ToValue()}";
            var bytes = Encoding.UTF8.GetBytes(key);
            var folder = ManagedScope.SkillFolder(cli, "pr-check");
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [folder + "SKILL.md"] = Encoding.UTF8.GetBytes($"# {(cli == CliTarget.Claude ? "claude" : "agents")} {version}\n"),
            };
            if (withScripts)
            {
                files[folder + "scripts/check.ps1"] = Encoding.UTF8.GetBytes("Write-Host ok\n");
            }

            if (cli == CliTarget.Codex)
            {
                files[ManagedScope.AgentsMdBlockPath("pr-check")] = Encoding.UTF8.GetBytes("<!-- skillhub:pr-check -->\n# pr-check\n<!-- /skillhub:pr-check -->\n");
            }

            edit?.Invoke(cli, files);
            Archives[key] = new PackageArchive(files.Keys.Select(k => new PackageEntry(k, PackageEntryKind.File)).ToList(), files);
            var url = $"https://github.com/blackbryant/skillhub/releases/download/pr-check%40{version}/pr-check-{version}-{cli.ToValue()}.zip";
            _packages[url] = bytes;
            _hashes[url] = tamper ? new string('0', 64) : Sha256Hex.Of(bytes);
        }

        return this;
    }

    public Task<RegistryFetch> GetIndexAsync(RegistrySource source, CancellationToken cancellationToken)
    {
        Calls++;
        if (Offline)
        {
            return Task.FromResult(new RegistryFetch(RegistryFetchStatus.Failed, null, "離線"));
        }

        var index = DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", "1.0");
            json.WriteString("asOf", "2026-12-09");
            json.WriteNumber("staleAfterDays", 180);
            json.WriteStartArray("skills");
            if (_versions.Count > 0)
            {
                json.WriteStartObject();
                json.WriteString("name", "pr-check");
                json.WriteString("description", "x");
                json.WriteString("owner", "@o/t");
                json.WriteBoolean("stale", false);
                json.WriteBoolean("allDeprecated", false);
                json.WriteString("lastPublishedAt", "2026-12-01T00:00:00Z");
                json.WriteStartArray("versions");
                foreach (var version in _versions)
                {
                    WriteVersion(json, version);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        });
        return Task.FromResult(RegistryFetch.Ok(index));
    }

    private void WriteVersion(Utf8JsonWriter json, string version)
    {
        json.WriteStartObject();
        json.WriteString("version", version);
        json.WriteBoolean("prerelease", false);
        json.WriteBoolean("deprecated", false);
        json.WriteNull("deprecation");
        json.WriteStartArray("targets");
        foreach (var cli in Catalogs.All)
        {
            json.WriteStringValue(cli.ToValue());
        }

        json.WriteEndArray();
        json.WriteStartObject("minCli");
        json.WriteString("claude", "2.0");
        json.WriteEndObject();
        json.WriteString("publishedAt", "2026-12-01T00:00:00Z");
        json.WriteStartArray("packages");
        foreach (var cli in Catalogs.All)
        {
            var url = $"https://github.com/blackbryant/skillhub/releases/download/pr-check%40{version}/pr-check-{version}-{cli.ToValue()}.zip";
            json.WriteStartObject();
            json.WriteString("cli", cli.ToValue());
            json.WriteString("url", url);
            json.WriteString("sha256", _hashes[url]);
            json.WriteNumber("size", _packages[url].Length);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    public Task<RegistryFetch> GetPackageAsync(RegistrySource source, Uri url, long expectedSize, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(_packages.TryGetValue(url.AbsoluteUri, out var bytes) ? RegistryFetch.Ok(bytes) : new RegistryFetch(RegistryFetchStatus.NotFound, null, "404"));
    }
}

internal sealed class FakeArchiveReader(FakeRegistryClient registry) : IPackageArchiveReader
{
    public (PackageArchive? Archive, string? Error) Read(byte[] zip) =>
        registry.Archives.TryGetValue(Encoding.UTF8.GetString(zip), out var archive) ? (archive, null) : (null, "不是有效的 zip 檔");
}

/// <summary>三層設定的內容（null＝檔案不存在）。</summary>
internal sealed class StaticConfig(string? org = null, string? user = null, string? project = null) : IConfigSource
{
    public string? ReadRepoRoot { get; private set; } = "未讀取";

    public Task<ConfigFiles> ReadAsync(string? repoRoot, CancellationToken cancellationToken)
    {
        ReadRepoRoot = repoRoot;
        return Task.FromResult(new ConfigFiles(
            new ConfigFile("組織設定", Bytes(org)),
            new ConfigFile("使用者設定", Bytes(user)),
            repoRoot is null ? null : new ConfigFile("專案設定", Bytes(project))));
    }

    private static byte[]? Bytes(string? text) => text is null ? null : Encoding.UTF8.GetBytes(text);
}
