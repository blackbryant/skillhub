using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>
/// T053：US3-AS4、AS5、AS9、AS10；SC-003 往返（含 QA 提醒 1：兩份 Skill 共用 <c>.claude/skills/</c> 與 <c>AGENTS.md</c>）；
/// <c>uninstall</c> 不連網、不讀設定。
/// </summary>
public sealed class UninstallScenarioTests : IDisposable
{
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly TestRegistry _registry = new();
    private readonly InstallerHost _host;

    public UninstallScenarioTests()
    {
        _host = new InstallerHost(_registry.Http);
        _registry.Publish("pr-check", "1.2.0", All).Publish("log-redact", "1.0.0", All, package: WithAgentsMdBlock("log-redact")).ServeIndex();
    }

    /// <summary>log-redact 的快照沒有 agents-md 區塊；codex 套件補一個，讓兩份 Skill 共用 AGENTS.md（QA 提醒 1）。</summary>
    private static Func<CliTarget, byte[]?> WithAgentsMdBlock(string skill) => cli => cli != CliTarget.Codex
        ? null
        : PackageBuilder.Raw([
            .. PackageBuilder.SnapshotFiles(skill, skill, cli).Select(f => (f.Path, System.Text.Encoding.UTF8.GetString(f.Content), 0)),
            ($".skillhub/agents-md/{skill}.md", $"<!-- skillhub:{skill} -->\n# {skill}\n<!-- /skillhub:{skill} -->\n", 0)]);

    public void Dispose()
    {
        _host.Dispose();
        _repo.Dispose();
    }

    private async Task<CliRun> RunJson(params string[] args)
    {
        var run = await _host.RunAsync(_repo.Root, [.. args, "--format", "json"]);
        MiniJsonSchema.InstallerResult.AssertValid(run.Stdout);
        Assert.Equal(run.ExitCode, run.Json.GetProperty("exitCode").GetInt32());
        return run;
    }

    private async Task Installed(string skill, string targets, params string[] extra)
    {
        var run = await RunJson(["install", skill, "--target", targets, .. extra]);
        Assert.True(run.ExitCode == 0, run.Stdout);
    }

    private async Task<CliRun> Removed(string skill, params string[] extra)
    {
        _registry.Http.Requests.Clear();
        var run = await RunJson(["uninstall", skill, .. extra]);
        Assert.Empty(_registry.Http.Requests);
        RepoSnapshot.AssertNoTransactions(_repo.GitDir);
        return run;
    }

    private JsonElement Lock() => JsonDocument.Parse(_repo.ReadText("skillhub.lock.json")).RootElement;

    [Fact]
    public async Task AS4_modified_file_stops_uninstall_and_force_removes_it()
    {
        await Installed("pr-check", "claude");
        _repo.Write(".claude/skills/pr-check/SKILL.md", "我改過了\n");
        var before = RepoSnapshot.Take(_repo.Root);

        var stopped = await Removed("pr-check");

        Assert.Equal(5, stopped.ExitCode);
        Assert.Equal(["SH-E011"], stopped.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);

        var forced = await Removed("pr-check", "--force");

        Assert.Equal(0, forced.ExitCode);
        Assert.Contains("SH-W010", forced.WarningCodes);
        Assert.False(_repo.Exists(".claude"));
        Assert.False(_repo.Exists("skillhub.lock.json"));
    }

    [Fact]
    public async Task AS5_only_recorded_files_and_the_agents_md_block_are_removed()
    {
        const string Agents = "# 專案說明\n\n團隊規則\n";
        _repo.Write("AGENTS.md", Agents);
        await Installed("pr-check", "claude,codex", "--codex-mode", "agents-md");
        _repo.Write(".claude/skills/pr-check/my-notes.md", "使用者自己的檔案\n");

        var run = await Removed("pr-check");

        Assert.Equal(0, run.ExitCode);
        Assert.All(run.Json.GetProperty("results").EnumerateArray(), r => Assert.Equal("removed", r.GetProperty("action").GetString()));
        Assert.Equal("使用者自己的檔案\n", _repo.ReadText(".claude/skills/pr-check/my-notes.md"));
        Assert.False(_repo.Exists(".claude/skills/pr-check/SKILL.md"));
        Assert.False(_repo.Exists(".claude/skills/pr-check/scripts"));
        Assert.Equal(Agents, _repo.ReadText("AGENTS.md"));
        Assert.False(_repo.Exists("skillhub.lock.json"));
    }

    [Fact]
    public async Task AS9_removing_codex_keeps_claude_files_and_record()
    {
        await Installed("pr-check", "claude,codex");
        var claudeRecord = Lock().GetProperty("skills")[0].GetProperty("installations")[0].ToString();
        var claudeFile = _repo.Read(".claude/skills/pr-check/SKILL.md");

        var run = await Removed("pr-check", "--target", "codex");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(claudeFile, _repo.Read(".claude/skills/pr-check/SKILL.md"));
        var installations = Lock().GetProperty("skills")[0].GetProperty("installations");
        Assert.Equal(1, installations.GetArrayLength());
        Assert.Equal(claudeRecord, installations[0].ToString());
        Assert.False(_repo.Exists(".agents"));
    }

    [Fact]
    public async Task AS10_shared_files_stay_until_both_codex_and_antigravity_are_removed()
    {
        var before = RepoSnapshot.Take(_repo.Root);
        await Installed("pr-check", "codex,antigravity");
        var shared = _repo.Read(".agents/skills/pr-check/SKILL.md");

        var first = await Removed("pr-check", "--target", "antigravity");

        Assert.Equal(0, first.ExitCode);
        Assert.Equal(shared, _repo.Read(".agents/skills/pr-check/SKILL.md"));
        var installations = Lock().GetProperty("skills")[0].GetProperty("installations");
        Assert.Equal(["codex"], installations.EnumerateArray().Select(i => i.GetProperty("cli").GetString()));

        var second = await Removed("pr-check", "--target", "codex");

        Assert.Equal(0, second.ExitCode);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SC003_two_skills_sharing_folders_and_agents_md_round_trip_to_the_original_state(bool existingAgentsMd)
    {
        // QA 提醒 1：A、B 共用 .claude/skills/ 與 AGENTS.md；先移除 A 再移除 B → 回到安裝前狀態
        if (existingAgentsMd)
        {
            _repo.Write("AGENTS.md", "# 專案\r\n\r\n既有內容，CRLF\r\n");
        }

        _repo.Write(".claude/settings.json", "{ \"user\": true }\n");
        var before = RepoSnapshot.Take(_repo.Root);
        await Installed("pr-check", "claude,codex,antigravity", "--codex-mode", "agents-md");
        await Installed("log-redact", "claude,codex", "--codex-mode", "agents-md");

        Assert.Equal(0, (await Removed("pr-check")).ExitCode);
        Assert.True(_repo.Exists(".claude/skills/log-redact/SKILL.md"));
        Assert.Contains("<!-- skillhub:log-redact -->", _repo.ReadText("AGENTS.md"), StringComparison.Ordinal);
        Assert.DoesNotContain("<!-- skillhub:pr-check -->", _repo.ReadText("AGENTS.md"), StringComparison.Ordinal);
        Assert.Equal(0, (await Removed("log-redact")).ExitCode);

        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task Not_installed_is_e012_and_nothing_changes()
    {
        await Installed("pr-check", "claude");
        var before = RepoSnapshot.Take(_repo.Root);

        var skill = await Removed("log-redact");
        var cli = await Removed("pr-check", "--target", "codex");

        Assert.Equal((7, 7), (skill.ExitCode, cli.ExitCode));
        Assert.Equal(["SH-E012"], skill.ErrorCodes);
        Assert.Equal(["SH-E012"], cli.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task Uninstall_ignores_invalid_configuration_and_never_connects()
    {
        await Installed("pr-check", "claude");
        _host.WriteUserConfig("{ \"registries\": [ { \"name\": \"Bad Name\" } ] }");
        _registry.Http.Offline = true;

        var run = await Removed("pr-check");

        Assert.Equal(0, run.ExitCode);
        Assert.False(_repo.Exists(".claude"));
        Assert.False(run.Json.TryGetProperty("registry", out _));
    }

    [Fact]
    public async Task Text_output_summarizes_removals()
    {
        await Installed("pr-check", "claude");

        var run = await _host.RunAsync(_repo.Root, "uninstall", "pr-check");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("pr-check 1.2.0 → claude  removed", run.Stdout, StringComparison.Ordinal);
        Assert.Contains("移除 1 個項目：1 成功、0 失敗", run.Stdout, StringComparison.Ordinal);
    }
}
