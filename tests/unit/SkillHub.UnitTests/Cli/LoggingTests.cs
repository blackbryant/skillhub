using Serilog;
using Serilog.Core;
using Serilog.Events;
using SkillHub.Cli;

namespace SkillHub.UnitTests.Cli;

// T055：research R11 — 日誌只記錄路徑、錯誤碼與耗時，不記錄 Skill 指令內容或腳本內容
public class LoggingTests
{
    private sealed class CollectingSink : ILogEventSink
    {
        public List<string> Messages { get; } = [];

        public void Emit(LogEvent logEvent) => Messages.Add(logEvent.RenderMessage() + " " + logEvent.Exception);
    }

    [Fact]
    public async Task Verbose_logs_do_not_contain_body_or_script_content()
    {
        var dir = Directory.CreateTempSubdirectory("skillhub-log-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "scripts"));
            await File.WriteAllTextAsync(Path.Combine(dir, "scripts", "check.ps1"), "Write-Output SCRIPT-MARKER-7f3a");
            await File.WriteAllTextAsync(Path.Combine(dir, "SKILL.md"),
                "---\nname: demo\nversion: 1.0.0\ndescription: 說明\nowner: \"@example-org/t\"\ntargets: [claude]\nscripts: [scripts/check.ps1]\n---\nBODY-MARKER-91c2 Password=fake-value\n");

            var sink = new CollectingSink();
            var logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();

            var exit = await CliApp.RunAsync(["validate", dir, "--verbose"], new StringWriter(), new StringWriter(), logger);

            Assert.Equal(0, exit);
            Assert.NotEmpty(sink.Messages);
            Assert.All(sink.Messages, m =>
            {
                Assert.DoesNotContain("BODY-MARKER-91c2", m);
                Assert.DoesNotContain("Password", m);
                Assert.DoesNotContain("SCRIPT-MARKER-7f3a", m);
            });
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Default_level_writes_nothing_to_stderr_for_a_normal_run()
    {
        var stderr = new StringWriter();
        var exit = await CliApp.RunAsync(["validate", Path.Combine(Path.GetTempPath(), "skillhub-missing-" + Guid.NewGuid())], new StringWriter(), stderr);

        Assert.Equal(10, exit);
        Assert.Equal("", stderr.ToString());
    }
}
