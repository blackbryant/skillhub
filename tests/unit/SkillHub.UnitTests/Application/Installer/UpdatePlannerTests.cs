using System.Text;
using SkillHub.Application.Installer;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Installer;

// 004 T050：update 的規劃（經 UpdateUseCase，以記憶體中的 port 執行）。版本選擇本身見 VersionSelectorTests。
public sealed class UpdatePlannerTests
{
    private readonly InMemoryProjectFileSystem _fs = new();
    private readonly FakeRegistryClient _registry = new();
    private readonly FakeAudit _audit = new();
    private SkillHub.Application.Installer.Ports.IConfigSource _config = new EmptyConfig();

    private InstallerDependencies Deps() => new(
        new FixedLocator(_fs.Repo),
        _fs,
        _config,
        new NoopLock(),
        _registry,
        new NoIndexCache(),
        new NoPackageCache(),
        new FakeArchiveReader(_registry),
        _audit,
        new InstantTimeProvider(),
        "0.0.0-test");

    private static List<CliTarget> Targets(string targets) =>
        targets.Length == 0 ? [] : targets.Split(',').Select(t => CliTargets.TryParse(t, out var c) ? c : throw new ArgumentException(t)).ToList();

    private Task<InstallerReport> Install(string targets, string version, InstallMode codexMode = InstallMode.Native, string? registry = null) =>
        new InstallUseCase(Deps()).ExecuteAsync(new InstallRequest("pr-check", Catalogs.S(version), Targets(targets), codexMode, false, registry), _fs.Root, CancellationToken.None);

    private Task<InstallerReport> Update(string targets = "", string? skill = "pr-check", string? version = null, bool major = false, bool force = false) =>
        new UpdateUseCase(Deps()).ExecuteAsync(new UpdateRequest(skill, version is null ? null : Catalogs.S(version), Targets(targets), major, force), _fs.Root, CancellationToken.None);

    private LockFile Lock() => LockFileReader.Read(_fs.Files[_fs.Full("skillhub.lock.json")]).Lock!;

    private static UnitResult For(InstallerReport report, CliTarget cli) => report.Results.Single(r => r.Cli == cli);

    private Dictionary<string, byte[]> Snapshot() => _fs.Files.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);

    private void AssertUnchanged(Dictionary<string, byte[]> before)
    {
        Assert.Equal(before.Keys.Order(StringComparer.Ordinal), _fs.Files.Keys.Order(StringComparer.Ordinal));
        Assert.All(before, f => Assert.Equal(f.Value, _fs.Files[f.Key]));
    }

    [Fact]
    public async Task Update_writes_new_version_and_deletes_files_the_new_version_dropped()
    {
        _registry.Publish("1.2.0").Publish("1.3.0", withScripts: false);
        await Install("claude", "1.2.0");

        var report = await Update();

        var result = For(report, CliTarget.Claude);
        Assert.Equal(InstallAction.Updated, result.Action);
        Assert.Equal(("1.2.0", "1.3.0"), (result.FromVersion, result.ToVersion));
        Assert.Equal("# claude 1.3.0\n", _fs.Text(".claude/skills/pr-check/SKILL.md"));
        Assert.Null(_fs.Text(".claude/skills/pr-check/scripts/check.ps1"));
        Assert.DoesNotContain(_fs.Full(".claude/skills/pr-check/scripts"), _fs.Directories);
        var installation = Lock().Find("pr-check", CliTarget.Claude)!;
        Assert.Equal("1.3.0", installation.Version.ToString());
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], installation.Files.Select(f => f.Path));
        Assert.DoesNotContain(".claude/skills/pr-check/scripts", Lock().CreatedDirectories);
        Assert.Contains(".claude/skills/pr-check/scripts/check.ps1", result.Files);
    }

    [Fact]
    public async Task Paired_update_keeps_shared_files_consistent_and_deletes_dropped_files_once()
    {
        _registry.Publish("1.2.0").Publish("1.3.0", withScripts: false);
        await Install("codex,antigravity", "1.2.0");

        var report = await Update();

        Assert.All(report.Results, r => Assert.Equal(InstallAction.Updated, r.Action));
        Assert.Null(_fs.Text(".agents/skills/pr-check/scripts/check.ps1"));
        Assert.Equal("# agents 1.3.0\n", _fs.Text(".agents/skills/pr-check/SKILL.md"));
        var lockFile = Lock();
        Assert.Equal(lockFile.Find("pr-check", CliTarget.Codex)!.Files, lockFile.Find("pr-check", CliTarget.Antigravity)!.Files);
        Assert.Single(lockFile.Find("pr-check", CliTarget.Codex)!.Files);
    }

    [Fact]
    public async Task Up_to_date_and_intact_is_unchanged_without_writes()
    {
        _registry.Publish("1.2.0");
        await Install("claude", "1.2.0");
        var before = Snapshot();
        var mutations = _fs.MutationCount;

        var report = await Update();

        Assert.Equal(InstallAction.Unchanged, For(report, CliTarget.Claude).Action);
        Assert.Equal(mutations, _fs.MutationCount);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Missing_file_is_repaired_even_when_up_to_date()
    {
        _registry.Publish("1.2.0");
        await Install("claude", "1.2.0");
        _fs.DeleteFile(_fs.Full(".claude/skills/pr-check/scripts/check.ps1"));

        var report = await Update();

        Assert.Equal(InstallAction.Repaired, For(report, CliTarget.Claude).Action);
        Assert.Equal("Write-Host ok\n", _fs.Text(".claude/skills/pr-check/scripts/check.ps1"));
    }

    [Fact]
    public async Task Modified_file_is_e011_and_nothing_changes()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");
        _fs.Put(".claude/skills/pr-check/SKILL.md", "我改過\n");
        var before = Snapshot();

        var report = await Update();

        var result = For(report, CliTarget.Claude);
        Assert.Equal(ErrorCodes.InstallFilesModified, result.Code);
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], result.Errors[0].Files);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Modified_file_with_force_is_overwritten_and_listed_in_w010()
    {
        _registry.Publish("1.2.0").Publish("1.3.0", withScripts: false);
        await Install("claude", "1.2.0");
        _fs.Put(".claude/skills/pr-check/SKILL.md", "我改過\n");
        _fs.Put(".claude/skills/pr-check/scripts/check.ps1", "我也改過\n");

        var report = await Update(force: true);

        var result = For(report, CliTarget.Claude);
        Assert.Equal(InstallAction.Updated, result.Action);
        var forced = result.Warnings.Single(w => w.Code == ErrorCodes.InstallForced);
        Assert.Equal([".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1"], forced.Files.Order(StringComparer.Ordinal));
        Assert.Equal("# claude 1.3.0\n", _fs.Text(".claude/skills/pr-check/SKILL.md"));
        Assert.Null(_fs.Text(".claude/skills/pr-check/scripts/check.ps1"));
        Assert.True(_audit.Entries.Last().Force);
    }

    [Fact]
    public async Task Unmanaged_file_where_the_new_version_writes_is_e005()
    {
        _registry.Publish("1.2.0", withScripts: false).Publish("1.3.0");
        await Install("claude", "1.2.0");
        _fs.Put(".claude/skills/pr-check/scripts/check.ps1", "使用者自己的\n");
        var before = Snapshot();

        var report = await Update();

        Assert.Equal(ErrorCodes.InstallFileConflict, For(report, CliTarget.Claude).Code);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Codex_mode_is_taken_from_the_lock_file()
    {
        _registry.Publish("1.2.0").Publish("1.3.0", edit: (cli, files) =>
        {
            if (cli == CliTarget.Codex)
            {
                files[ManagedScope.AgentsMdBlockPath("pr-check")] = Encoding.UTF8.GetBytes("<!-- skillhub:pr-check -->\n# pr-check 1.3.0\n<!-- /skillhub:pr-check -->\n");
            }
        });
        _fs.Put("AGENTS.md", "# 專案\n");
        await Install("codex", "1.2.0", InstallMode.AgentsMd);

        var report = await Update();

        var result = For(report, CliTarget.Codex);
        Assert.Equal((InstallAction.Updated, InstallMode.AgentsMd), (result.Action, result.Mode));
        Assert.Equal("# 專案\n\n<!-- skillhub:pr-check -->\n# pr-check 1.3.0\n<!-- /skillhub:pr-check -->\n", _fs.Text("AGENTS.md"));
        Assert.False(_fs.DirectoryExists(_fs.Full(".agents")));
        Assert.Equal(InstallMode.AgentsMd, Lock().Find("pr-check", CliTarget.Codex)!.Mode);
    }

    [Theory]
    [InlineData("antigravity")]
    [InlineData("codex")]
    public async Task Only_one_of_the_shared_pair_is_e009_and_nothing_changes(string target)
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("codex,antigravity", "1.2.0");
        var before = Snapshot();

        var report = await Update(target);

        var result = report.Results.Single();
        Assert.Equal(ErrorCodes.InstallSharedVersionMismatch, result.Code);
        Assert.Equal(InstallAction.Failed, result.Action);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Specified_skill_not_installed_is_top_level_e012()
    {
        _registry.Publish("1.2.0");
        await Install("claude", "1.2.0");
        var before = Snapshot();
        var calls = _registry.Calls;

        var report = await Update(skill: "log-redact");

        Assert.Equal([ErrorCodes.InstallNotInstalled], report.Errors.Select(e => e.Code));
        Assert.Empty(report.Results);
        AssertUnchanged(before);
        Assert.Equal(calls, _registry.Calls);
    }

    [Fact]
    public async Task Specified_cli_not_installed_fails_the_whole_command_with_e012()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");
        var before = Snapshot();

        var report = await Update("claude,codex");

        Assert.Equal([ErrorCodes.InstallNotInstalled], report.Errors.Select(e => e.Code));
        Assert.Contains("codex", report.Errors[0].Message, StringComparison.Ordinal);
        Assert.Contains("claude", report.Errors[0].Message, StringComparison.Ordinal);
        Assert.Empty(report.Results);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Nothing_installed_and_no_skill_is_success_with_no_results()
    {
        _registry.Publish("1.2.0");

        var report = await Update(skill: null);

        Assert.Empty(report.Errors);
        Assert.Empty(report.Results);
        Assert.Equal(0, _registry.Calls);
    }

    [Fact]
    public async Task Source_no_longer_in_allowlist_is_e004_for_that_unit()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");
        var text = Encoding.UTF8.GetString(_fs.Files[_fs.Full("skillhub.lock.json")])
            .Replace("https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json", "https://github.com/someone/else/releases/download/registry-index/index.json", StringComparison.Ordinal);
        _fs.Put("skillhub.lock.json", text);
        var before = Snapshot();
        var calls = _registry.Calls;

        var report = await Update();

        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, For(report, CliTarget.Claude).Code);
        Assert.Equal(calls, _registry.Calls);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Requested_older_version_downgrades()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.3.0");

        var report = await Update(version: "1.2.0");

        var result = For(report, CliTarget.Claude);
        Assert.Equal((InstallAction.Updated, "1.3.0", "1.2.0"), (result.Action, result.FromVersion, result.ToVersion));
        Assert.Equal("# claude 1.2.0\n", _fs.Text(".claude/skills/pr-check/SKILL.md"));
    }

    [Fact]
    public async Task Requested_current_version_is_unchanged()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");

        var report = await Update(version: "1.2.0");

        Assert.Equal(InstallAction.Unchanged, For(report, CliTarget.Claude).Action);
    }

    [Fact]
    public async Task Audit_records_from_and_to_versions()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");
        _audit.Entries.Clear();

        await Update();

        var entry = _audit.Entries.Single();
        Assert.Equal(("update", "1.2.0", "1.3.0", "updated"), (entry.Command, entry.FromVersion, entry.ToVersion, entry.Result));
        Assert.Equal("https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json", entry.Registry);
        Assert.NotNull(entry.PackageSha256);
    }

    [Fact]
    public async Task Renaming_a_file_in_a_created_directory_keeps_the_directory_and_uninstall_cleans_everything()
    {
        // QA P11-1：同一資料夾刪舊寫新（scripts/check.ps1 → scripts/new.ps1）時，資料夾不可移出 createdDirectories
        _registry.Publish("1.2.0").Publish("1.3.0", edit: (cli, files) =>
        {
            var folder = ManagedScope.SkillFolder(cli, "pr-check");
            files.Remove(folder + "scripts/check.ps1");
            files[folder + "scripts/new.ps1"] = Encoding.UTF8.GetBytes("Write-Host new\n");
        });
        await Install("claude", "1.2.0");

        var update = await Update();

        Assert.Equal(InstallAction.Updated, For(update, CliTarget.Claude).Action);
        Assert.Equal("Write-Host new\n", _fs.Text(".claude/skills/pr-check/scripts/new.ps1"));
        Assert.Null(_fs.Text(".claude/skills/pr-check/scripts/check.ps1"));
        Assert.Contains(".claude/skills/pr-check/scripts", Lock().CreatedDirectories);

        var removed = await new UninstallUseCase(Deps()).ExecuteAsync(new UninstallRequest("pr-check", [], false), _fs.Root, CancellationToken.None);

        Assert.Equal(InstallAction.Removed, For(removed, CliTarget.Claude).Action);
        Assert.Empty(_fs.Files);
        Assert.DoesNotContain(_fs.Directories, d => d.StartsWith(_fs.Full(".claude"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Org_registry_with_official_disabled_and_no_default_registry_still_updates()
    {
        // QA P11-2（FR-020）：update 依 lock 檔記錄的來源，不因預設 Registry 無法選出而中止
        const string Contoso = "https://github.com/contoso/skills/releases/download/registry-index/index.json";
        const string Org = "{ \"disableOfficial\": %DISABLE%, \"registries\": [ { \"name\": \"contoso\", \"indexUrl\": \"" + Contoso + "\", \"packageUrlPrefix\": \"https://github.com/blackbryant/skillhub/releases/download/\" } ] }";
        _registry.Publish("1.2.0").Publish("1.3.0");
        _config = new StaticConfig(org: Org.Replace("%DISABLE%", "false", StringComparison.Ordinal));
        Assert.Empty((await Install("claude", "1.2.0", registry: "contoso")).ErrorCodes);
        _config = new StaticConfig(org: Org.Replace("%DISABLE%", "true", StringComparison.Ordinal));

        var report = await Update();

        Assert.Empty(report.Errors);
        var result = For(report, CliTarget.Claude);
        Assert.Equal((InstallAction.Updated, "1.3.0"), (result.Action, result.ToVersion));
        Assert.Equal(Contoso, Lock().Find("pr-check", CliTarget.Claude)!.Registry);
    }

    [Fact]
    public async Task Invalid_org_config_stops_update_with_e004()
    {
        _registry.Publish("1.2.0").Publish("1.3.0");
        await Install("claude", "1.2.0");
        _config = new StaticConfig(org: "{ \"registries\": [ { \"name\": \"Bad Name\" } ] }");
        var calls = _registry.Calls;

        var report = await Update();

        Assert.Equal([ErrorCodes.InstallSourceNotAllowed], report.Errors.Select(e => e.Code));
        Assert.Empty(report.Results);
        Assert.Equal(calls, _registry.Calls);
    }
}
