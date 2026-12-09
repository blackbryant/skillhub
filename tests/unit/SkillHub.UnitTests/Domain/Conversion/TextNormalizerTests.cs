using SkillHub.Domain.Conversion;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T004：research R7 文字正規化
public class TextNormalizerTests
{
    [Fact]
    public void Removes_leading_bom() => Assert.Equal("a\n", TextNormalizer.Normalize("\uFEFFa\n"));

    [Fact]
    public void Keeps_bom_that_is_not_at_the_start() => Assert.Equal("a\uFEFFb", TextNormalizer.Normalize("a\uFEFFb"));

    [Theory]
    [InlineData("a\r\nb\r\n", "a\nb\n")]
    [InlineData("a\rb\r", "a\nb\n")]
    [InlineData("a\r\r\nb", "a\n\nb")]
    [InlineData("\uFEFFa\r\nb", "a\nb")]
    public void Converts_line_endings_to_lf(string input, string expected) => Assert.Equal(expected, TextNormalizer.Normalize(input));

    [Fact]
    public void Leaves_other_characters_unchanged()
    {
        const string text = "行尾空白  \n\ttab\u2028分隔\u2029段落 \u00A0";

        Assert.Equal(text, TextNormalizer.Normalize(text));
    }

    [Fact]
    public void Empty_string_stays_empty() => Assert.Equal(string.Empty, TextNormalizer.Normalize(string.Empty));
}
