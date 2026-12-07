using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T010：001 的 ValidationIssue 原樣轉成 GateIssue；排序「檔案 → 行號 → 碼」
public class GateIssueTests
{
    [Fact]
    public void FromValidation_keeps_code_field_line_message_and_suggestion()
    {
        var source = new ValidationIssue(ErrorCodes.InvalidVersion, "version", 3, "版本格式錯誤", "改成 1.2.0");

        var issue = GateIssue.FromValidation(source, @"skills\team-a\pr-check\SKILL.md");

        Assert.Equal(ErrorCodes.InvalidVersion, issue.Code);
        Assert.Equal(Severity.Error, issue.Severity);
        Assert.Equal("version", issue.Field);
        Assert.Equal(3, issue.Line);
        Assert.Equal("版本格式錯誤", issue.Message);
        Assert.Equal("改成 1.2.0", issue.Suggestion);
        Assert.Equal("skills/team-a/pr-check/SKILL.md", issue.File);
    }

    [Fact]
    public void Warning_codes_have_warning_severity()
    {
        var issue = GateIssue.FromValidation(new ValidationIssue(ErrorCodes.UnknownField, "foo", 2, "m", "s"), "skills/a/SKILL.md");

        Assert.Equal(Severity.Warning, issue.Severity);
        Assert.Equal(Severity.Warning, new GateIssue(ErrorCodes.ExceptionUsed, "a", 1, "m", "s").Severity);
    }

    [Fact]
    public void Sort_orders_by_file_then_line_then_code()
    {
        GateIssue I(string file, int line, string code) => new(code, file, line, "m", "s");
        var issues = new[] { I("b.txt", 1, "SH-E302"), I("a.txt", 5, "SH-E302"), I("a.txt", 5, "SH-E301"), I("a.txt", 2, "SH-E310"), I("B.txt", 9, "SH-E301") };

        var sorted = GateIssue.Sort(issues).Select(i => $"{i.File}:{i.Line}:{i.Code}");

        Assert.Equal(["B.txt:9:SH-E301", "a.txt:2:SH-E310", "a.txt:5:SH-E301", "a.txt:5:SH-E302", "b.txt:1:SH-E302"], sorted);
    }

    [Fact]
    public void Rejects_missing_required_values()
    {
        Assert.ThrowsAny<ArgumentException>(() => new GateIssue("", "a", 0, "m", "s"));
        Assert.ThrowsAny<ArgumentException>(() => new GateIssue("SH-E301", "", 0, "m", "s"));
        Assert.ThrowsAny<ArgumentException>(() => new GateIssue("SH-E301", "a", -1, "m", "s"));
        Assert.ThrowsAny<ArgumentException>(() => new GateIssue("SH-E301", "a", 0, " ", "s"));
    }

    [Theory]
    [InlineData(GateCheck.Encoding, "encoding")]
    [InlineData(GateCheck.Format, "format")]
    [InlineData(GateCheck.OwnerTeam, "owner-team")]
    [InlineData(GateCheck.UniqueName, "unique-name")]
    [InlineData(GateCheck.DangerousCommands, "dangerous-commands")]
    [InlineData(GateCheck.Licenses, "licenses")]
    [InlineData(GateCheck.Secrets, "secrets")]
    [InlineData(GateCheck.SourceDeletion, "source-deletion")]
    [InlineData(GateCheck.ProtectedFiles, "protected-files")]
    [InlineData(GateCheck.Deprecations, "deprecations")]
    public void Check_names_match_schema(GateCheck check, string name) => Assert.Equal(name, check.ToSchemaName());
}
