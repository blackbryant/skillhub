using System.Text.Json;
using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T040：convert 沿用 001 驗證與資料夾掃描，結果與 validate 完全相同（FR-001、FR-009）
public sealed class ConvertParityTests : IDisposable
{
    private readonly string _output = Path.Combine(Path.GetTempPath(), "skillhub-parity-" + Guid.NewGuid().ToString("N"));

    public static TheoryData<string> InvalidFixtures()
    {
        var data = new TheoryData<string>();
        foreach (var dir in Directory.EnumerateDirectories(CliRunner.Fixture("invalid")).Order(StringComparer.Ordinal))
        {
            data.Add("Fixtures/invalid/" + Path.GetFileName(dir));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidFixtures))]
    public void Convert_reports_the_same_001_errors_as_validate(string fixture)
    {
        var validate = CliRunner.Run("validate", fixture, "--ci");
        var convert = ConvertRunner.Run(fixture, _output, "--ci");

        Assert.Equal(20, convert.ExitCode);
        var expected = Issues(validate.Stdout, "errors");
        Assert.NotEmpty(expected);
        Assert.Equal(expected, Issues(convert.Stdout, "errors"));
        Assert.Equal(Issues(validate.Stdout, "warnings"), Issues(convert.Stdout, "warnings"));
    }

    [Theory]
    [InlineData("Fixtures")]
    [InlineData("Fixtures/convert")]
    [InlineData("examples")]
    public void Folder_scan_finds_the_same_skills_as_validate(string folder)
    {
        var validate = CliRunner.Run("validate", folder, "--ci");
        var convert = ConvertRunner.Run(folder, _output, "--ci", "--target", "codex");

        Assert.Equal(Paths(validate.Stdout), Paths(convert.Stdout));
    }

    public void Dispose()
    {
        if (Directory.Exists(_output))
        {
            Directory.Delete(_output, recursive: true);
        }
    }

    private static List<string> Paths(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("path").GetString()!).ToList();
    }

    private static List<string> Issues(string json, string kind)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("results").EnumerateArray()
            .SelectMany(r => r.GetProperty(kind).EnumerateArray())
            .Select(i => $"{i.GetProperty("code").GetString()}|{i.GetProperty("field").GetString()}|{i.GetProperty("line").GetInt32()}|{i.GetProperty("message").GetString()}")
            .ToList();
    }
}
