namespace SkillHub.IntegrationTests.Support;

/// <summary>
/// 效能測試單獨執行：xUnit 會在所有可並行的測試類別結束後才執行 <c>DisableParallelization</c> 的 collection。
/// 與其他啟動子程序的測試同時跑時量到的是 CI 機器的負載，不是產品本身（PR #6 ubuntu 曾量到 4 秒）。
/// 門檻（SC-005）不放寬。
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerformanceCollection
{
    public const string Name = "performance";
}
