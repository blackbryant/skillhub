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
        Assert.Contains("name=pr-check  version=1.0.0  owner=@example-org/dev-team-a  targets=claude,codex,gemini", run.Stdout);
        Assert.Contains("name=log-redact  version=1.0.0  owner=@example-org/dev-team-b  targets=claude,gemini", run.Stdout);
        Assert.Contains("scripts: scripts/check.ps1", run.Stdout);
        Assert.Contains("驗證 3 份 Skill：3 通過、0 失敗；錯誤 0 筆、警告 0 筆", run.Stdout);
    }

    [Fact]
    public void Claude_and_gemini_only_lists_two_targets()
    {
        var run = CliRunner.Run("validate", "Fixtures/valid/claude-gemini-only");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("targets=claude,gemini", run.Stdout);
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
