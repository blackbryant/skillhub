using System.Text;
using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>T052：US3-AS1～AS4、AS6～AS8、AS11 與 update 的其他情境。JSON 以 schema 驗證；失敗時專案逐位元不變。</summary>
public sealed class UpdateScenarioTests : IDisposable
{
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly TestRegistry _registry = new();
    private readonly InstallerHost _host;

    public UpdateScenarioTests() => _host = new InstallerHost(_registry.Http);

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

    private async Task Installed(string skill, string version, string targets, params string[] extra)
    {
        var run = await RunJson(["install", $"{skill}@{version}", "--target", targets, .. extra]);
        Assert.Equal(0, run.ExitCode);
    }

    /// <summary>每個版本的 SKILL.md 內容不同（測試寫入）；<paramref name="withScripts"/> 為 false 時新版本少了 scripts/（AS3）。</summary>
    private static Func<CliTarget, byte[]?> Variant(string skill, string version, bool withScripts = true) => cli =>
        PackageBuilder.Raw([.. PackageBuilder.SnapshotFiles(skill, skill, cli)
            .Where(f => withScripts || !f.Path.Contains("/scripts/", StringComparison.Ordinal))
            .Select(f => (f.Path, Encoding.UTF8.GetString(f.Content) + (f.Path.EndsWith("/SKILL.md", StringComparison.Ordinal) ? $"\n<!-- {version} -->\n" : ""), 0))]);

    private TestRegistry Publish(string version, CliTarget[]? targets = null, bool withScripts = true, bool deprecated = false, string? reason = null, string skill = "pr-check") =>
        _registry.Publish(skill, version, targets ?? All, deprecated: deprecated, reason: reason, package: Variant(skill, version, withScripts));

    private static JsonElement Result(CliRun run, string cli, string skill = "pr-check") =>
        run.Json.GetProperty("results").EnumerateArray().Single(r => r.GetProperty("cli").GetString() == cli && r.GetProperty("skill").GetString() == skill);

    private JsonElement Installation(string skill, string cli) =>
        JsonDocument.Parse(_repo.ReadText("skillhub.lock.json")).RootElement.GetProperty("skills").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == skill).GetProperty("installations").EnumerateArray()
            .Single(i => i.GetProperty("cli").GetString() == cli);

    private static List<string?> Codes(JsonElement result, string kind) => result.GetProperty(kind).EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToList();

    [Fact]
    public async Task AS1_updates_within_the_major_and_hints_the_new_major()
    {
        Publish("1.2.0");
        Publish("1.3.0");
        Publish("1.3.1");
        Publish("2.0.0").ServeIndex();
        await Installed("pr-check", "1.2.0", "claude");

        var run = await RunJson("update", "pr-check");

        Assert.Equal(0, run.ExitCode);
        var result = Result(run, "claude");
        Assert.Equal(("updated", "1.2.0", "1.3.1"), (result.GetProperty("action").GetString(), result.GetProperty("fromVersion").GetString(), result.GetProperty("toVersion").GetString()));
        Assert.Contains("SH-W002", Codes(result, "warnings"));
        Assert.Contains("2.0.0", result.GetProperty("warnings").EnumerateArray().Single(w => w.GetProperty("code").GetString() == "SH-W002").GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("1.3.1", Installation("pr-check", "claude").GetProperty("version").GetString());
        Assert.EndsWith("<!-- 1.3.1 -->\n", _repo.ReadText(".claude/skills/pr-check/SKILL.md"), StringComparison.Ordinal);
        MiniJsonSchema.LockFile.AssertValid(_repo.ReadText("skillhub.lock.json"));
        RepoSnapshot.AssertNoTransactions(_repo.GitDir);
    }

    [Fact]
    public async Task AS2_major_flag_updates_across_majors()
    {
        Publish("1.2.0");
        Publish("1.3.1");
        Publish("2.0.0").ServeIndex();
        await Installed("pr-check", "1.2.0", "claude");

        var run = await RunJson("update", "pr-check", "--major");

        Assert.Equal("2.0.0", Result(run, "claude").GetProperty("toVersion").GetString());
        Assert.Equal("2.0.0", Installation("pr-check", "claude").GetProperty("version").GetString());
    }

    [Fact]
    public async Task AS3_files_dropped_by_the_new_version_are_deleted()
    {
        Publish("1.2.0");
        Publish("1.3.0", withScripts: false).ServeIndex();
        await Installed("pr-check", "1.2.0", "claude");

        var run = await RunJson("update", "pr-check");

        Assert.Equal(0, run.ExitCode);
        Assert.False(_repo.Exists(".claude/skills/pr-check/scripts"));
        Assert.Equal(
            [".claude/skills/pr-check/SKILL.md"],
            Installation("pr-check", "claude").GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString()));
        var lockFile = JsonDocument.Parse(_repo.ReadText("skillhub.lock.json")).RootElement;
        Assert.DoesNotContain(".claude/skills/pr-check/scripts", lockFile.GetProperty("createdDirectories").EnumerateArray().Select(d => d.GetString()));
    }

    [Fact]
    public async Task AS4_modified_file_stops_the_update_and_force_continues()
    {
        Publish("1.2.0");
        Publish("1.3.0").ServeIndex();
        await Installed("pr-check", "1.2.0", "claude");
        _repo.Write(".claude/skills/pr-check/SKILL.md", "我改過了\n");
        var before = RepoSnapshot.Take(_repo.Root);

        var stopped = await RunJson("update", "pr-check");

        Assert.Equal(5, stopped.ExitCode);
        var error = Result(stopped, "claude").GetProperty("errors").EnumerateArray().Single();
        Assert.Equal("SH-E011", error.GetProperty("code").GetString());
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], error.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);

        var forced = await RunJson("update", "pr-check", "--force");

        Assert.Equal(0, forced.ExitCode);
        Assert.Contains("SH-W010", Codes(Result(forced, "claude"), "warnings"));
        Assert.EndsWith("<!-- 1.3.0 -->\n", _repo.ReadText(".claude/skills/pr-check/SKILL.md"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AS6_without_a_skill_every_installed_skill_is_updated_and_listed()
    {
        Publish("1.2.0");
        Publish("1.3.0");
        Publish("1.0.0", skill: "log-redact");
        Publish("1.1.0", skill: "log-redact").ServeIndex();
        await Installed("pr-check", "1.2.0", "claude,codex");
        await Installed("log-redact", "1.0.0", "claude");

        var run = await RunJson("update");

        Assert.Equal(0, run.ExitCode);
        var results = run.Json.GetProperty("results").EnumerateArray().Select(r => (r.GetProperty("skill").GetString(), r.GetProperty("cli").GetString(), r.GetProperty("toVersion").GetString())).ToList();
        Assert.Equal([("log-redact", "claude", "1.1.0"), ("pr-check", "claude", "1.3.0"), ("pr-check", "codex", "1.3.0")], results);

        var text = await _host.RunAsync(_repo.Root, "update");
        Assert.Contains("更新 3 個項目：3 成功、0 失敗", text.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AS7_deprecated_current_without_upgrade_fails_without_downgrading()
    {
        Publish("1.2.0");
        Publish("1.3.0").ServeIndex();
        await Installed("pr-check", "1.3.0", "claude");
        var later = new TestRegistry(_registry.Http);
        later.Publish("pr-check", "1.2.0", All, package: Variant("pr-check", "1.2.0"))
            .Publish("pr-check", "1.3.0", All, deprecated: true, reason: "腳本會刪除錯誤的暫存資料夾", package: Variant("pr-check", "1.3.0"))
            .Publish("pr-check", "2.0.0", All, package: Variant("pr-check", "2.0.0"))
            .ServeIndex();
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("update", "pr-check");

        Assert.Equal(7, run.ExitCode);
        var result = Result(run, "claude");
        Assert.Equal("failed", result.GetProperty("action").GetString());
        Assert.Equal(["SH-E013"], Codes(result, "errors"));
        Assert.Contains("SH-W003", Codes(result, "warnings"));
        Assert.Contains("SH-W002", Codes(result, "warnings"));
        Assert.Contains("腳本會刪除錯誤的暫存資料夾", result.GetProperty("warnings").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("已是最新", run.Stdout, StringComparison.Ordinal);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task AS8_prerelease_upgrades_to_its_release()
    {
        Publish("1.3.0");
        Publish("1.4.0-beta.1");
        Publish("1.4.0").ServeIndex();
        await Installed("pr-check", "1.4.0-beta.1", "claude");

        var run = await RunJson("update", "pr-check");

        Assert.Equal("1.4.0", Result(run, "claude").GetProperty("toVersion").GetString());
    }

    [Fact]
    public async Task AS8_prerelease_without_a_higher_release_stays_and_is_up_to_date()
    {
        Publish("1.3.0");
        Publish("1.4.0-beta.1");
        Publish("1.4.0-beta.2").ServeIndex();
        await Installed("pr-check", "1.4.0-beta.1", "claude");
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await RunJson("update", "pr-check");

        Assert.Equal(0, run.ExitCode);
        var result = Result(run, "claude");
        Assert.Equal(("unchanged", "1.4.0-beta.1"), (result.GetProperty("action").GetString(), result.GetProperty("toVersion").GetString()));
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task AS11_updating_only_one_shared_cli_is_e009_and_both_together_succeed()
    {
        Publish("1.2.0");
        Publish("1.3.0").ServeIndex();
        await Installed("pr-check", "1.2.0", "codex,antigravity");
        var before = RepoSnapshot.Take(_repo.Root);

        var single = await RunJson("update", "pr-check", "--target", "antigravity");

        Assert.Equal(7, single.ExitCode);
        Assert.Equal(["SH-E009"], Codes(Result(single, "antigravity"), "errors"));
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);

        var both = await RunJson("update", "pr-check", "--target", "codex,antigravity");

        Assert.Equal(0, both.ExitCode);
        Assert.Equal("1.3.0", Installation("pr-check", "codex").GetProperty("version").GetString());
        Assert.Equal("1.3.0", Installation("pr-check", "antigravity").GetProperty("version").GetString());
    }

    [Fact]
    public async Task Nothing_installed_is_success_with_a_message()
    {
        Publish("1.2.0").ServeIndex();

        var json = await RunJson("update");
        var text = await _host.RunAsync(_repo.Root, "update");

        Assert.Equal(0, json.ExitCode);
        Assert.Empty(json.Json.GetProperty("results").EnumerateArray());
        Assert.Equal(0, text.ExitCode);
        Assert.Contains("沒有已安裝的 Skill", text.Stdout, StringComparison.Ordinal);
        Assert.Empty(_registry.Http.Requests);
        Assert.False(_repo.Exists("skillhub.lock.json"));
    }

    [Fact]
    public async Task Newer_version_without_the_cli_is_skipped_with_w008()
    {
        Publish("1.2.0");
        Publish("1.3.0", targets: [CliTarget.Claude]).ServeIndex();
        await Installed("pr-check", "1.2.0", "codex");

        var run = await RunJson("update", "pr-check");

        Assert.Equal(0, run.ExitCode);
        var result = Result(run, "codex");
        Assert.Equal("unchanged", result.GetProperty("action").GetString());
        Assert.Contains("SH-W008", Codes(result, "warnings"));
    }

    [Fact]
    public async Task Not_installed_skill_is_e012_without_network()
    {
        Publish("1.2.0").ServeIndex();
        await Installed("pr-check", "1.2.0", "claude");
        _registry.Http.Requests.Clear();

        var run = await RunJson("update", "log-redact");

        Assert.Equal(7, run.ExitCode);
        Assert.Equal(["SH-E012"], run.ErrorCodes);
        Assert.Empty(_registry.Http.Requests);
    }

    [Fact]
    public async Task Ci_and_json_differ_only_in_mode_and_audit_records_versions()
    {
        Publish("1.2.0");
        Publish("1.3.0").ServeIndex();
        await Installed("pr-check", "1.2.0", "claude");

        var run = await _host.RunAsync(_repo.Root, "update", "pr-check", "--ci");

        MiniJsonSchema.InstallerResult.AssertValid(run.Stdout);
        Assert.Equal("ci", run.Json.GetProperty("mode").GetString());
        Assert.Equal("update", run.Json.GetProperty("command").GetString());
        var entry = JsonDocument.Parse(_host.AuditLines().Last()).RootElement;
        Assert.Equal(("update", "1.2.0", "1.3.0", "updated"), (entry.GetProperty("command").GetString(), entry.GetProperty("fromVersion").GetString(), entry.GetProperty("toVersion").GetString(), entry.GetProperty("result").GetString()));
    }

    [Fact]
    public async Task SC003_update_that_renames_a_script_then_uninstall_restores_the_original_state()
    {
        // QA P11-1：新版本把 scripts/check.ps1 改名為 scripts/new.ps1；之後 uninstall 必須回到安裝前狀態
        Publish("1.2.0");
        _registry.Publish("pr-check", "1.3.0", All, package: cli => PackageBuilder.Raw([
            .. PackageBuilder.SnapshotFiles("pr-check", "pr-check", cli).Select(f => (
                f.Path.Contains("/scripts/", StringComparison.Ordinal) ? f.Path[..(f.Path.LastIndexOf('/') + 1)] + "new.ps1" : f.Path,
                Encoding.UTF8.GetString(f.Content),
                0))])).ServeIndex();
        var before = RepoSnapshot.Take(_repo.Root);
        await Installed("pr-check", "1.2.0", "claude,codex,antigravity");

        var update = await RunJson("update", "pr-check");

        Assert.Equal(0, update.ExitCode);
        Assert.True(_repo.Exists(".claude/skills/pr-check/scripts/new.ps1"));
        Assert.Contains(".claude/skills/pr-check/scripts", JsonDocument.Parse(_repo.ReadText("skillhub.lock.json")).RootElement.GetProperty("createdDirectories").EnumerateArray().Select(d => d.GetString()));

        Assert.Equal(0, (await RunJson("uninstall", "pr-check")).ExitCode);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }
}
