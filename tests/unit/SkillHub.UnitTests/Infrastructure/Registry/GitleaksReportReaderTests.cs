using System.Text;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.UnitTests.Infrastructure.Registry;

// T033：只讀檔案、行號、規則；Match、Secret 不出現在任何結果
public class GitleaksReportReaderTests
{
    // 測試用假值，執行時才組出來，原始碼中沒有完整字串（避免 CI 的 gitleaks 掃描命中）
    private static readonly string FakeSecret = string.Concat("FAKE", "-", new string('x', 12));

    private static readonly string Report = $$"""
        [
          {
            "Description": "Generic API Key",
            "StartLine": 7,
            "EndLine": 7,
            "Match": "Password={{FakeSecret}}",
            "Secret": "{{FakeSecret}}",
            "File": "./skills/a/scripts/x.ps1",
            "RuleID": "generic-api-key",
            "Fingerprint": "abc:skills/a/scripts/x.ps1:generic-api-key:7"
          }
        ]
        """;

    private static string Temp(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), "gitleaks-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public async Task Reads_file_line_and_rule_only()
    {
        var path = Temp(Report);
        try
        {
            var input = await GitleaksReportReader.ReadAsync([path], CancellationToken.None);
            var finding = Assert.Single(input.Findings);
            Assert.Equal("skills/a/scripts/x.ps1", finding.File);
            Assert.Equal(7, finding.Line);
            Assert.Equal("generic-api-key", finding.RuleId);
            Assert.Empty(input.Errors);
            Assert.DoesNotContain(FakeSecret, finding.ToString());
            Assert.DoesNotContain(FakeSecret, input.ToString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Empty_array_means_no_findings() => Assert.Empty(GitleaksReportReader.Parse(Encoding.UTF8.GetBytes("[]"))!);

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""[{"File":"a"}]""")]
    [InlineData("""[{"File":"a","StartLine":"x","RuleID":"r"}]""")]
    public void Malformed_report_is_rejected(string content) => Assert.Null(GitleaksReportReader.Parse(Encoding.UTF8.GetBytes(content)));

    [Fact]
    public async Task Missing_or_malformed_report_is_an_error_without_content()
    {
        var bad = Temp("{ " + FakeSecret);
        try
        {
            var input = await GitleaksReportReader.ReadAsync([bad, Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N"))], CancellationToken.None);
            Assert.Equal(2, input.Errors.Count);
            Assert.Equal(2, input.ReportCount);
            Assert.All(input.Errors, e => Assert.DoesNotContain(FakeSecret, e));
        }
        finally
        {
            File.Delete(bad);
        }
    }
}
