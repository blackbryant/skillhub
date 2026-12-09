using SkillHub.Application.Registry.Coverage;
using SkillHub.Registry.Cli.Output;

namespace SkillHub.UnitTests.Application.Registry;

// T056：data-model §3
public class CoverageAggregatorTests
{
    private static IEnumerable<CoverageLine> Lines(string assembly, int covered, int uncovered, string file = "a.cs") =>
        Enumerable.Range(1, covered).Select(n => new CoverageLine(assembly, file, n, 1))
            .Concat(Enumerable.Range(covered + 1, uncovered).Select(n => new CoverageLine(assembly, file, n, 0)));

    private static CoverageVerdict Evaluate(IEnumerable<CoverageLine> lines, IEnumerable<TestOutcome>? tests = null, params string[] assemblies) =>
        CoverageAggregator.Evaluate(lines, tests ?? [], assemblies.Length == 0 ? ["D"] : assemblies, 80m, 0);

    [Fact]
    public void Same_line_covered_in_any_report_counts_as_covered()
    {
        var reportA = new[] { new CoverageLine("D", "a.cs", 1, 0), new CoverageLine("D", "a.cs", 2, 1) };
        var reportB = new[] { new CoverageLine("D", "a.cs", 1, 1), new CoverageLine("D", "a.cs", 2, 0) };
        var result = Assert.Single(Evaluate(reportA.Concat(reportB)).Assemblies);
        Assert.Equal((2, 2), (result.CoveredLines, result.TotalLines));
    }

    [Fact]
    public void Only_requested_assemblies_are_counted_each_separately()
    {
        var verdict = Evaluate(Lines("D", 9, 1).Concat(Lines("A", 1, 1)).Concat(Lines("Web", 0, 100)), null, "D", "A");
        Assert.Equal(["D", "A"], verdict.Assemblies.Select(a => a.Assembly));
        Assert.True(verdict.Assemblies[0].MeetsThreshold);
        Assert.False(verdict.Assemblies[1].MeetsThreshold);
        Assert.False(verdict.Passed);
    }

    [Fact]
    public void Exactly_80_percent_passes_and_79_99_fails()
    {
        Assert.True(Evaluate(Lines("D", 80, 20)).Passed);
        var below = Evaluate(Lines("D", 7999, 2001));
        Assert.False(below.Passed);
        Assert.Equal("79.99%", CoverageWriter.Percent(below.Assemblies[0].Percent));
    }

    [Fact]
    public void Assembly_without_data_fails()
    {
        var result = Assert.Single(Evaluate([]).Assemblies);
        Assert.Equal(0, result.TotalLines);
        Assert.False(result.MeetsThreshold);
    }

    [Fact]
    public void One_skipped_test_over_limit_zero_fails_and_is_named()
    {
        var verdict = Evaluate(Lines("D", 10, 0), [new TestOutcome("T.Ok", TestOutcomeKind.Passed), new TestOutcome("T.Symlink", TestOutcomeKind.Skipped)]);
        Assert.False(verdict.SkippedWithinLimit);
        Assert.False(verdict.Passed);
        Assert.Equal(["T.Symlink"], verdict.Tests.SkippedTests);
        Assert.Contains("  T.Symlink", CoverageWriter.Text(verdict));
    }

    [Fact]
    public void Text_output_matches_contract_shape()
    {
        var text = CoverageWriter.Text(CoverageAggregator.Evaluate(Lines("SkillHub.Domain", 914, 86), [new TestOutcome("x", TestOutcomeKind.Passed)], ["SkillHub.Domain"], 80m, 0));
        Assert.Contains("SkillHub.Domain  行覆蓋率 91.4%（914/1000 行，門檻 80%）  通過", text);
        Assert.Contains("測試：通過 1、失敗 0、略過 0（上限 0）  通過", text);
    }
}
