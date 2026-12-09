using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T051：SC-005 單一 Skill 轉三種 CLI（子程序，含程式啟動）≤ 2 秒；暖機 1 次後取 5 次的中位數，單獨執行（PerformanceCollection）
[Collection(PerformanceCollection.Name)]
public sealed class ConvertPerformanceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-perf-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Single_skill_to_three_clis_finishes_within_two_seconds()
    {
        ConvertRunner.Run("examples/skill-format/full-example", Path.Combine(_root, "warmup"));

        var samples = Enumerable.Range(0, 5)
            .Select(i => ConvertRunner.Run("examples/skill-format/full-example", Path.Combine(_root, $"run-{i}")))
            .ToList();

        Assert.All(samples, s => Assert.Equal(0, s.ExitCode));
        var median = samples.Select(s => s.Elapsed).Order().ElementAt(2);
        Assert.True(median <= TimeSpan.FromSeconds(2), $"中位數耗時 {median.TotalMilliseconds:F0} ms，超過 2 秒");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
