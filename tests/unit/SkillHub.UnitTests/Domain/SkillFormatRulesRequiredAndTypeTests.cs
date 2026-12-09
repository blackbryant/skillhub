using SkillHub.Domain;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// T029：SH-E110 必填、SH-E120 型別（含 QA analyze F4 巢狀元素）
public class SkillFormatRulesRequiredAndTypeTests
{
    [Theory]
    [InlineData("name")]
    [InlineData("version")]
    [InlineData("description")]
    [InlineData("owner")]
    [InlineData("targets")]
    public void Missing_required_field_reports_E110_at_frontmatter_start(string key)
    {
        var yaml = string.Join("", TestDocs.ValidFrontmatter.Split('\n')
            .Where(l => l.Length > 0 && !l.StartsWith(key + ":", StringComparison.Ordinal))
            .Select(l => l + "\n"));

        var result = TestDocs.Validate(yaml);

        Assert.False(result.Passed);
        var issue = TestDocs.Single(result, ErrorCodes.RequiredMissing);
        Assert.Equal(key, issue.Field);
        Assert.Equal(1, issue.Line);
        Assert.Contains(key, issue.Message);
    }

    [Theory]
    [InlineData("owner:")]
    [InlineData("owner: ~")]
    [InlineData("owner: null")]
    public void Null_required_value_reports_E110(string line)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("owner: \"@example-org/dev-team-a\"", line));

        var issue = TestDocs.Single(result, ErrorCodes.RequiredMissing);
        Assert.Equal("owner", issue.Field);
        Assert.Contains("負責人", issue.Message);
    }

    [Fact]
    public void Missing_owner_message_names_field_in_chinese()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("owner: \"@example-org/dev-team-a\"\n", ""));

        Assert.Equal("缺少必填欄位「負責人」（owner）", TestDocs.Single(result, ErrorCodes.RequiredMissing).Message);
    }

    [Theory]
    [InlineData("targets: [claude, codex, antigravity]", "targets: claude", "targets", 6)]
    [InlineData("name: pr-check", "name: [a]", "name", 2)]
    [InlineData("description: 提交 PR 前執行檢查", "description: { a: b }", "description", 4)]
    public void Wrong_top_level_type_reports_E120(string original, string replacement, string field, int line)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace(original, replacement));

        var issue = TestDocs.Single(result, ErrorCodes.InvalidType);
        Assert.Equal(field, issue.Field);
        Assert.Equal(line, issue.Line);
        Assert.DoesNotContain(result.Errors, e => e.Code == ErrorCodes.RequiredMissing);
    }

    [Theory]
    [InlineData("scripts: x", "scripts")]
    [InlineData("min_cli: [a]", "min_cli")]
    public void Wrong_optional_type_reports_E120(string line, string field)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + line + "\n");

        var issue = TestDocs.Single(result, ErrorCodes.InvalidType);
        Assert.Equal(field, issue.Field);
        Assert.Equal(7, issue.Line);
    }

    [Fact]
    public void Non_scalar_target_element_reports_E120_with_element_path()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[{claude: true}]"));

        Assert.Equal("targets[0]", TestDocs.Single(result, ErrorCodes.InvalidType).Field);
    }

    [Fact]
    public void Non_scalar_script_element_reports_E120_with_element_path()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + "scripts: [[a]]\n");

        Assert.Equal("scripts[0]", TestDocs.Single(result, ErrorCodes.InvalidType).Field);
    }

    [Fact]
    public void Non_scalar_min_cli_value_reports_E120_with_key_path()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + "min_cli: { claude: [\"2.0\"] }\n");

        Assert.Equal("min_cli.claude", TestDocs.Single(result, ErrorCodes.InvalidType).Field);
    }
}
