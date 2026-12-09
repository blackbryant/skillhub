using System.Diagnostics;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

/// <summary>效能測試單獨執行：與其他測試類別並行時量到的是機器負載，不是 gate 本身。</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerformanceCollection
{
    public const string Name = "performance";
}

// T096：10 個 Skill（假 registry、不連網）的 gate ≤ 5 秒（plan Performance Goals）
[Collection(PerformanceCollection.Name)]
public class GatePerformanceTests(Xunit.Abstractions.ITestOutputHelper output)
{
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Ten_skills_finish_within_budget()
    {
        using var repo = GateSampleRepo.Empty();
        for (var i = 0; i < 10; i++)
        {
            repo.Repo.Write($"skills/perf-{i}/SKILL.md",
                $"---\nname: perf-{i}\nversion: 1.0.0\ndescription: 效能測試樣本 {i}\nowner: \"@example-org/dev-team-a\"\ntargets: [claude, codex, antigravity]\nscripts: [scripts/run.ps1]\n---\n執行 dotnet test 並整理結果。\n");
            repo.Repo.Write($"skills/perf-{i}/scripts/run.ps1", "dotnet test --configuration Release\nWrite-Output 'done'\n");
            repo.Repo.Write($"skills/perf-{i}/references/notes.md", string.Concat(Enumerable.Repeat("說明文字。\n", 200)));
        }

        repo.CommitHead();
        var args = repo.GateArgs("--secrets-report", repo.EmptyReport, "--format", "json");

        // 第一次執行包含 JIT 與 git 首次啟動，不計時
        var warmup = await RegistryCliRunner.RunInProcessAsync(new FakePackageRegistryHandler(), args);
        Assert.True(warmup.ExitCode == 0, warmup.Stdout + warmup.Stderr);

        var stopwatch = Stopwatch.StartNew();
        var result = await RegistryCliRunner.RunInProcessAsync(new FakePackageRegistryHandler(), args);
        stopwatch.Stop();

        Assert.Equal(0, result.ExitCode);
        output.WriteLine($"gate 10 skills: {stopwatch.Elapsed.TotalSeconds:0.000}s");
        Assert.True(stopwatch.Elapsed <= Budget, $"gate 10 個 Skill 花了 {stopwatch.Elapsed.TotalSeconds:0.00} 秒（上限 {Budget.TotalSeconds} 秒）");
    }
}
