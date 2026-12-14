using SkillHub.Application.Installer;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Installer;

// 004 T051：uninstall 的規劃（經 UninstallUseCase，以記憶體中的 port 執行；FR-014、FR-015、QA 提醒 3）
public sealed class UninstallPlannerTests
{
    private readonly InMemoryProjectFileSystem _fs = new();
    private readonly FakeRegistryClient _registry = new();
    private readonly FakeAudit _audit = new();

    private InstallerDependencies Deps() => new(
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
        "0.0.0-test");

    private static List<CliTarget> Targets(string targets) =>
        targets.Length == 0 ? [] : targets.Split(',').Select(t => CliTargets.TryParse(t, out var c) ? c : throw new ArgumentException(t)).ToList();

    private Task<InstallerReport> Install(string targets, InstallMode codexMode = InstallMode.Native) =>
        new InstallUseCase(Deps()).ExecuteAsync(new InstallRequest("pr-check", null, Targets(targets), codexMode, false, null), _fs.Root, CancellationToken.None);

    private Task<InstallerReport> Uninstall(string targets = "", bool force = false, string skill = "pr-check") =>
        new UninstallUseCase(Deps()).ExecuteAsync(new UninstallRequest(skill, Targets(targets), force), _fs.Root, CancellationToken.None);

    private LockFile Lock() => LockFileReader.Read(_fs.Files[_fs.Full("skillhub.lock.json")]).Lock!;

    private static UnitResult For(InstallerReport report, CliTarget cli) => report.Results.Single(r => r.Cli == cli);

    private Dictionary<string, byte[]> Snapshot() => _fs.Files.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);

    private void AssertUnchanged(Dictionary<string, byte[]> before)
    {
        Assert.Equal(before.Keys.Order(StringComparer.Ordinal), _fs.Files.Keys.Order(StringComparer.Ordinal));
        Assert.All(before, f => Assert.Equal(f.Value, _fs.Files[f.Key]));
    }

    [Fact]
    public async Task Removing_the_last_installation_deletes_files_created_directories_and_the_lock_file()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        var calls = _registry.Calls;

        var report = await Uninstall();

        var result = For(report, CliTarget.Claude);
        Assert.Equal((InstallAction.Removed, "1.2.0", null), (result.Action, result.FromVersion, result.ToVersion));
        Assert.Equal([".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1"], result.Files);
        Assert.Empty(_fs.Files);
        Assert.DoesNotContain(_fs.Directories, d => d.StartsWith(_fs.Full(".claude"), StringComparison.Ordinal));
        Assert.Equal(calls, _registry.Calls);
    }

    [Fact]
    public async Task User_files_are_kept_and_their_directories_stay_in_created_directories()
    {
        _registry.Publish("1.2.0");
        await Install("claude,codex");
        _fs.Put(".claude/skills/pr-check/notes.md", "使用者自己的筆記\n");

        var report = await Uninstall("claude");

        Assert.Equal(InstallAction.Removed, For(report, CliTarget.Claude).Action);
        Assert.Equal("使用者自己的筆記\n", _fs.Text(".claude/skills/pr-check/notes.md"));
        Assert.Null(_fs.Text(".claude/skills/pr-check/SKILL.md"));
        Assert.DoesNotContain(_fs.Full(".claude/skills/pr-check/scripts"), _fs.Directories);
        var lockFile = Lock();
        Assert.Null(lockFile.Find("pr-check", CliTarget.Claude));
        Assert.NotNull(lockFile.Find("pr-check", CliTarget.Codex));
        Assert.Contains(".claude/skills/pr-check", lockFile.CreatedDirectories);
        Assert.DoesNotContain(".claude/skills/pr-check/scripts", lockFile.CreatedDirectories);
    }

    [Fact]
    public async Task Removing_one_cli_leaves_the_other_untouched()
    {
        _registry.Publish("1.2.0");
        await Install("claude,codex");
        var claudeBefore = _fs.Files.Where(f => f.Key.StartsWith(_fs.Full(".claude/"), StringComparison.Ordinal)).ToDictionary(f => f.Key, f => f.Value);
        var claudeRecord = Lock().Find("pr-check", CliTarget.Claude);

        await Uninstall("codex");

        Assert.All(claudeBefore, f => Assert.Equal(f.Value, _fs.Files[f.Key]));
        Assert.Equivalent(claudeRecord, Lock().Find("pr-check", CliTarget.Claude), strict: true);
        Assert.False(_fs.DirectoryExists(_fs.Full(".agents")));
    }

    [Fact]
    public async Task Agents_md_block_and_its_separator_are_removed_and_other_content_is_byte_identical()
    {
        _registry.Publish("1.2.0");
        const string Original = "# 專案\r\n\r\n既有內容\r\n";
        _fs.Put("AGENTS.md", Original);
        await Install("codex", InstallMode.AgentsMd);

        var report = await Uninstall();

        Assert.Equal([ManagedScope.AgentsMdFile], For(report, CliTarget.Codex).Files);
        Assert.Equal(Original, _fs.Text("AGENTS.md"));
        Assert.Null(_fs.Text("skillhub.lock.json"));
    }

    [Fact]
    public async Task Agents_md_created_by_skillhub_is_deleted_when_it_becomes_empty()
    {
        _registry.Publish("1.2.0");
        await Install("codex", InstallMode.AgentsMd);

        await Uninstall();

        Assert.Null(_fs.Text("AGENTS.md"));
    }

    [Fact]
    public async Task Removing_one_shared_cli_keeps_files_and_does_not_check_modifications()
    {
        _registry.Publish("1.2.0");
        await Install("codex,antigravity");
        _fs.Put(".agents/skills/pr-check/SKILL.md", "改過\n");

        var report = await Uninstall("antigravity");

        var result = For(report, CliTarget.Antigravity);
        Assert.Equal(InstallAction.Removed, result.Action);
        Assert.Empty(result.Files);
        Assert.Equal("改過\n", _fs.Text(".agents/skills/pr-check/SKILL.md"));
        Assert.Null(Lock().Find("pr-check", CliTarget.Antigravity));
        Assert.NotNull(Lock().Find("pr-check", CliTarget.Codex));
    }

    [Fact]
    public async Task Removing_the_last_shared_cli_deletes_shared_files()
    {
        _registry.Publish("1.2.0");
        await Install("codex,antigravity");
        await Uninstall("antigravity");

        await Uninstall("codex");

        Assert.Empty(_fs.Files);
        Assert.False(_fs.DirectoryExists(_fs.Full(".agents")));
    }

    [Fact]
    public async Task Removing_both_shared_clis_together_deletes_shared_files()
    {
        _registry.Publish("1.2.0");
        await Install("codex,antigravity");

        var report = await Uninstall();

        Assert.All(report.Results, r => Assert.Equal(InstallAction.Removed, r.Action));
        Assert.Empty(_fs.Files);
    }

    [Fact]
    public async Task Modified_file_is_e011_and_nothing_changes()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        _fs.Put(".claude/skills/pr-check/SKILL.md", "改過\n");
        var before = Snapshot();

        var report = await Uninstall();

        var result = For(report, CliTarget.Claude);
        Assert.Equal(ErrorCodes.InstallFilesModified, result.Code);
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], result.Errors[0].Files);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Modified_file_with_force_is_deleted_and_listed_in_w010()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        _fs.Put(".claude/skills/pr-check/SKILL.md", "改過\n");

        var report = await Uninstall(force: true);

        var result = For(report, CliTarget.Claude);
        Assert.Equal(InstallAction.Removed, result.Action);
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], result.Warnings.Single(w => w.Code == ErrorCodes.InstallForced).Files);
        Assert.Empty(_fs.Files);
        Assert.True(_audit.Entries.Last().Force);
    }

    [Fact]
    public async Task Missing_files_count_as_already_removed()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        _fs.DeleteFile(_fs.Full(".claude/skills/pr-check/SKILL.md"));

        var report = await Uninstall();

        Assert.Equal(InstallAction.Removed, For(report, CliTarget.Claude).Action);
        Assert.Empty(_fs.Files);
    }

    [Fact]
    public async Task Modified_agents_md_block_is_e011()
    {
        _registry.Publish("1.2.0");
        await Install("codex", InstallMode.AgentsMd);
        _fs.Put("AGENTS.md", _fs.Text("AGENTS.md")!.Replace("# pr-check", "# 改過的 pr-check", StringComparison.Ordinal));
        var before = Snapshot();

        var report = await Uninstall();

        Assert.Equal(ErrorCodes.InstallFilesModified, For(report, CliTarget.Codex).Code);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Broken_agents_md_block_is_e016_even_with_force()
    {
        _registry.Publish("1.2.0");
        await Install("codex", InstallMode.AgentsMd);
        _fs.Put("AGENTS.md", "<!-- skillhub:pr-check -->\n沒有結束標記\n");
        var before = Snapshot();

        var report = await Uninstall(force: true);

        Assert.Equal(ErrorCodes.InstallAgentsMdInvalid, For(report, CliTarget.Codex).Code);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Skill_not_installed_is_top_level_e012()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        var before = Snapshot();

        var report = await Uninstall(skill: "log-redact");

        Assert.Equal([ErrorCodes.InstallNotInstalled], report.Errors.Select(e => e.Code));
        Assert.Empty(report.Results);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Cli_not_installed_fails_the_whole_command_with_e012()
    {
        _registry.Publish("1.2.0");
        await Install("claude");
        var before = Snapshot();

        var report = await Uninstall("claude,codex");

        Assert.Equal([ErrorCodes.InstallNotInstalled], report.Errors.Select(e => e.Code));
        Assert.Contains("已安裝：claude", report.Errors[0].Message, StringComparison.Ordinal);
        AssertUnchanged(before);
    }

    [Fact]
    public async Task Audit_has_one_entry_per_removed_cli()
    {
        _registry.Publish("1.2.0");
        await Install("claude,codex");
        _audit.Entries.Clear();

        await Uninstall();

        Assert.Equal(["claude", "codex"], _audit.Entries.Select(e => e.Cli));
        Assert.All(_audit.Entries, e => Assert.Equal(("uninstall", "removed", "1.2.0"), (e.Command, e.Result, e.FromVersion)));
        Assert.All(_audit.Entries, e => Assert.Equal("https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json", e.Registry));
    }
}
