using SkillHub.Domain.Conversion;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T021：contracts/output-formats.md §2（US1-AS2、FR-003）
public class ClaudeRendererTests
{
    private static readonly ClaudeRenderer Renderer = new();

    [Fact]
    public void Skill_md_is_the_normalized_source_text()
    {
        var source = "\uFEFF---\r\nname: pr-check\r\nversion: 1.2.0\r\ndescription: '單引號 說明'\r\nowner: \"@example-org/dev-team-a\"\r\n# 註解\r\ntargets: [claude]\r\ntags: [x]\r\n---\r\n# 指令\r\n內容\r\n";

        var result = Renderer.Render(ConversionDocs.Snapshot(source));

        var expected = source[1..].Replace("\r\n", "\n");
        Assert.Equal(expected, ConversionDocs.Text(ConversionDocs.File(result, ".claude/skills/pr-check/SKILL.md")));
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Missing_final_newline_is_not_added()
    {
        var result = Renderer.Render(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "# 指令\n沒有結尾換行"));

        Assert.EndsWith("沒有結尾換行", ConversionDocs.Text(ConversionDocs.File(result, ".claude/skills/pr-check/SKILL.md")));
    }

    [Fact]
    public void Output_has_no_bom()
    {
        var result = Renderer.Render(ConversionDocs.Snapshot(ConversionDocs.Md()));

        Assert.Equal((byte)'-', ConversionDocs.File(result, ".claude/skills/pr-check/SKILL.md").Content[0]);
    }

    [Fact]
    public void Scripts_are_copied_byte_for_byte_and_sorted()
    {
        var binary = new byte[] { 0, 0xFF, 13, 10, 0x80 };
        var snapshot = ConversionDocs.Snapshot(
            ConversionDocs.Md(ConversionDocs.Frontmatter + "scripts: [scripts/z.sh, scripts/a.bin]\n"),
            ConversionDocs.Script("scripts/z.sh", "echo\r\n"),
            new ScriptFile("scripts/a.bin", binary, 6));

        var result = Renderer.Render(snapshot);

        Assert.Equal(
            [".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/a.bin", ".claude/skills/pr-check/scripts/z.sh"],
            result.Files.Select(f => f.RelativePath));
        Assert.Equal(binary, ConversionDocs.File(result, ".claude/skills/pr-check/scripts/a.bin").Content);
        Assert.Equal("echo\r\n", ConversionDocs.Text(ConversionDocs.File(result, ".claude/skills/pr-check/scripts/z.sh")));
    }

    [Fact]
    public void Managed_unit_is_the_whole_skill_directory()
    {
        var result = Renderer.Render(ConversionDocs.Snapshot(ConversionDocs.Md()));

        var unit = Assert.Single(result.Units);
        Assert.Equal(new ManagedUnit(".claude/skills/pr-check", ManagedUnitKind.Directory), unit);
    }
}
