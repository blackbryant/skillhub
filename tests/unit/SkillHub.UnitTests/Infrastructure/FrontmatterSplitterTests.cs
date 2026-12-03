using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.Infrastructure;

// T005：research R3
public class FrontmatterSplitterTests
{
    [Fact]
    public void Splits_frontmatter_and_body_with_line_numbers()
    {
        var text = "---\nname: a\nversion: 1.0.0\n---\n# Body\ntext\n";

        var result = FrontmatterSplitter.Split(text);

        Assert.True(result.IsValid);
        Assert.Equal(1, result.StartLine);
        Assert.Equal(4, result.EndLine);
        Assert.Equal("name: a\nversion: 1.0.0", result.Yaml);
        Assert.Equal(5, result.BodyStartLine);
        Assert.Equal("# Body\ntext\n", result.Body);
    }

    [Fact]
    public void Crlf_and_lf_give_same_line_numbers()
    {
        var lf = FrontmatterSplitter.Split("---\nname: a\n---\nbody\n");
        var crlf = FrontmatterSplitter.Split("---\r\nname: a\r\n---\r\nbody\r\n");

        Assert.Equal(lf.EndLine, crlf.EndLine);
        Assert.Equal(lf.BodyStartLine, crlf.BodyStartLine);
        Assert.Equal(lf.Yaml, crlf.Yaml);
        Assert.Equal("body\n", crlf.Body);
    }

    [Fact]
    public void Delimiter_with_trailing_whitespace_is_accepted()
    {
        var result = FrontmatterSplitter.Split("--- \nname: a\n---\t\nbody");

        Assert.True(result.IsValid);
        Assert.Equal(3, result.EndLine);
        Assert.Equal(4, result.BodyStartLine);
    }

    [Fact]
    public void Empty_frontmatter_is_split()
    {
        var result = FrontmatterSplitter.Split("---\n---\nbody");

        Assert.True(result.IsValid);
        Assert.Equal("", result.Yaml);
        Assert.Equal(2, result.EndLine);
    }
}
