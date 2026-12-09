using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T039：機密樣本執行後，stdout、stderr（--verbose）、gate-report.json、Markdown 摘要中都找不到假值（FR-003、US1-AS2）
public class GateSecretLeakTests
{
    // 與 Fixtures/secrets/ 中的假值相同（只在 tests/**/Fixtures/secrets/ 放行 gitleaks）；這裡分段組出，原始碼中沒有完整字串
    private static readonly string FakeValue = string.Join("-", "FakeValue", "For", "Test", "Only", "42");

    [Theory]
    [InlineData("text")]
    [InlineData("json")]
    [InlineData("annotations")]
    public async Task Fake_secret_never_appears_in_any_output(string format)
    {
        using var repo = GateSampleRepo.FromFixture("secrets", "one-secret");
        var report = Path.Combine(GateSampleRepo.FixturesRoot, "secrets", "gitleaks-report.json");
        Assert.Contains(FakeValue, await File.ReadAllTextAsync(report)); // 報告本身刻意保留 Match／Secret

        var output = repo.TempFile("gate-report.json");
        var summary = repo.TempFile("summary.md");
        string[] formatArgs = format == "annotations" ? ["--annotations"] : ["--format", format];
        var result = await RegistryCliRunner.RunProcessAsync(
            [.. repo.GateArgs("--secrets-report", report, "--out", output, "--summary", summary, "--verbose"), .. formatArgs]);

        Assert.Equal(30, result.ExitCode);
        var json = await File.ReadAllTextAsync(output);
        Assert.Contains("SH-E301", json);
        Assert.Contains("\"line\": 1", json);
        foreach (var (name, text) in new[] { ("stdout", result.Stdout), ("stderr", result.Stderr), ("gate-report.json", json), ("summary", await File.ReadAllTextAsync(summary)) })
        {
            Assert.False(text.Contains(FakeValue, StringComparison.Ordinal), $"{name} 含有假機密");
            Assert.False(text.Contains("Password=", StringComparison.Ordinal), $"{name} 含有命中行原文");
        }
    }
}
