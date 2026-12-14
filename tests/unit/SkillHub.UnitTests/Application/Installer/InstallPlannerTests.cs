using System.Text;
using System.Text.Json;
using SkillHub.Application.Installer;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Installer;

// 004 T035：InstallPlanner（經 InstallUseCase，以記憶體中的 port 執行）
public sealed class InstallPlannerTests
{
    private readonly InMemoryProjectFileSystem _fs = new();
    private readonly FakeRegistryClient _registry = new();
    private readonly FakeAudit _audit = new();

    private InstallUseCase UseCase() => new(new InstallerDependencies(
        new FixedLocator(_fs.Repo),
        _fs,
        new EmptyConfig(),
        new NoopLock(),
        _registry,
        new NoIndexCache(),
        new NoPackageCache(),
        new FakeArchiveReader(_registry),
        _audit,
        new InstantTimeProvider(),
        "0.0.0-test"));

    private Task<InstallerReport> Install(string targets, string? version = null, InstallMode codexMode = InstallMode.Native, bool force = false) =>
        UseCase().ExecuteAsync(
            new InstallRequest("pr-check", version is null ? null : Catalogs.S(version), targets.Split(',').Select(t => CliTargets.TryParse(t, out var c) ? c : throw new ArgumentException(t)).ToList(), codexMode, force, null),
            _fs.Root,
            CancellationToken.None);

    private LockFile Lock() => LockFileReader.Read(_fs.Files[_fs.Full("skillhub.lock.json")]).Lock!;

    private static UnitResult For(InstallerReport report, CliTarget cli) => report.Results.Single(r => r.Cli == cli);

    [Fact]
    public async Task Single_cli_writes_skill_folder_and_lock()
    {
        _registry.Publish("1.2.0");

        var report = await Install("claude");

        Assert.Empty(report.ErrorCodes);
        Assert.Equal(InstallAction.Installed, For(report, CliTarget.Claude).Action);
        Assert.Equal("# claude 1.2.0\n", _fs.Text(".claude/skills/pr-check/SKILL.md"));
        Assert.Equal("1.2.0", Lock().Find("pr-check", CliTarget.Claude)!.Version.ToString());
        Assert.Equal([".claude", ".claude/skills", ".claude/skills/pr-check", ".claude/skills/pr-check/scripts"], Lock().CreatedDirectories);
        Assert.Contains(report.Warnings.Concat(For(report, CliTarget.Claude).Warnings), w => w.Code == ErrorCodes.InstallMinCli);
    }

    [Fact]
    public async Task Multiple_clis_each_get_a_result()
    {
        _registry.Publish("1.2.0");

        var report = await Install("claude,antigravity");

        Assert.Equal([CliTarget.Claude, CliTarget.Antigravity], report.Results.Select(r => r.Cli));
        Assert.All(report.Results, r => Assert.Equal(InstallAction.Installed, r.Action));
    }

    [Fact]
    public async Task Codex_native_only_writes_agents_skill_folder()
    {
        _registry.Publish("1.2.0");

        await Install("codex");

        Assert.NotNull(_fs.Text(".agents/skills/pr-check/SKILL.md"));
        Assert.Null(_fs.Text(".skillhub/agents-md/pr-check.md"));
        Assert.Null(_fs.Text("AGENTS.md"));
        Assert.False(_fs.DirectoryExists(_fs.Full(".skillhub")));
    }

    [Fact]
    public async Task Codex_agents_md_only_changes_agents_md_and_warns_about_scripts()
    {
        _registry.Publish("1.2.0");
        _fs.Put("AGENTS.md", "# 專案\n\n");

        var report = await Install("codex", codexMode: InstallMode.AgentsMd);

        var codex = For(report, CliTarget.Codex);
        Assert.Equal(InstallAction.Installed, codex.Action);
        Assert.Equal(["AGENTS.md"], codex.Files);
        Assert.Contains(codex.Warnings, w => w.Code == ErrorCodes.InstallAgentsMdOmitsScripts);
        Assert.StartsWith("# 專案\n\n<!-- skillhub:pr-check -->", _fs.Text("AGENTS.md"), StringComparison.Ordinal);
        Assert.False(_fs.DirectoryExists(_fs.Full(".agents")));
        Assert.Empty(Lock().CreatedDirectories);
        Assert.False(Lock().AgentsMd!.CreatedBySkillHub);
    }

    [Fact]
    public async Task Codex_agents_md_without_scripts_has_no_w001()
    {
        _registry.Publish("1.2.0", withScripts: false);

        var report = await Install("codex", codexMode: InstallMode.AgentsMd);

        Assert.DoesNotContain(For(report, CliTarget.Codex).Warnings, w => w.Code == ErrorCodes.InstallAgentsMdOmitsScripts);
        Assert.True(Lock().AgentsMd!.CreatedBySkillHub);
    }

    [Fact]
    public async Task Codex_and_antigravity_share_files_written_once_with_two_lock_entries()
    {
        _registry.Publish("1.2.0");

        var report = await Install("codex,antigravity");

        Assert.All(report.Results, r => Assert.Equal(InstallAction.Installed, r.Action));
        var writes = _fs.Files.Keys.Count(k => k.StartsWith(_fs.Full(".agents/skills/pr-check/"), StringComparison.Ordinal));
        Assert.Equal(2, writes);
        var lockFile = Lock();
        Assert.Equal(lockFile.Find("pr-check", CliTarget.Codex)!.Files, lockFile.Find("pr-check", CliTarget.Antigravity)!.Files);
        Assert.Equal(2, lockFile.RefCount(".agents/skills/pr-check/SKILL.md"));
    }

    [Fact]
    public async Task Created_directories_only_record_new_levels()
    {
        _registry.Publish("1.2.0");
        _fs.Put(".claude/settings.json", "{}");

        await Install("claude");

        Assert.Equal([".claude/skills", ".claude/skills/pr-check", ".claude/skills/pr-check/scripts"], Lock().CreatedDirectories);
    }

    [Fact]
    public async Task Same_version_intact_is_unchanged_without_writes()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        var mutations = _fs.MutationCount;

        var report = await Install("claude");

        Assert.Equal(InstallAction.Unchanged, For(report, CliTarget.Claude).Action);
        Assert.Equal(mutations, _fs.MutationCount);
    }

    [Fact]
    public async Task Same_version_missing_only_writes_missing_files()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        _fs.DeleteFile(_fs.Full(".claude/skills/pr-check/scripts/check.ps1"));

        var report = await Install("claude");

        var claude = For(report, CliTarget.Claude);
        Assert.Equal(InstallAction.Repaired, claude.Action);
        Assert.Equal([".claude/skills/pr-check/scripts/check.ps1"], claude.Files);
        Assert.NotNull(_fs.Text(".claude/skills/pr-check/scripts/check.ps1"));
    }

    [Fact]
    public async Task Modified_files_are_e011()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        _fs.Put(".claude/skills/pr-check/SKILL.md", "改過\n");

        var report = await Install("claude");

        Assert.Equal(ErrorCodes.InstallFilesModified, For(report, CliTarget.Claude).Code);
        Assert.Equal("改過\n", _fs.Text(".claude/skills/pr-check/SKILL.md"));
    }

    [Fact]
    public async Task Other_version_installed_is_e008_even_with_force()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");

        var report = await Install("claude", "1.3.0", force: true);

        Assert.Equal(ErrorCodes.InstallOtherVersionInstalled, For(report, CliTarget.Claude).Code);
        Assert.Equal("1.2.0", Lock().Find("pr-check", CliTarget.Claude)!.Version.ToString());
    }

    [Fact]
    public async Task Codex_mode_conflict_is_e010_and_force_switches_in_one_transaction()
    {
        _registry.Publish("1.2.0");
        await Install("codex", codexMode: InstallMode.AgentsMd);

        var refused = await Install("codex");
        var switched = await Install("codex", force: true);

        Assert.Equal(ErrorCodes.InstallCodexModeConflict, For(refused, CliTarget.Codex).Code);
        var codex = For(switched, CliTarget.Codex);
        Assert.Equal(InstallAction.Switched, codex.Action);
        Assert.Contains(codex.Warnings, w => w.Code == ErrorCodes.InstallForced);
        Assert.Null(_fs.Text("AGENTS.md")); // SkillHub 建立的 AGENTS.md 只剩空白 → 移除
        Assert.NotNull(_fs.Text(".agents/skills/pr-check/SKILL.md"));
        Assert.Equal(InstallMode.Native, Lock().Find("pr-check", CliTarget.Codex)!.Mode);
        Assert.Null(Lock().AgentsMd);
    }

    [Fact]
    public async Task Antigravity_at_other_version_than_installed_codex_is_e009()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("codex", "1.2.0");

        var report = await Install("antigravity", "1.3.0");

        Assert.Equal(ErrorCodes.InstallSharedVersionMismatch, For(report, CliTarget.Antigravity).Code);
        Assert.Null(Lock().Find("pr-check", CliTarget.Antigravity));
    }

    [Fact]
    public async Task Adding_shared_cli_with_modified_shared_files_is_e011()
    {
        _registry.Publish("1.2.0");
        await Install("codex");
        _fs.Put(".agents/skills/pr-check/SKILL.md", "改過\n");

        var report = await Install("antigravity");

        Assert.Equal(ErrorCodes.InstallFilesModified, For(report, CliTarget.Antigravity).Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Adding_shared_cli_whose_package_differs_from_recorded_files_is_e003(bool force)
    {
        // QA R2：已裝 codex（原生）後加裝 antigravity，但 antigravity 套件的共用檔內容與 lock 檔記錄不同 → 不可覆寫、不可寫出不一致的 lock 檔
        _registry.Publish("1.2.0");
        await Install("codex");
        var lockBefore = _fs.Files[_fs.Full("skillhub.lock.json")];
        var skillBefore = _fs.Files[_fs.Full(".agents/skills/pr-check/SKILL.md")];
        var archive = _registry.Archives["pr-check-1.2.0-antigravity"];
        var files = new Dictionary<string, byte[]>(archive.Files, StringComparer.Ordinal) { [".agents/skills/pr-check/SKILL.md"] = Encoding.UTF8.GetBytes("# 不同的內容\n") };
        _registry.Archives["pr-check-1.2.0-antigravity"] = archive with { Files = files };

        var report = await Install("antigravity", force: force);

        Assert.Equal(ErrorCodes.InstallIntegrityFailed, For(report, CliTarget.Antigravity).Code);
        Assert.Equal(lockBefore, _fs.Files[_fs.Full("skillhub.lock.json")]);
        Assert.Equal(skillBefore, _fs.Files[_fs.Full(".agents/skills/pr-check/SKILL.md")]);
    }

    [Fact]
    public async Task Unmanaged_file_conflict_is_e005_and_force_overwrites_with_w010()
    {
        _registry.Publish("1.2.0");
        _fs.Put(".claude/skills/pr-check/SKILL.md", "使用者自己的檔案\n");

        var refused = await Install("claude");
        var forced = await Install("claude", force: true);

        Assert.Equal(ErrorCodes.InstallFileConflict, For(refused, CliTarget.Claude).Code);
        Assert.Contains(For(forced, CliTarget.Claude).Warnings, w => w.Code == ErrorCodes.InstallForced);
        Assert.Equal("# claude 1.2.0\n", _fs.Text(".claude/skills/pr-check/SKILL.md"));
    }

    [Fact]
    public async Task Link_in_target_path_is_e003()
    {
        _registry.Publish("1.2.0");
        _fs.CreateDirectory(_fs.Full(".claude"));
        _fs.Links.Add(_fs.Full(".claude"));

        var report = await Install("claude");

        Assert.Equal(ErrorCodes.InstallIntegrityFailed, For(report, CliTarget.Claude).Code);
    }

    [Fact]
    public async Task Write_failure_is_e019_and_rolls_back()
    {
        _registry.Publish("1.2.0");
        var before = _fs.Snapshot();
        _fs.FailOnMutation = _fs.MutationCount + 6;

        var report = await Install("claude");

        Assert.Equal(ErrorCodes.InstallWriteFailed, For(report, CliTarget.Claude).Code);
        _fs.FailOnMutation = 0;
        Assert.Equal(before, _fs.Snapshot());
    }

    [Fact]
    public async Task Bad_package_hash_is_e003_and_nothing_written()
    {
        _registry.Publish("1.2.0", tamper: true);
        var before = _fs.Snapshot();

        var report = await Install("claude");

        Assert.Equal(ErrorCodes.InstallIntegrityFailed, For(report, CliTarget.Claude).Code);
        Assert.Equal(before, _fs.Snapshot());
    }

    [Fact]
    public async Task Audit_has_one_entry_per_unit()
    {
        _registry.Publish("1.2.0");

        await Install("claude,codex");

        Assert.Equal(["claude", "codex"], _audit.Entries.Select(e => e.Cli));
        Assert.All(_audit.Entries, e => Assert.Equal("installed", e.Result));
    }

    [Fact]
    public async Task Audit_failure_is_w006_and_result_unchanged()
    {
        _registry.Publish("1.2.0");
        _audit.Fail = true;

        var report = await Install("claude");

        Assert.Equal(InstallAction.Installed, For(report, CliTarget.Claude).Action);
        Assert.Contains(report.Warnings, w => w.Code == ErrorCodes.InstallAuditWriteFailed);
    }

    [Fact]
    public async Task Not_a_repo_is_top_level_e014()
    {
        var useCase = new InstallUseCase(new InstallerDependencies(
            new FixedLocator(null), _fs, new EmptyConfig(), new NoopLock(), _registry, new NoIndexCache(), new NoPackageCache(), new FakeArchiveReader(_registry), _audit, new InstantTimeProvider(), "0"));

        var report = await useCase.ExecuteAsync(new InstallRequest("pr-check", null, [CliTarget.Claude], InstallMode.Native, false, null), "/nowhere", CancellationToken.None);

        Assert.Equal([ErrorCodes.InstallNotGitRepo], report.ErrorCodes);
        Assert.Empty(report.Results);
    }

    [Fact]
    public async Task Write_lock_timeout_is_e018()
    {
        _registry.Publish("1.2.0");
        var useCase = new InstallUseCase(new InstallerDependencies(
            new FixedLocator(_fs.Repo), _fs, new EmptyConfig(), new BusyLock(), _registry, new NoIndexCache(), new NoPackageCache(), new FakeArchiveReader(_registry), _audit, new InstantTimeProvider(), "0"));

        var report = await useCase.ExecuteAsync(new InstallRequest("pr-check", null, [CliTarget.Claude], InstallMode.Native, false, null), _fs.Root, CancellationToken.None);

        Assert.Contains(ErrorCodes.InstallWriteLockTimeout, report.ErrorCodes);
        Assert.Null(_fs.Text("skillhub.lock.json"));
    }

    [Fact]
    public async Task Corrupt_lock_file_is_e015()
    {
        _registry.Publish("1.2.0");
        _fs.Put("skillhub.lock.json", "{ broken");

        var report = await Install("claude");

        Assert.Contains(ErrorCodes.InstallLockFileInvalid, report.ErrorCodes);
        Assert.Equal("{ broken", _fs.Text("skillhub.lock.json"));
    }

    [Fact]
    public async Task Newer_minor_lock_file_is_e015_for_writes()
    {
        _registry.Publish("1.2.0");
        _fs.Put("skillhub.lock.json", """{ "lockVersion": "1.1", "createdDirectories": [], "skills": [] }""");

        var report = await Install("claude");

        Assert.Contains(ErrorCodes.InstallLockFileInvalid, report.ErrorCodes);
    }

    [Fact]
    public async Task Network_failure_without_cache_is_e006()
    {
        _registry.Offline = true;

        var report = await Install("claude");

        Assert.Equal([ErrorCodes.InstallNetworkFailed], report.ErrorCodes);
    }

    // ── 假物件 ───────────────────────────────────────────────

    private sealed class FixedLocator(RepoLocation? location) : IRepoLocator
    {
        public RepoLocation? Locate(string startDirectory) => location;
    }

    private sealed class EmptyConfig : IConfigSource
    {
        public Task<ConfigFiles> ReadAsync(string? repoRoot, CancellationToken cancellationToken) =>
            Task.FromResult(new ConfigFiles(new ConfigFile("組織設定", null), new ConfigFile("使用者設定", null), repoRoot is null ? null : new ConfigFile("專案設定", null)));
    }

    private sealed class NoopLock : IWriteLock
    {
        public Task<IDisposable?> TryAcquireAsync(string gitDir, CancellationToken cancellationToken) => Task.FromResult<IDisposable?>(new Releaser());

        private sealed class Releaser : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private sealed class BusyLock : IWriteLock
    {
        public Task<IDisposable?> TryAcquireAsync(string gitDir, CancellationToken cancellationToken) => Task.FromResult<IDisposable?>(null);
    }

    private sealed class NoIndexCache : IIndexCache
    {
        public Task<CachedIndex?> LoadAsync(RegistrySource source, CancellationToken cancellationToken) => Task.FromResult<CachedIndex?>(null);

        public Task SaveAsync(RegistrySource source, byte[] content, DateTimeOffset fetchedAt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class NoPackageCache : IPackageCache
    {
        public Task<byte[]?> LoadAsync(RegistrySource source, string sha256, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

        public Task SaveAsync(RegistrySource source, string sha256, byte[] content, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(RegistrySource source, string sha256, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeAudit : IAuditLog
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
    private sealed class FakeRegistryClient : IRegistryClient
    {
        private readonly List<string> _versions = [];

        public Dictionary<string, PackageArchive> Archives { get; } = new(StringComparer.Ordinal);

        private readonly Dictionary<string, byte[]> _packages = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);

        public bool Offline { get; set; }

        public FakeRegistryClient Publish(string version, bool withScripts = true, bool tamper = false)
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

                Archives[key] = new PackageArchive(files.Keys.Select(k => new PackageEntry(k, PackageEntryKind.File)).ToList(), files);
                var url = $"https://github.com/blackbryant/skillhub/releases/download/pr-check%40{version}/pr-check-{version}-{cli.ToValue()}.zip";
                _packages[url] = bytes;
                _hashes[url] = tamper ? new string('0', 64) : Sha256Hex.Of(bytes);
            }

            return this;
        }

        public Task<RegistryFetch> GetIndexAsync(RegistrySource source, CancellationToken cancellationToken)
        {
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

        public Task<RegistryFetch> GetPackageAsync(RegistrySource source, Uri url, long expectedSize, CancellationToken cancellationToken) =>
            Task.FromResult(_packages.TryGetValue(url.AbsoluteUri, out var bytes) ? RegistryFetch.Ok(bytes) : new RegistryFetch(RegistryFetchStatus.NotFound, null, "404"));
    }

    private sealed class FakeArchiveReader(FakeRegistryClient registry) : IPackageArchiveReader
    {
        public (PackageArchive? Archive, string? Error) Read(byte[] zip) =>
            registry.Archives.TryGetValue(Encoding.UTF8.GetString(zip), out var archive) ? (archive, null) : (null, "不是有效的 zip 檔");
    }
}
