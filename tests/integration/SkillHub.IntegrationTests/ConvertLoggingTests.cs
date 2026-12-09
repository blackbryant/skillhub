using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T052：--verbose 日誌走 stderr，只記錄路徑、碼與耗時；不含指令內容與腳本內容
public sealed class ConvertLoggingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-log-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Verbose_logs_go_to_stderr_without_instruction_or_script_content()
    {
        var run = ConvertRunner.Run("examples/skill-format/full-example", Path.Combine(_root, "out"), "--ci", "--verbose");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("[DBG]", run.Stderr);
        Assert.Contains("SKILL.md", run.Stderr);
        foreach (var secret in new[] { "提交 PR 前，請依序執行", "dotnet build", "OWASP", "Write-Output", "skillhub full example", "範例腳本" })
        {
            Assert.DoesNotContain(secret, run.Stderr);
        }

        using var json = System.Text.Json.JsonDocument.Parse(run.Stdout);
        Assert.DoesNotContain("[DBG]", run.Stdout);
    }

    [Fact]
    public void Failure_logs_codes_but_not_the_offending_syntax()
    {
        var run = ConvertRunner.Run("Fixtures/convert/claude-shell", Path.Combine(_root, "fail"), "--target", "claude", "--verbose");

        Assert.Equal(20, run.ExitCode);
        Assert.Contains("SH-E212", run.Stderr);
        Assert.DoesNotContain("!`", run.Stderr);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
