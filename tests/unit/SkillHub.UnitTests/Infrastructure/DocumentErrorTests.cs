using SkillHub.Domain;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.Infrastructure;

// T033：SH-E103／E104／E105 與 R15 前處理（含 QA analyze F2、F3）
public class DocumentErrorTests
{
    private static SkillHub.Application.Ports.DocumentReadResult Read(string text) => FileSkillDocumentReader.FromText(text);

    [Theory]
    [InlineData("name: a\n---\nbody")]
    [InlineData("# 標題\n---\nname: a\n---\nbody")]
    [InlineData("---\nname: a\nbody without closing")]
    public void Missing_or_unclosed_frontmatter_reports_E103_on_line_1(string text)
    {
        var result = Read(text);

        Assert.Null(result.Document);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(ErrorCodes.FrontmatterMissing, issue.Code);
        Assert.Equal("（檔案）", issue.Field);
        Assert.Equal(1, issue.Line);
    }

    [Fact]
    public void Yaml_syntax_error_reports_E104_at_first_unreadable_line()
    {
        var result = Read("---\nname: a\nversion: x: y\n---\nbody");

        Assert.Null(result.Document);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(ErrorCodes.FrontmatterSyntax, issue.Code);
        Assert.Equal("（描述資訊）", issue.Field);
        Assert.Equal(3, issue.Line);
    }

    [Fact]
    public void Duplicate_key_reports_E104_on_second_key()
    {
        var result = Read("---\nname: a\nname: b\n---\nbody");

        var issue = Assert.Single(result.Issues);
        Assert.Equal(ErrorCodes.FrontmatterSyntax, issue.Code);
        Assert.Equal(3, issue.Line);
    }

    [Fact]
    public void Non_mapping_root_reports_E104()
    {
        var issue = Assert.Single(Read("---\n- a\n- b\n---\nbody").Issues);

        Assert.Equal(ErrorCodes.FrontmatterSyntax, issue.Code);
        Assert.Equal(2, issue.Line);
    }

    [Fact]
    public void Yaml_error_with_blank_body_also_reports_E105()
    {
        var result = Read("---\nname: a\nversion: x: y\n---\n   \n");

        Assert.Equal(new[] { ErrorCodes.FrontmatterSyntax, ErrorCodes.BodyEmpty }, result.Issues.Select(i => i.Code));
        var body = result.Issues[1];
        Assert.Equal("（指令內容）", body.Field);
        Assert.Equal(5, body.Line);
    }

    [Fact]
    public void Valid_yaml_with_blank_body_still_returns_document()
    {
        var result = Read("---\nname: a\n---\n");

        Assert.NotNull(result.Document);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Unquoted_owner_at_sign_is_read_as_string_without_shifting_lines()
    {
        var result = Read("---\nname: a\nowner: @alice\nversion: 1.0.0\n---\nbody");

        var root = result.Document!.Root;
        var owner = root.Entries.Single(e => e.Key == "owner").Value;
        Assert.Equal("@alice", owner.Scalar);
        Assert.Equal(3, owner.Line);
        Assert.Equal(4, root.Entries.Single(e => e.Key == "version").Value.Line);
    }

    [Theory]
    [InlineData("owner: @org/team  # 主要團隊", "@org/team")]
    [InlineData("owner: @org/team   ", "@org/team")]
    [InlineData("owner: @org/team#x", "@org/team#x")]
    [InlineData("owner: @it's/x", "@it's/x")]
    public void Owner_auto_quote_strips_comments_and_trailing_whitespace(string line, string expected)
    {
        var result = Read($"---\n{line}\n---\nbody");

        Assert.Empty(result.Issues);
        Assert.Equal(expected, result.Document!.Root.Entries.Single().Value.Scalar);
    }

    [Fact]
    public void Indented_at_sign_is_not_rewritten()
    {
        var result = Read("---\nmeta:\n  owner: @x\n---\nbody");

        Assert.Equal(ErrorCodes.FrontmatterSyntax, Assert.Single(result.Issues).Code);
    }
}
