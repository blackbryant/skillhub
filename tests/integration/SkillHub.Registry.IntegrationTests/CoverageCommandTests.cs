using System.Text.Json;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T057：子程序執行 coverage；達標 0、未達或有略過 33，輸出格式符合 contracts/registry-cli.md
public sealed class CoverageCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "skillhub-coverage-it-" + Guid.NewGuid().ToString("N"));

    public CoverageCommandTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Cobertura(string name, string assembly, int covered, int total)
    {
        var lines = string.Concat(Enumerable.Range(1, total).Select(n => $"<line number=\"{n}\" hits=\"{(n <= covered ? 1 : 0)}\" />"));
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, $"<?xml version=\"1.0\"?><coverage><sources><source>/src/</source></sources><packages><package name=\"{assembly}\"><classes><class filename=\"{assembly}/a.cs\"><lines>{lines}</lines></class></classes></package></packages></coverage>");
        return path;
    }

    private string Trx(string name, params (string Test, string Outcome)[] results)
    {
        var path = Path.Combine(_dir, name);
        var body = string.Concat(results.Select(r => $"<UnitTestResult testName=\"{r.Test}\" outcome=\"{r.Outcome}\" />"));
        File.WriteAllText(path, $"<?xml version=\"1.0\"?><TestRun xmlns=\"http://microsoft.com/schemas/VisualStudio/TeamTest/2010\"><Results>{body}</Results></TestRun>");
        return path;
    }

    private static Task<CliResult> Coverage(params string[] files) =>
        RegistryCliRunner.RunProcessAsync(["coverage", "--threshold", "80", "--assemblies", "SkillHub.Domain,SkillHub.Application", "--max-skipped", "0", .. files]);

    [Fact]
    public async Task Meets_threshold_with_no_skips_exits_0()
    {
        var result = await Coverage(
            Cobertura("d.xml", "SkillHub.Domain", 9, 10), Cobertura("a.xml", "SkillHub.Application", 8, 10),
            Trx("t.trx", ("A.Ok", "Passed")));
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("SkillHub.Domain       行覆蓋率 90%（9/10 行，門檻 80%）  通過", result.Stdout);
        Assert.Contains("SkillHub.Application  行覆蓋率 80%（8/10 行，門檻 80%）  通過", result.Stdout);
        Assert.Contains("測試：通過 1、失敗 0、略過 0（上限 0）  通過", result.Stdout);
    }

    [Fact]
    public async Task Coverage_merged_across_reports()
    {
        var result = await Coverage(
            Cobertura("d1.xml", "SkillHub.Domain", 5, 10), Cobertura("d2.xml", "SkillHub.Domain", 9, 10),
            Cobertura("a.xml", "SkillHub.Application", 10, 10), Trx("t.trx"));
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task Below_threshold_exits_33()
    {
        var result = await Coverage(Cobertura("d.xml", "SkillHub.Domain", 7, 10), Cobertura("a.xml", "SkillHub.Application", 10, 10), Trx("t.trx"));
        Assert.Equal(33, result.ExitCode);
        Assert.Contains("SkillHub.Domain       行覆蓋率 70%", result.Stdout);
        Assert.Contains("未通過", result.Stdout);
    }

    [Fact]
    public async Task Skipped_test_exits_33_and_lists_names()
    {
        var result = await Coverage(
            Cobertura("d.xml", "SkillHub.Domain", 10, 10), Cobertura("a.xml", "SkillHub.Application", 10, 10),
            Trx("t1.trx", ("A.Ok", "Passed")), Trx("t2.trx", ("B.Symlink", "NotExecuted")));
        Assert.Equal(33, result.ExitCode);
        Assert.Contains("略過 1（上限 0）  未通過", result.Stdout);
        Assert.Contains("  B.Symlink", result.Stdout);
    }

    [Fact]
    public async Task Json_format_is_a_single_document()
    {
        var result = await RegistryCliRunner.RunProcessAsync(
            ["coverage", "--threshold", "80", "--assemblies", "SkillHub.Domain", "--max-skipped", "0", "--format", "json", Cobertura("d.xml", "SkillHub.Domain", 8, 10)]);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        Assert.True(json.RootElement.GetProperty("passed").GetBoolean());
        Assert.Equal(80m, json.RootElement.GetProperty("assemblies")[0].GetProperty("percent").GetDecimal());
    }

    [Fact]
    public async Task Missing_or_malformed_input_is_usage_error()
    {
        var bad = Path.Combine(_dir, "bad.xml");
        await File.WriteAllTextAsync(bad, "not xml");
        Assert.Equal(64, (await Coverage(bad)).ExitCode);
        var missing = await Coverage(Path.Combine(_dir, "missing.xml"));
        Assert.Equal(64, missing.ExitCode);
        Assert.Contains("SH-E390", missing.Stderr);
    }
}
