namespace SkillHub.Application.Registry.Coverage;

/// <summary>Cobertura 中的一行（組件＋正規化後的原始檔路徑＋行號）。</summary>
public sealed record CoverageLine(string Assembly, string File, int Number, int Hits);

/// <summary>TRX 中的一筆測試結果。</summary>
public sealed record TestOutcome(string Name, TestOutcomeKind Kind);

public enum TestOutcomeKind
{
    Passed,
    Failed,
    Skipped,
    Other,
}

public sealed record AssemblyCoverage(string Assembly, int CoveredLines, int TotalLines, bool MeetsThreshold)
{
    /// <summary>百分比；沒有可量測行時為 0。</summary>
    public decimal Percent => TotalLines == 0 ? 0m : CoveredLines * 100m / TotalLines;
}

public sealed record TestCounts(int Passed, int Failed, int Skipped, IReadOnlyList<string> SkippedTests);

/// <summary>覆蓋率與略過數的判定（contracts/registry-cli.md coverage）。</summary>
public sealed record CoverageVerdict(decimal Threshold, int MaxSkipped, IReadOnlyList<AssemblyCoverage> Assemblies, TestCounts Tests)
{
    public bool SkippedWithinLimit => Tests.Skipped <= MaxSkipped;

    public bool Passed => Assemblies.All(a => a.MeetsThreshold) && SkippedWithinLimit;
}

/// <summary>
/// data-model §3：以 (組件, 原始檔路徑, 行號) 合併所有報告，同一行任一份 hits &gt; 0 即算覆蓋；只計算指定組件，各組件各自計算。
/// 組件沒有任何資料 → 0 行、未達標（不可預設通過）。
/// </summary>
public static class CoverageAggregator
{
    public static CoverageVerdict Evaluate(
        IEnumerable<CoverageLine> lines,
        IEnumerable<TestOutcome> tests,
        IReadOnlyList<string> assemblies,
        decimal threshold,
        int maxSkipped)
    {
        var wanted = new HashSet<string>(assemblies, StringComparer.Ordinal);
        var merged = new Dictionary<(string, string, int), bool>();
        foreach (var line in lines.Where(l => wanted.Contains(l.Assembly)))
        {
            var key = (line.Assembly, line.File, line.Number);
            merged[key] = (merged.TryGetValue(key, out var covered) && covered) || line.Hits > 0;
        }

        var results = assemblies
            .Select(assembly =>
            {
                var own = merged.Where(m => m.Key.Item1 == assembly).ToList();
                var covered = own.Count(m => m.Value);
                var total = own.Count;
                var meets = total > 0 && covered * 100m >= threshold * total;
                return new AssemblyCoverage(assembly, covered, total, meets);
            })
            .ToList();

        var all = tests.ToList();
        var skipped = all.Where(t => t.Kind == TestOutcomeKind.Skipped).Select(t => t.Name).Order(StringComparer.Ordinal).ToList();
        var counts = new TestCounts(all.Count(t => t.Kind == TestOutcomeKind.Passed), all.Count(t => t.Kind == TestOutcomeKind.Failed), skipped.Count, skipped);
        return new CoverageVerdict(threshold, maxSkipped, results, counts);
    }
}
