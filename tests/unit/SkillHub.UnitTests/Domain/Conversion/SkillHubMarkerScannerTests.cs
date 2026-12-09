using SkillHub.Domain;
using SkillHub.Domain.Conversion;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T024：research R3、contracts/output-formats.md §3b（SH-E213）
public class SkillHubMarkerScannerTests
{
    [Theory]
    [InlineData("<!-- skillhub:x -->")]
    [InlineData("<!-- /skillhub:x -->")]
    [InlineData("<!--skillhub:other-->")]
    [InlineData("<!--   /   SkillHub:y -->")]
    [InlineData("前文 <!-- SKILLHUB:z --> 後文")]
    public void Marker_like_text_in_body_is_reported(string line)
    {
        var issue = SkillHubMarkerScanner.Scan(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "# 指令\n" + line + "\n"));

        Assert.NotNull(issue);
        Assert.Equal(ErrorCodes.ConversionMarkerConflict, issue.Code);
        Assert.Equal(ErrorCodes.BodyField, issue.Field);
        Assert.Equal(9, issue.Line);
    }

    [Theory]
    [InlineData("<!-- skill hub -->")]
    [InlineData("skillhub: 不在註解內")]
    [InlineData("<!-- 說明 --> skillhub:x")]
    [InlineData("<! -- skillhub:x -->")]
    public void Other_text_is_not_reported(string line) =>
        Assert.Null(SkillHubMarkerScanner.Scan(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "# 指令\n" + line + "\n")));

    [Fact]
    public void Description_and_all_body_lines_are_listed()
    {
        var frontmatter = ConversionDocs.Frontmatter.Replace("description: 提交 PR 前執行檢查", "description: \"含 <!-- skillhub:x --> 標記\"");
        var body = "# 指令\n<!-- /SkillHub:y -->\n一般\n<!--skillhub:z-->\n";

        var issue = SkillHubMarkerScanner.Scan(ConversionDocs.Snapshot(frontmatter, body));

        Assert.NotNull(issue);
        Assert.Equal("description", issue.Field);
        Assert.Equal(4, issue.Line);
        Assert.Contains("第 4、9、11 行", issue.Message);
    }
}
