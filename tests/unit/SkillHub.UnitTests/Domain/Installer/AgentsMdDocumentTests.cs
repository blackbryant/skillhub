using System.Text;
using SkillHub.Domain.Installer;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T015：research R11 — AGENTS.md 區塊合併
public class AgentsMdDocumentTests
{
    private const string Block = "<!-- skillhub:pr-check -->\n# pr-check\n內容\n<!-- /skillhub:pr-check -->\n";
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    private static AgentsMdDocument Doc(string? text, bool bom = false)
    {
        byte[]? bytes = text is null ? null : bom ? [.. Bom, .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text);
        var (doc, error) = AgentsMdDocument.Parse(bytes);
        Assert.Null(error);
        return doc!;
    }

    private static string Text(AgentsMdEdit edit) => Encoding.UTF8.GetString(edit.Content);

    [Fact]
    public void Add_to_missing_file()
    {
        var doc = Doc(null);
        var edit = doc.Add(Block);

        Assert.False(doc.Exists);
        Assert.Equal(Block, Text(edit));
        Assert.False(edit.SeparatorAdded);
    }

    [Fact]
    public void Add_to_empty_file() => Assert.Equal(Block, Text(Doc("").Add(Block)));

    [Fact]
    public void Add_to_file_without_trailing_newline_adds_newline_and_separator()
    {
        var edit = Doc("# 專案").Add(Block);

        Assert.Equal("# 專案\n\n" + Block, Text(edit));
        Assert.True(edit.SeparatorAdded);
    }

    [Fact]
    public void Add_after_non_blank_last_line_adds_separator()
    {
        var edit = Doc("# 專案\n").Add(Block);

        Assert.Equal("# 專案\n\n" + Block, Text(edit));
        Assert.True(edit.SeparatorAdded);
    }

    [Fact]
    public void Add_after_blank_last_line_adds_no_separator()
    {
        var edit = Doc("# 專案\n\n").Add(Block);

        Assert.Equal("# 專案\n\n" + Block, Text(edit));
        Assert.False(edit.SeparatorAdded);
    }

    [Fact]
    public void Crlf_file_stays_crlf_and_bom_is_kept()
    {
        var doc = Doc("# 專案\r\n", bom: true);
        var edit = doc.Add(Block);

        Assert.True(doc.HasBom);
        Assert.Equal("\r\n", doc.NewLine);
        Assert.True(edit.Content.AsSpan().StartsWith(Bom));
        Assert.Equal("# 專案\r\n\r\n" + Block.Replace("\n", "\r\n", StringComparison.Ordinal), Encoding.UTF8.GetString(edit.Content[3..]));
    }

    [Fact]
    public void Block_hash_is_the_same_for_lf_and_crlf()
    {
        var lf = Doc("x\n\n" + Block).Find("pr-check").Block!;
        var crlf = Doc(("x\n\n" + Block).Replace("\n", "\r\n", StringComparison.Ordinal)).Find("pr-check").Block!;

        Assert.Equal(lf.Sha256, crlf.Sha256);
        Assert.Equal(AgentsMdDocument.BlockHash(Block), lf.Sha256);
    }

    [Fact]
    public void Changes_outside_the_block_do_not_affect_the_hash()
    {
        var a = Doc("前言\n\n" + Block + "\n後記\n").Find("pr-check").Block!;
        var b = Doc("完全不同的前言\n\n\n" + Block + "其他\n").Find("pr-check").Block!;

        Assert.Equal(a.Sha256, b.Sha256);
    }

    [Fact]
    public void Changes_inside_the_block_change_the_hash() =>
        Assert.NotEqual(AgentsMdDocument.BlockHash(Block), Doc(Block.Replace("內容", "改過", StringComparison.Ordinal)).Find("pr-check").Block!.Sha256);

    [Fact]
    public void Find_reports_line_numbers_and_ignores_other_skills()
    {
        var doc = Doc("# x\n\n<!-- skillhub:other -->\nA\n<!-- /skillhub:other -->\n\n" + Block);
        var found = doc.Find("pr-check");

        Assert.Null(found.Error);
        Assert.Equal(7, found.Block!.StartLine);
        Assert.Equal(10, found.Block.EndLine);
        Assert.Null(doc.Find("missing").Block);
        Assert.Null(doc.Find("missing").Error);
    }

    [Fact]
    public void Replace_only_changes_the_block()
    {
        var doc = Doc("前\r\n\r\n" + Block.Replace("\n", "\r\n", StringComparison.Ordinal) + "後\r\n");
        var block = doc.Find("pr-check").Block!;

        var edit = doc.Replace(block, Block.Replace("內容", "新內容", StringComparison.Ordinal), separatorAdded: true);

        Assert.Equal("前\r\n\r\n" + Block.Replace("內容", "新內容", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal) + "後\r\n", Text(edit));
        Assert.True(edit.SeparatorAdded);
    }

    [Fact]
    public void Remove_with_separator_restores_the_original()
    {
        const string Original = "# 專案\n";
        var added = Doc(Original).Add(Block);
        var doc = AgentsMdDocument.Parse(added.Content).Document!;

        var removed = doc.Remove(doc.Find("pr-check").Block!, added.SeparatorAdded);

        Assert.Equal(Original, Text(removed));
        Assert.False(removed.IsBlank);
    }

    [Fact]
    public void Remove_without_separator_keeps_the_blank_line()
    {
        var doc = Doc("# 專案\n\n" + Block);

        Assert.Equal("# 專案\n\n", Text(doc.Remove(doc.Find("pr-check").Block!, separatorAdded: false)));
    }

    [Fact]
    public void Remove_the_only_block_leaves_a_blank_document()
    {
        var doc = Doc(Block);

        Assert.True(doc.Remove(doc.Find("pr-check").Block!, false).IsBlank);
    }

    [Theory]
    [InlineData("<!-- skillhub:pr-check -->\n內容\n", "第 1 行有開始標記")]
    [InlineData("x\n內容\n<!-- /skillhub:pr-check -->\n", "第 3 行有結束標記")]
    [InlineData("<!-- /skillhub:pr-check -->\n<!-- skillhub:pr-check -->\n", "順序相反")]
    [InlineData("<!-- skillhub:pr-check -->\n<!-- /skillhub:pr-check -->\n<!-- skillhub:pr-check -->\n<!-- /skillhub:pr-check -->\n", "出現多次")]
    public void Broken_markers_are_errors_with_line_numbers(string text, string expected)
    {
        var found = Doc(text).Find("pr-check");

        Assert.Null(found.Block);
        Assert.Contains(expected, found.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Non_utf8_is_an_error()
    {
        var (doc, error) = AgentsMdDocument.Parse([0x41, 0xFF, 0xFE]);

        Assert.Null(doc);
        Assert.Contains("UTF-8", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Markers_are_fixed()
    {
        Assert.Equal("<!-- skillhub:pr-check -->", AgentsMdDocument.StartMarker("pr-check"));
        Assert.Equal("<!-- /skillhub:pr-check -->", AgentsMdDocument.EndMarker("pr-check"));
    }
}
