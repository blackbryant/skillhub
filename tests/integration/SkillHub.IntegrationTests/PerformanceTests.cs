using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// T053：SC-005 單一 Skill 驗證（含程式啟動）< 1 秒；暖機 1 次後取 5 次的中位數，單獨執行（PerformanceCollection）
[Collection(PerformanceCollection.Name)]
public class PerformanceTests
{
    [Fact]
    public void Single_skill_validation_finishes_within_one_second()
    {
        CliRunner.Run("validate", "Fixtures/seed/pr-check");

        var samples = Enumerable.Range(0, 5)
            .Select(_ => CliRunner.Run("validate", "Fixtures/seed/pr-check"))
            .ToList();

        Assert.All(samples, s => Assert.Equal(0, s.ExitCode));
        var median = samples.Select(s => s.Elapsed).Order().ElementAt(2);
        Assert.True(median < TimeSpan.FromSeconds(1), $"中位數耗時 {median.TotalMilliseconds:F0} ms，超過 1 秒");
    }
}
