using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

public class CliProcessTests
{
    // T021：US1、SC-001
    [Fact]
    public void Seed_samples_all_pass()
    {
        var run = CliRunner.Run("validate", "Fixtures/seed");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("PASS  Fixtures/seed/gherkin-to-tests/SKILL.md", run.Stdout);
        Assert.Contains("PASS  Fixtures/seed/log-redact/SKILL.md", run.Stdout);
        Assert.Contains("PASS  Fixtures/seed/pr-check/SKILL.md", run.Stdout);
        Assert.DoesNotContain("FAIL", run.Stdout);
        Assert.Contains("name=pr-check  version=1.0.0  owner=@example-org/dev-team-a  targets=claude,codex,antigravity", run.Stdout);
        Assert.Contains("name=log-redact  version=1.0.0  owner=@example-org/dev-team-b  targets=claude,antigravity", run.Stdout);
        Assert.Contains("scripts: scripts/check.ps1", run.Stdout);
        Assert.Contains("驗證 3 份 Skill：3 通過、0 失敗；錯誤 0 筆、警告 0 筆", run.Stdout);
    }

    [Fact]
    public void Claude_and_antigravity_only_lists_two_targets()
    {
        var run = CliRunner.Run("validate", "Fixtures/valid/claude-antigravity-only");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("targets=claude,antigravity", run.Stdout);
        Assert.DoesNotContain("codex", run.Stdout);
    }

    [Fact]
    public void Skill_with_scripts_lists_scripts_with_forward_slashes()
    {
        var run = CliRunner.Run("validate", "Fixtures/valid/with-scripts/SKILL.md");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("scripts: scripts/a.ps1, scripts/sub/b.sh", run.Stdout);
    }
}

public class CliCiModeTests
{
    // T049：US3 — CI 呼叫模式與結束碼
    [Fact]
    public void Ci_stdout_is_a_single_json_document_without_color()
    {
        var run = CliRunner.Run("validate", "Fixtures/seed", "--ci");

        Assert.Equal(0, run.ExitCode);
        using var json = System.Text.Json.JsonDocument.Parse(run.Stdout);
        Assert.True(json.RootElement.GetProperty("passed").GetBoolean());
        Assert.False(run.Stdout.Contains('\u001b'), "CI 模式的輸出不應含 ANSI 色碼");
    }

    [Fact]
    public void Verbose_logs_go_to_stderr_only()
    {
        var run = CliRunner.Run("validate", "Fixtures/seed", "--ci", "--verbose");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("[DBG]", run.Stderr);
        using var json = System.Text.Json.JsonDocument.Parse(run.Stdout);
        Assert.DoesNotContain("[DBG]", run.Stdout);
    }

    [Fact]
    public void Ci_mode_returns_10_when_any_skill_fails()
    {
        var run = CliRunner.Run("validate", "Fixtures/invalid/three-errors", "--ci");

        Assert.Equal(10, run.ExitCode);
        using var json = System.Text.Json.JsonDocument.Parse(run.Stdout);
        Assert.Equal(3, json.RootElement.GetProperty("summary").GetProperty("errors").GetInt32());
    }

    [Fact]
    public void Missing_path_argument_returns_64_with_SH_E190_on_stderr()
    {
        var run = CliRunner.Run("validate");

        Assert.Equal(64, run.ExitCode);
        Assert.Contains("SH-E190", run.Stderr);
        Assert.Equal("", run.Stdout);
    }

    [Fact]
    public void Help_and_version_exit_zero()
    {
        Assert.Equal(0, CliRunner.Run("--help").ExitCode);
        var version = CliRunner.Run("--version");
        Assert.Equal(0, version.ExitCode);
        Assert.StartsWith("skillhub 0.1.0", version.Stdout);
    }
}
