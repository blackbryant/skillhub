using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// T053：SC-005 單一 Skill 驗證（含程式啟動）< 1 秒
public class PerformanceTests
{
    [Fact]
    public void Single_skill_validation_finishes_within_one_second()
    {
        CliRunner.Run("validate", "Fixtures/seed/pr-check");

        var samples = Enumerable.Range(0, 3)
            .Select(_ => CliRunner.Run("validate", "Fixtures/seed/pr-check"))
            .ToList();

        Assert.All(samples, s => Assert.Equal(0, s.ExitCode));
        var median = samples.Select(s => s.Elapsed).Order().ElementAt(1);
        Assert.True(median < TimeSpan.FromSeconds(1), $"中位數耗時 {median.TotalMilliseconds:F0} ms，超過 1 秒");
    }
}
