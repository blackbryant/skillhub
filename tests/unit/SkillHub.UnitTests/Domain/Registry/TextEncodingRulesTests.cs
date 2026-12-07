using System.Text;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T021：FR-008、research R10
public class TextEncodingRulesTests
{
    [Fact]
    public void Utf8_without_bom_is_text() => Assert.Equal("Remove-Item x", TextEncodingRules.TryDecode(Encoding.UTF8.GetBytes("Remove-Item x")));

    [Fact]
    public void Utf8_bom_is_allowed_and_stripped() =>
        Assert.Equal("中文", TextEncodingRules.TryDecode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("中文")]));

    [Fact]
    public void Zero_byte_file_is_valid_empty_text() => Assert.Equal("", TextEncodingRules.TryDecode([]));

    [Fact]
    public void Null_byte_is_binary() => Assert.Null(TextEncodingRules.TryDecode([0x41, 0x00, 0x42]));

    [Fact]
    public void Utf16_le_with_bom_is_rejected() =>
        Assert.Null(TextEncodingRules.TryDecode(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("ab")).ToArray()));

    [Fact]
    public void Utf16_be_with_bom_is_rejected() =>
        Assert.Null(TextEncodingRules.TryDecode(Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes("ab")).ToArray()));

    [Fact]
    public void Utf16_without_bom_is_rejected_because_of_null_bytes() => Assert.Null(TextEncodingRules.TryDecode(Encoding.Unicode.GetBytes("ab")));

    [Theory]
    [InlineData(new byte[] { 0xC3, 0x28 })]
    [InlineData(new byte[] { 0xFF })]
    [InlineData(new byte[] { 0xE4, 0xB8 })]
    public void Invalid_utf8_sequences_are_rejected(byte[] content) => Assert.False(TextEncodingRules.IsUtf8Text(content));

    [Fact]
    public void Split_lines_removes_trailing_cr_only()
    {
        var lines = TextEncodingRules.SplitLines("a\r\n b \r\nc");
        Assert.Equal(["a", " b ", "c"], lines);
    }
}
