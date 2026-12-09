using SkillHub.Domain;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// T030：spec Edge Cases 欄位邊界
public class SkillFormatRulesFieldTests
{
    private static string WithName(string name) => TestDocs.ValidFrontmatter.Replace("name: pr-check", $"name: \"{name}\"");

    [Theory]
    [InlineData("Foo")]
    [InlineData("foo bar")]
    [InlineData("foo_bar")]
    [InlineData("-foo")]
    [InlineData("foo-")]
    [InlineData("foo--bar")]
    [InlineData("")]
    public void Invalid_names_report_E111(string name)
    {
        var issue = TestDocs.Single(TestDocs.Validate(WithName(name)), ErrorCodes.InvalidName);

        Assert.Equal("name", issue.Field);
        Assert.Equal(2, issue.Line);
    }

    [Fact]
    public void Name_longer_than_64_reports_E111_and_64_passes()
    {
        Assert.True(TestDocs.Validate(WithName(new string('a', 64))).Passed);
        TestDocs.Single(TestDocs.Validate(WithName(new string('a', 65))), ErrorCodes.InvalidName);
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("v1.2.0")]
    [InlineData("01.2.0")]
    [InlineData("1.02.0")]
    [InlineData("1.2.0-")]
    [InlineData("１.2.0")]
    public void Invalid_versions_report_E112(string version)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("version: 1.2.0", $"version: \"{version}\""));

        var issue = TestDocs.Single(result, ErrorCodes.InvalidVersion);
        Assert.Equal("version", issue.Field);
        Assert.Equal(3, issue.Line);
        Assert.Contains("主版號.次版號.修訂號", issue.Message);
    }

    [Fact]
    public void Unquoted_numeric_looking_version_is_still_checked_as_text()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("version: 1.2.0", "version: 1.2"));

        Assert.Contains("「1.2」", TestDocs.Single(result, ErrorCodes.InvalidVersion).Message);
    }

    [Theory]
    [InlineData("\"   \"")]
    [InlineData("\"第一行\\n第二行\"")]
    [InlineData("\"含\\r歸位\"")]
    public void Blank_or_multiline_description_reports_E113(string yamlValue)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("description: 提交 PR 前執行檢查", $"description: {yamlValue}"));

        var issue = TestDocs.Single(result, ErrorCodes.InvalidDescription);
        Assert.Equal("description", issue.Field);
        Assert.Equal(4, issue.Line);
    }

    [Fact]
    public void Description_length_counts_code_points()
    {
        string With(string d) => TestDocs.ValidFrontmatter.Replace("description: 提交 PR 前執行檢查", $"description: {d}");

        // 單一 code point 的 emoji（U+1F600，UTF-16 中是 surrogate pair），不用 ZWJ 組合 emoji
        Assert.True(TestDocs.Validate(With(string.Concat(Enumerable.Repeat("😀", 200)))).Passed);
        TestDocs.Single(TestDocs.Validate(With(string.Concat(Enumerable.Repeat("😀", 201)))), ErrorCodes.InvalidDescription);
        Assert.True(TestDocs.Validate(With(new string('說', 200))).Passed);
        TestDocs.Single(TestDocs.Validate(With(new string('說', 201))), ErrorCodes.InvalidDescription);
    }

    [Fact]
    public void Personal_owner_reports_E114_with_team_guidance()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("\"@example-org/dev-team-a\"", "\"@alice\""));

        var issue = TestDocs.Single(result, ErrorCodes.InvalidOwner);
        Assert.Equal("owner", issue.Field);
        Assert.Equal(5, issue.Line);
        Assert.Contains("不接受個人帳號", issue.Message);
        Assert.Contains("@<組織>/<團隊>", issue.Suggestion);
    }

    [Theory]
    [InlineData("example-org/team")]
    [InlineData("@/team")]
    [InlineData("@org/")]
    [InlineData("@-org/team")]
    [InlineData("@org/team/extra")]
    public void Malformed_owner_reports_E114(string owner)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("\"@example-org/dev-team-a\"", $"\"{owner}\""));

        Assert.Contains("@<組織>/<團隊>", TestDocs.Single(result, ErrorCodes.InvalidOwner).Suggestion);
    }

    [Fact]
    public void Unknown_target_reports_E115_listing_allowed_values()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[claude, copilot]"));

        var issue = TestDocs.Single(result, ErrorCodes.InvalidTargets);
        Assert.Equal("targets[1]", issue.Field);
        Assert.Equal(6, issue.Line);
        Assert.Contains("copilot", issue.Message);
        Assert.Contains("claude、codex、antigravity", issue.Suggestion);
    }

    [Fact]
    public void Removed_cli_name_in_targets_reports_E115_listing_antigravity()
    {
        // 002 research R13：舊的 CLI 名稱不保留，改為 antigravity
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[gemini]")); // skillhub-allow-gemini: 測試拒絕舊名

        var issue = TestDocs.Single(result, ErrorCodes.InvalidTargets);
        Assert.Equal("targets[0]", issue.Field);
        Assert.Contains("claude、codex、antigravity", issue.Suggestion);
    }

    [Fact]
    public void Removed_cli_name_in_min_cli_reports_E116()
    {
        var yaml = TestDocs.ValidFrontmatter + "min_cli: { gemini: \"0.10\" }\n"; // skillhub-allow-gemini: 測試拒絕舊名

        var issue = TestDocs.Single(TestDocs.Validate(yaml), ErrorCodes.MinCliUndeclared);
        Assert.Contains("claude、codex、antigravity", issue.Suggestion);
    }

    [Fact]
    public void Target_values_are_case_sensitive()
    {
        TestDocs.Single(TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[Claude]")), ErrorCodes.InvalidTargets);
    }

    [Fact]
    public void Empty_targets_reports_E115_on_targets()
    {
        var issue = TestDocs.Single(TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[]")), ErrorCodes.InvalidTargets);

        Assert.Equal("targets", issue.Field);
        Assert.Equal(6, issue.Line);
    }

    [Fact]
    public void Duplicate_target_is_warning_W102_and_deduplicated()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[claude, claude, antigravity]"));

        Assert.True(result.Passed);
        var warning = TestDocs.Single(result, ErrorCodes.DuplicateTarget);
        Assert.Equal("targets[1]", warning.Field);
        Assert.Equal(new[] { "Claude", "Antigravity" }, result.Skill!.Targets.Select(t => t.ToString()));
    }

    [Theory]
    [InlineData("min_cli: { codex: \"1.0\" }", "min_cli.codex")]
    [InlineData("min_cli: { copilot: \"1.0\" }", "min_cli.copilot")]
    public void Min_cli_key_not_in_targets_reports_E116(string line, string field)
    {
        var yaml = TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[claude]") + line + "\n";

        var issue = TestDocs.Single(TestDocs.Validate(yaml), ErrorCodes.MinCliUndeclared);
        Assert.Equal(field, issue.Field);
        Assert.Equal(7, issue.Line);
    }

    [Theory]
    [InlineData("\"2\"")]
    [InlineData("\"\"")]
    [InlineData("\"v2.0\"")]
    [InlineData("\"2.0.0.1\"")]
    [InlineData("\"02.0\"")]
    [InlineData("")]
    public void Invalid_min_cli_version_reports_E117(string value)
    {
        var yaml = TestDocs.ValidFrontmatter + $"min_cli:\n  claude: {value}\n";

        var issue = TestDocs.Single(TestDocs.Validate(yaml), ErrorCodes.InvalidMinCliVersion);
        Assert.Equal("min_cli.claude", issue.Field);
        Assert.Equal(8, issue.Line);
    }

    [Theory]
    [InlineData("2.0")]
    [InlineData("0.40.1")]
    public void Valid_min_cli_versions_pass(string value)
    {
        Assert.True(TestDocs.Validate(TestDocs.ValidFrontmatter + $"min_cli: {{ claude: \"{value}\" }}\n").Passed);
    }

    [Fact]
    public void Unknown_field_is_warning_W101_and_result_still_passes()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + "tags: [a]\n");

        Assert.True(result.Passed);
        var warning = TestDocs.Single(result, ErrorCodes.UnknownField);
        Assert.Equal("tags", warning.Field);
        Assert.Equal(7, warning.Line);
        Assert.Contains("min_cli", warning.Suggestion);
    }
}
