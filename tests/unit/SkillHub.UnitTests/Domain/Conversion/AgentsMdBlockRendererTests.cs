using SkillHub.Domain;
using SkillHub.Domain.Conversion;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T023：contracts/output-formats.md §3b（US1-AS3、FR-004、FR-006）
public class AgentsMdBlockRendererTests
{
    private const string BlockPath = ".skillhub/agents-md/pr-check.md";
    private static readonly AgentsMdBlockRenderer Renderer = new();

    [Fact]
    public void Block_has_markers_trace_note_title_description_and_body()
    {
        var result = Renderer.Render(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "# PR 自檢\n內容\n"));

        var expected =
            "<!-- skillhub:pr-check -->\n" +
            "<!-- pr-check 1.2.0｜由 SkillHub 產生，請勿手動修改 -->\n" +
            "## pr-check\n" +
            "\n" +
            "提交 PR 前執行檢查\n" +
            "\n" +
            "# PR 自檢\n內容\n" +
            "<!-- /skillhub:pr-check -->\n";
        Assert.Equal(expected, ConversionDocs.Text(ConversionDocs.File(result, BlockPath)));
        Assert.Equal(new ManagedUnit(BlockPath, ManagedUnitKind.File), Assert.Single(result.Units));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Body_without_final_newline_keeps_end_marker_on_its_own_line()
    {
        var result = Renderer.Render(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "內容"));

        Assert.EndsWith("\n內容\n<!-- /skillhub:pr-check -->\n", ConversionDocs.Text(ConversionDocs.File(result, BlockPath)));
    }

    [Fact]
    public void Scripts_are_not_included_and_produce_w213()
    {
        var snapshot = ConversionDocs.Snapshot(
            ConversionDocs.Md(ConversionDocs.Frontmatter + "scripts: [scripts/check.ps1]\n"),
            ConversionDocs.Script("scripts/check.ps1", "echo", 6));

        var result = Renderer.Render(snapshot);

        Assert.Equal([BlockPath], result.Files.Select(f => f.RelativePath));
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ErrorCodes.ConversionCodexScriptsNotInAgentsMd, warning.Code);
        Assert.Equal("scripts", warning.Field);
        Assert.Equal(7, warning.Line);
        Assert.StartsWith("codex：", warning.Message);
    }

    [Fact]
    public void Block_over_32_kib_produces_w214()
    {
        var result = Renderer.Render(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, new string('x', AgentsMdBlockRenderer.CodexProjectDocMaxBytes) + "\n"));

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ErrorCodes.ConversionAgentsMdTooLarge, warning.Code);
        Assert.Equal(ErrorCodes.FileField, warning.Field);
        Assert.Equal(0, warning.Line);
        Assert.StartsWith("codex：", warning.Message);
    }
}
