using System.Text.RegularExpressions;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Architecture;

// 002 T050：轉換不執行腳本、不連網、不寫系統暫存（FR-011）；Domain 轉換不碰檔案 API
public class ConversionArchitectureTests
{
    private static IEnumerable<string> Sources(params string[] relative) =>
        relative.SelectMany(r =>
        {
            var path = RepoPaths.Combine(r.Split('/'));
            return File.Exists(path) ? [path] : Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories);
        });

    private static readonly string[] AllConversion =
    [
        "src/SkillHub.Domain/Conversion",
        "src/SkillHub.Application/Conversion",
        "src/SkillHub.Infrastructure/Conversion",
        "src/SkillHub.Cli/ConvertWriters.cs",
    ];

    [Fact]
    public void Conversion_sources_exist() => Assert.True(Sources(AllConversion).Count() >= 10);

    [Theory]
    [InlineData(@"\bHttpClient\b")]
    [InlineData(@"\bProcess\b")]
    [InlineData(@"\bProcessStartInfo\b")]
    [InlineData(@"\bGetTempPath\b")]
    [InlineData(@"\bGetTempFileName\b")]
    [InlineData(@"\bWebRequest\b")]
    [InlineData(@"\bSocket\b")]
    public void Conversion_never_runs_processes_uses_network_or_system_temp(string pattern)
    {
        foreach (var file in Sources(AllConversion))
        {
            Assert.DoesNotMatch(new Regex(pattern), File.ReadAllText(file));
        }
    }

    [Theory]
    [InlineData(@"\bFile\.")]
    [InlineData(@"\bDirectory\.")]
    [InlineData(@"\bFileStream\b")]
    [InlineData(@"\bFileInfo\b")]
    [InlineData(@"\bDirectoryInfo\b")]
    [InlineData(@"\bStreamReader\b")]
    [InlineData(@"\bStreamWriter\b")]
    [InlineData(@"using System\.IO")]
    public void Domain_conversion_does_not_use_file_apis(string pattern)
    {
        foreach (var file in Sources("src/SkillHub.Domain/Conversion"))
        {
            Assert.DoesNotMatch(new Regex(pattern), File.ReadAllText(file));
        }
    }

    [Fact]
    public void Application_conversion_reaches_files_only_through_ports()
    {
        foreach (var file in Sources("src/SkillHub.Application/Conversion"))
        {
            Assert.DoesNotMatch(new Regex(@"\b(File|Directory)\.|\bFileStream\b"), File.ReadAllText(file));
        }
    }
}
