using System.Text;
using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>T036：US1-AS1～AS8（quickstart §2）。檔案與 002 快照逐位元比對；lock 檔（去掉 installedAt）與結束碼；JSON 以 schema 驗證。</summary>
public sealed class InstallScenarioTests : IDisposable
{
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly TestRegistry _registry = new();
    private readonly InstallerHost _host;

    public InstallScenarioTests() => _host = new InstallerHost(_registry.Http);

    public void Dispose()
    {
        _host.Dispose();
        _repo.Dispose();
    }

    private Task<CliRun> Run(params string[] args) => _host.RunAsync(_repo.Root, args);

    private async Task<CliRun> RunJson(params string[] args)
    {
        var run = await Run([.. args, "--format", "json"]);
        MiniJsonSchema.InstallerResult.AssertValid(run.Stdout);
        Assert.Equal(run.ExitCode, run.Json.GetProperty("exitCode").GetInt32());
        return run;
    }

    private void AssertMatchesSnapshot(string snapshot, string skill, CliTarget cli)
    {
        var expected = PackageBuilder.SnapshotFiles(snapshot, skill, cli).Where(f => !f.Path.StartsWith(".skillhub/", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(expected);
        foreach (var (path, content) in expected)
        {
            Assert.True(_repo.Exists(path), $"{path} 沒有安裝");
            Assert.Equal(content, _repo.Read(path));
        }
    }

    private JsonElement Lock() => JsonDocument.Parse(_repo.ReadText("skillhub.lock.json")).RootElement;

    private static JsonElement Installation(JsonElement lockFile, string skill, string cli) =>
        lockFile.GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("name").GetString() == skill)
            .GetProperty("installations").EnumerateArray().Single(i => i.GetProperty("cli").GetString() == cli);

    [Fact]
    public async Task AS1_installs_to_claude_with_lock_file()
    {
        _registry.Publish("pr-check", "1.2.0", All, minCli: new Dictionary<CliTarget, string> { [CliTarget.Claude] = "2.0" }).ServeIndex();

        var run = await RunJson("install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        AssertMatchesSnapshot("pr-check", "pr-check", CliTarget.Claude);
        Assert.False(_repo.Exists(".agents"));
        var lockText = _repo.ReadText("skillhub.lock.json");
        MiniJsonSchema.LockFile.AssertValid(lockText);
        Assert.DoesNotContain("\r", lockText, StringComparison.Ordinal);
        Assert.EndsWith("}\n", lockText, StringComparison.Ordinal);
        var lockFile = Lock();
        Assert.Equal("1.0", lockFile.GetProperty("lockVersion").GetString());
        Assert.Equal(
            [".claude", ".claude/skills", ".claude/skills/pr-check", ".claude/skills/pr-check/scripts"],
            lockFile.GetProperty("createdDirectories").EnumerateArray().Select(d => d.GetString()));
        Assert.False(lockFile.TryGetProperty("agentsMd", out _));
        var claude = Installation(lockFile, "pr-check", "claude");
        Assert.Equal("1.2.0", claude.GetProperty("version").GetString());
        Assert.Equal("native", claude.GetProperty("mode").GetString());
        Assert.Equal(TestRegistry.IndexUrl, claude.GetProperty("registry").GetString());
        Assert.Equal(IndexBuilder.Sha256(_registry.Packages[TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude)]), claude.GetProperty("packageSha256").GetString());
        Assert.Equal("2.0", claude.GetProperty("minCli").GetString());
        Assert.Equal("2026-12-09T20:15:00+08:00", claude.GetProperty("installedAt").GetString());
        var files = claude.GetProperty("files").EnumerateArray().ToList();
        Assert.Equal([".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1"], files.Select(f => f.GetProperty("path").GetString()));
        Assert.All(files, f => Assert.Equal(IndexBuilder.Sha256(_repo.Read(f.GetProperty("path").GetString()!)), f.GetProperty("sha256").GetString()));

        var result = run.Json.GetProperty("results").EnumerateArray().Single();
        Assert.Equal("installed", result.GetProperty("action").GetString());
        Assert.Equal("2.0", result.GetProperty("minCli").GetString());
        Assert.Contains("SH-W011", run.WarningCodes);
        Assert.Equal("network", run.Json.GetProperty("registry").GetProperty("source").GetString());
        RepoSnapshot.AssertNoTransactions(_repo.GitDir);
    }

    [Fact]
    public async Task AS1_text_output_lists_files_and_summary()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();

        var run = await Run("install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("Registry：official（" + TestRegistry.IndexUrl + "）", run.Stdout, StringComparison.Ordinal);
        Assert.Contains("OK    pr-check 1.2.0 → claude  installed", run.Stdout, StringComparison.Ordinal);
        Assert.Contains("      .claude/skills/pr-check/SKILL.md", run.Stdout, StringComparison.Ordinal);
        Assert.Contains("安裝 1 個項目：1 成功、0 失敗；lock 檔 skillhub.lock.json", run.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(_repo.Root, run.Stdout, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AS2_installs_to_claude_and_codex()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();

        var run = await RunJson("install", "pr-check", "--target", "codex,claude");

        Assert.Equal(0, run.ExitCode);
        var results = run.Json.GetProperty("results").EnumerateArray().ToList();
        Assert.Equal(["claude", "codex"], results.Select(r => r.GetProperty("cli").GetString()));
        Assert.All(results, r => Assert.Equal("installed", r.GetProperty("action").GetString()));
        AssertMatchesSnapshot("pr-check", "pr-check", CliTarget.Claude);
        AssertMatchesSnapshot("pr-check", "pr-check", CliTarget.Codex);
        Assert.False(_repo.Exists(".skillhub"), "原生方式不寫 .skillhub/agents-md/");
        Assert.False(_repo.Exists("AGENTS.md"));
        var lockFile = Lock();
        Assert.Equal("native", Installation(lockFile, "pr-check", "codex").GetProperty("mode").GetString());
        Assert.Equal("native", Installation(lockFile, "pr-check", "claude").GetProperty("mode").GetString());
    }

    [Fact]
    public async Task AS3_picks_highest_ga_and_installs_prerelease_only_when_requested()
    {
        _registry
            .Publish("pr-check", "1.2.0", All)
            .Publish("pr-check", "1.3.0", All)
            .Publish("pr-check", "1.4.0-beta.1", All)
            .ServeIndex();

        var ga = await RunJson("install", "pr-check", "--target", "claude");
        var pre = await RunJson("install", "pr-check@1.4.0-beta.1", "--target", "antigravity");

        Assert.Equal(0, ga.ExitCode);
        Assert.Equal("1.3.0", Installation(Lock(), "pr-check", "claude").GetProperty("version").GetString());
        Assert.Equal(0, pre.ExitCode);
        Assert.Equal("1.4.0-beta.1", Installation(Lock(), "pr-check", "antigravity").GetProperty("version").GetString());
    }

    [Fact]
    public async Task AS4_agents_md_mode_only_changes_agents_md_and_warns_about_scripts()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        const string Existing = "# 專案說明\r\n\r\n既有內容\r\n";
        _repo.Write("AGENTS.md", Existing);

        var run = await RunJson("install", "pr-check", "--target", "codex", "--codex-mode", "agents-md");

        Assert.Equal(0, run.ExitCode);
        Assert.False(_repo.Exists(".agents"));
        Assert.False(_repo.Exists(".skillhub"));
        var agentsMd = _repo.ReadText("AGENTS.md");
        Assert.StartsWith(Existing, agentsMd, StringComparison.Ordinal);
        var block = Encoding.UTF8.GetString(PackageBuilder.SnapshotFiles("pr-check", "pr-check", CliTarget.Codex).Single(f => f.Path == ".skillhub/agents-md/pr-check.md").Content);
        // 最後一行不是空行 → 加一個分隔空行（research R11），換行沿用檔案的 CRLF
        Assert.Equal(Existing + "\r\n" + block.Replace("\n", "\r\n", StringComparison.Ordinal), agentsMd);
        Assert.Contains("SH-W001", run.WarningCodes);
        var result = run.Json.GetProperty("results").EnumerateArray().Single();
        Assert.Equal("agents-md", result.GetProperty("mode").GetString());
        Assert.Equal(["AGENTS.md"], result.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        var lockFile = Lock();
        Assert.False(lockFile.GetProperty("agentsMd").GetProperty("createdBySkillHub").GetBoolean());
        var codex = Installation(lockFile, "pr-check", "codex");
        Assert.Empty(codex.GetProperty("files").EnumerateArray());
        Assert.True(codex.GetProperty("agentsMdBlock").GetProperty("separatorAdded").GetBoolean());
        Assert.Empty(lockFile.GetProperty("createdDirectories").EnumerateArray());
    }

    [Fact]
    public async Task AS4_agents_md_is_created_when_missing()
    {
        _registry.Publish("gherkin-to-tests", "1.0.0", All).ServeIndex();

        var run = await RunJson("install", "gherkin-to-tests", "--target", "codex", "--codex-mode", "agents-md");

        Assert.Equal(0, run.ExitCode);
        Assert.DoesNotContain("SH-W001", run.WarningCodes);
        var block = PackageBuilder.SnapshotFiles("gherkin-to-tests", "gherkin-to-tests", CliTarget.Codex).Single(f => f.Path.EndsWith(".md", StringComparison.Ordinal) && f.Path.StartsWith(".skillhub/", StringComparison.Ordinal)).Content;
        Assert.Equal(block, _repo.Read("AGENTS.md"));
        Assert.True(Lock().GetProperty("agentsMd").GetProperty("createdBySkillHub").GetBoolean());
    }

    [Fact]
    public async Task AS4_separator_line_is_added_after_non_blank_last_line()
    {
        _registry.Publish("gherkin-to-tests", "1.0.0", All).ServeIndex();
        _repo.Write("AGENTS.md", "既有內容");

        var run = await Run("install", "gherkin-to-tests", "--target", "codex", "--codex-mode", "agents-md");

        Assert.Equal(0, run.ExitCode);
        Assert.StartsWith("既有內容\n\n<!-- skillhub:gherkin-to-tests -->", _repo.ReadText("AGENTS.md"), StringComparison.Ordinal);
        Assert.True(Installation(Lock(), "gherkin-to-tests", "codex").GetProperty("agentsMdBlock").GetProperty("separatorAdded").GetBoolean());
    }

    [Fact]
    public async Task AS5_reinstalling_same_version_is_unchanged_and_does_not_rewrite()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check", "--target", "claude")).ExitCode);
        var skillFile = _repo.Full(".claude/skills/pr-check/SKILL.md");
        var past = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(skillFile, past);
        File.SetLastWriteTimeUtc(_repo.Full("skillhub.lock.json"), past);
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("unchanged", run.Json.GetProperty("results")[0].GetProperty("action").GetString());
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
        Assert.Equal(past, File.GetLastWriteTimeUtc(skillFile));
        Assert.Equal(past, File.GetLastWriteTimeUtc(_repo.Full("skillhub.lock.json")));
    }

    [Fact]
    public async Task AS5_missing_file_is_repaired()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check", "--target", "claude")).ExitCode);
        File.Delete(_repo.Full(".claude/skills/pr-check/scripts/check.ps1"));

        var run = await RunJson("install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        var result = run.Json.GetProperty("results")[0];
        Assert.Equal("repaired", result.GetProperty("action").GetString());
        Assert.Equal([".claude/skills/pr-check/scripts/check.ps1"], result.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        AssertMatchesSnapshot("pr-check", "pr-check", CliTarget.Claude);
    }

    [Fact]
    public async Task AS5_modified_file_stops_with_e011()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check", "--target", "claude")).ExitCode);
        _repo.Write(".claude/skills/pr-check/SKILL.md", "改過了\n");
        File.Delete(_repo.Full(".claude/skills/pr-check/scripts/check.ps1"));
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("install", "pr-check", "--target", "claude");

        Assert.Equal(5, run.ExitCode);
        Assert.Equal(["SH-E011"], run.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task AS6_other_version_installed_fails_with_e008_and_changes_nothing()
    {
        _registry.Publish("pr-check", "1.2.0", All).Publish("pr-check", "1.3.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check@1.2.0", "--target", "claude")).ExitCode);
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("install", "pr-check@1.3.0", "--target", "claude", "--force");

        Assert.Equal(7, run.ExitCode);
        Assert.Equal(["SH-E008"], run.ErrorCodes);
        Assert.Contains("skillhub update pr-check@1.3.0 --target claude", run.Stdout, StringComparison.Ordinal);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task AS7_codex_and_antigravity_share_files_written_once()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();

        var run = await RunJson("install", "pr-check", "--target", "antigravity,codex");

        Assert.Equal(0, run.ExitCode);
        AssertMatchesSnapshot("pr-check", "pr-check", CliTarget.Antigravity);
        var lockFile = Lock();
        var codex = Installation(lockFile, "pr-check", "codex");
        var antigravity = Installation(lockFile, "pr-check", "antigravity");
        Assert.Equal(codex.GetProperty("files").GetRawText(), antigravity.GetProperty("files").GetRawText());
        Assert.NotEqual(codex.GetProperty("packageSha256").GetString(), antigravity.GetProperty("packageSha256").GetString());
        Assert.Equal(
            [".agents", ".agents/skills", ".agents/skills/pr-check", ".agents/skills/pr-check/scripts"],
            lockFile.GetProperty("createdDirectories").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(["installed", "installed"], run.Json.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("action").GetString()));
    }

    [Fact]
    public async Task AS8_shared_cli_with_different_version_fails_with_e009()
    {
        _registry.Publish("pr-check", "1.2.0", All).Publish("pr-check", "1.3.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check@1.2.0", "--target", "codex")).ExitCode);
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("install", "pr-check@1.3.0", "--target", "antigravity");

        Assert.Equal(7, run.ExitCode);
        Assert.Equal(["SH-E009"], run.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task Adding_antigravity_with_same_version_reuses_shared_files()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check", "--target", "codex")).ExitCode);

        var run = await RunJson("install", "pr-check", "--target", "antigravity");

        Assert.Equal(0, run.ExitCode);
        var lockFile = Lock();
        Assert.Equal(Installation(lockFile, "pr-check", "codex").GetProperty("files").GetRawText(), Installation(lockFile, "pr-check", "antigravity").GetProperty("files").GetRawText());
    }

    [Fact]
    public async Task Unsupported_cli_fails_only_that_unit()
    {
        _registry.Publish("log-redact", "1.0.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();

        var run = await RunJson("install", "log-redact", "--target", "claude,codex");

        Assert.Equal(2, run.ExitCode);
        var results = run.Json.GetProperty("results").EnumerateArray().ToList();
        Assert.Equal("installed", results[0].GetProperty("action").GetString());
        Assert.Equal("failed", results[1].GetProperty("action").GetString());
        Assert.Equal("SH-E002", results[1].GetProperty("errors")[0].GetProperty("code").GetString());
        AssertMatchesSnapshot("log-redact", "log-redact", CliTarget.Claude);
    }

    // QA N1：--codex-mode agents-md 的 codex 是獨立單位，不與 antigravity 成對
    [Fact]
    public async Task N1_codex_agents_md_is_an_independent_unit()
    {
        _registry.Publish("log-redact", "1.0.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();

        var run = await RunJson("install", "log-redact", "--target", "codex,antigravity", "--codex-mode", "agents-md");

        Assert.Equal(2, run.ExitCode);
        var results = run.Json.GetProperty("results").EnumerateArray().ToList();
        var codex = results.Single(r => r.GetProperty("cli").GetString() == "codex");
        var antigravity = results.Single(r => r.GetProperty("cli").GetString() == "antigravity");
        Assert.Equal("SH-E002", codex.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Equal("installed", antigravity.GetProperty("action").GetString());
        AssertMatchesSnapshot("log-redact", "log-redact", CliTarget.Antigravity);
        Assert.False(_repo.Exists("AGENTS.md"));
    }

    // QA N1：成對單位（codex 原生＋antigravity）——其中一個完全不被支援 → SH-E002；兩者都有支援但沒有共同版本 → SH-E009
    [Fact]
    public async Task N1_pair_with_one_cli_never_supported_is_e002()
    {
        _registry.Publish("log-redact", "1.0.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("install", "log-redact", "--target", "codex,antigravity");

        Assert.Equal(2, run.ExitCode);
        Assert.Equal(["SH-E002", "SH-E002"], run.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task N1_pair_without_common_version_is_e009()
    {
        _registry
            .Publish("pr-check", "1.0.0", [CliTarget.Claude, CliTarget.Codex])
            .Publish("pr-check", "1.1.0", [CliTarget.Claude, CliTarget.Antigravity])
            .ServeIndex();
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("install", "pr-check", "--target", "codex,antigravity");

        Assert.Equal(7, run.ExitCode);
        Assert.Equal(["SH-E009", "SH-E009"], run.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task Skill_not_found_is_a_top_level_error()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();

        var run = await RunJson("install", "pr-chek", "--target", "claude");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("SH-E001", run.Json.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Empty(run.Json.GetProperty("results").EnumerateArray());
        Assert.False(_repo.Exists("skillhub.lock.json"));
    }

    [Fact]
    public async Task Codex_mode_switch_requires_force_and_removes_old_mode()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await Run("install", "pr-check", "--target", "codex")).ExitCode);

        var refused = await RunJson("install", "pr-check", "--target", "codex", "--codex-mode", "agents-md");
        var switched = await RunJson("install", "pr-check", "--target", "codex", "--codex-mode", "agents-md", "--force");

        Assert.Equal(5, refused.ExitCode);
        Assert.Equal(["SH-E010"], refused.ErrorCodes);
        Assert.Equal(0, switched.ExitCode);
        Assert.Equal("switched", switched.Json.GetProperty("results")[0].GetProperty("action").GetString());
        Assert.Contains("SH-W010", switched.WarningCodes);
        Assert.False(_repo.Exists(".agents"), "舊方式的檔案與 SkillHub 建立的資料夾都要移除");
        Assert.True(_repo.Exists("AGENTS.md"));
        var lockFile = Lock();
        Assert.Equal("agents-md", Installation(lockFile, "pr-check", "codex").GetProperty("mode").GetString());
        Assert.Empty(lockFile.GetProperty("createdDirectories").EnumerateArray());
        Assert.True(lockFile.GetProperty("agentsMd").GetProperty("createdBySkillHub").GetBoolean());
    }

    [Fact]
    public async Task Audit_records_every_unit_without_tokens()
    {
        _registry.Publish("log-redact", "1.0.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();

        await Run("install", "log-redact", "--target", "claude,codex");

        var lines = _host.AuditLines();
        Assert.Equal(2, lines.Count);
        var entries = lines.Select(l => JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal(["installed", "failed"], entries.Select(e => e.GetProperty("result").GetString()));
        Assert.Equal("SH-E002", entries[1].GetProperty("code").GetString());
        Assert.Equal("install", entries[0].GetProperty("command").GetString());
        Assert.Equal(TestRegistry.IndexUrl, entries[0].GetProperty("registry").GetString());
        Assert.Equal(64, entries[0].GetProperty("packageSha256").GetString()!.Length);
        Assert.Equal(_repo.Root.Replace('\\', '/'), entries[0].GetProperty("repo").GetString());
    }

    [Fact]
    public async Task Redirect_to_release_assets_host_succeeds_without_authorization()
    {
        _registry.Publish("pr-check", "1.2.0", All, redirect: true).ServeIndex();

        var run = await Run("install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains(_registry.Http.Requests, r => r.Host == "release-assets.githubusercontent.com");
        Assert.All(_registry.Http.Requests, r => Assert.False(r.HasAuthorization));
        Assert.All(_registry.Http.Requests, r => Assert.StartsWith("skillhub/", r.UserAgent, StringComparison.Ordinal));
    }
}
