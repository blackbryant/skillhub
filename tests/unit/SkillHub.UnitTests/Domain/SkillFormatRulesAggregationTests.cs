using SkillHub.Domain;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// T032：一次列出全部錯誤、排序、四項資訊齊全（含 QA analyze F2）
public class SkillFormatRulesAggregationTests
{
    [Fact]
    public void Three_errors_are_reported_together()
    {
        var yaml = TestDocs.ValidFrontmatter
            .Replace("name: pr-check", "name: Bad_Name")
            .Replace("version: 1.2.0", "version: 1.2")
            .Replace("\"@example-org/dev-team-a\"", "\"@alice\"");

        var result = TestDocs.Validate(yaml);

        Assert.Equal(
            new[] { ErrorCodes.InvalidName, ErrorCodes.InvalidVersion, ErrorCodes.InvalidOwner },
            result.Errors.Select(e => e.Code));
        Assert.Null(result.Skill);
    }

    [Fact]
    public void Missing_owner_and_empty_body_are_both_reported()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("owner: \"@example-org/dev-team-a\"\n", ""), body: "  \n\n");

        Assert.Equal(new[] { ErrorCodes.RequiredMissing, ErrorCodes.BodyEmpty }, result.Errors.Select(e => e.Code));
        var body = result.Errors[1];
        Assert.Equal(ErrorCodes.BodyField, body.Field);
        Assert.Equal(7, body.Line);
    }

    [Fact]
    public void Empty_body_alone_fails_with_E105_after_closing_delimiter()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter, body: "");

        var issue = TestDocs.Single(result, ErrorCodes.BodyEmpty);
        Assert.Equal("（指令內容）", issue.Field);
        Assert.Equal(8, issue.Line);
    }

    [Fact]
    public void Issues_are_sorted_by_line_then_field_then_code()
    {
        // 第 2 行 targets、第 3 行 name、第 4 行 tags、第 5 行 alpha；缺少的必填欄位指向第 1 行
        var yaml = "targets: [copilot, x]\nname: BAD\ntags: 1\nalpha: 2\n";

        var result = TestDocs.Validate(yaml);

        Assert.Equal(
            new[] { ("description", 1), ("owner", 1), ("version", 1), ("targets[0]", 2), ("targets[1]", 2), ("name", 3) },
            result.Errors.Select(e => (e.Field, e.Line)));
        Assert.Equal(new[] { ("tags", 4), ("alpha", 5) }, result.Warnings.Select(w => (w.Field, w.Line)));
    }

    [Fact]
    public void Every_issue_has_message_and_suggestion()
    {
        var yaml = "name: _\nversion: v1\ndescription: \"\"\nowner: x\ntargets: []\nmin_cli: { antigravity: \"x\" }\nscripts: [../a, /b, c]\nextra: 1\n";

        var result = TestDocs.Validate(yaml, body: "");

        Assert.NotEmpty(result.Errors);
        Assert.All(result.Errors.Concat(result.Warnings), i =>
        {
            Assert.False(string.IsNullOrWhiteSpace(i.Message));
            Assert.False(string.IsNullOrWhiteSpace(i.Suggestion));
            Assert.False(string.IsNullOrWhiteSpace(i.Field));
        });
    }
}
