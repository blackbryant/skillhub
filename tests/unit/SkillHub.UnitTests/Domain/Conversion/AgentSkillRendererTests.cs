using System.Text;
using SkillHub.Domain;
using SkillHub.Domain.Conversion;
using SkillHub.UnitTests.TestSupport;
using YamlDotNet.RepresentationModel;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T022：contracts/output-formats.md §3a（US1-AS4、FR-004、FR-005、FR-006）
public class AgentSkillRendererTests
{
    private const string SkillPath = ".agents/skills/pr-check/SKILL.md";

    [Fact]
    public void Frontmatter_has_only_standard_fields_in_fixed_order()
    {
        var snapshot = ConversionDocs.Snapshot(
            ConversionDocs.Frontmatter + "min_cli: { claude: \"2.0\" }\nscripts: [scripts/check.ps1]\ntags: [x]\nlicense: MIT\n",
            "# PR 自檢\n內容\n",
            ConversionDocs.Script("scripts/check.ps1", "Write-Host ok\n", 8));

        var result = new AgentSkillRenderer(warnAntigravityPreload: true).Render(snapshot);

        var expected =
            "---\n" +
            "name: pr-check\n" +
            "description: \"提交 PR 前執行檢查\"\n" +
            "metadata:\n" +
            "  version: \"1.2.0\"\n" +
            "  owner: \"@example-org/dev-team-a\"\n" +
            "---\n" +
            "# PR 自檢\n內容\n";
        Assert.Equal(expected, ConversionDocs.Text(ConversionDocs.File(result, SkillPath)));
    }

    [Fact]
    public void Special_characters_round_trip_through_yaml()
    {
        var description = "- 開頭：引號 \" 反斜線 \\ 中文 🚀";
        var frontmatter = ConversionDocs.Frontmatter
            .Replace("description: 提交 PR 前執行檢查", "description: \"- 開頭：引號 \\\" 反斜線 \\\\ 中文 🚀\"")
            .Replace("version: 1.2.0", "version: 1.0.0-beta.1");
        var snapshot = ConversionDocs.Snapshot(frontmatter, "tab\t行尾空白  \n");

        var text = ConversionDocs.Text(ConversionDocs.File(new AgentSkillRenderer(false).Render(snapshot), SkillPath));

        var yaml = new YamlStream();
        yaml.Load(new StringReader(text.Split("---\n")[1]));
        var root = (YamlMappingNode)yaml.Documents[0].RootNode;
        Assert.Equal(["name", "description", "metadata"], root.Children.Keys.Select(k => ((YamlScalarNode)k).Value));
        Assert.Equal(description, ((YamlScalarNode)root.Children[new YamlScalarNode("description")]).Value);
        var metadata = (YamlMappingNode)root.Children[new YamlScalarNode("metadata")];
        Assert.Equal(["version", "owner"], metadata.Children.Keys.Select(k => ((YamlScalarNode)k).Value));
        Assert.Equal("1.0.0-beta.1", ((YamlScalarNode)metadata.Children[new YamlScalarNode("version")]).Value);
        Assert.EndsWith("---\ntab\t行尾空白  \n", text);
    }

    [Fact]
    public void Missing_final_newline_is_added()
    {
        var result = new AgentSkillRenderer(false).Render(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "# 指令\n沒有結尾換行"));

        Assert.EndsWith("---\n# 指令\n沒有結尾換行\n", ConversionDocs.Text(ConversionDocs.File(result, SkillPath)));
    }

    [Fact]
    public void Scripts_go_under_the_agent_skill_directory()
    {
        var snapshot = ConversionDocs.Snapshot(
            ConversionDocs.Md(ConversionDocs.Frontmatter + "scripts: [scripts/check.ps1]\n"),
            ConversionDocs.Script("scripts/check.ps1", "Write-Host ok\r\n", 6));

        var result = new AgentSkillRenderer(false).Render(snapshot);

        Assert.Equal([SkillPath, ".agents/skills/pr-check/scripts/check.ps1"], result.Files.Select(f => f.RelativePath));
        Assert.Equal("Write-Host ok\r\n", ConversionDocs.Text(ConversionDocs.File(result, ".agents/skills/pr-check/scripts/check.ps1")));
        Assert.Equal(new ManagedUnit(".agents/skills/pr-check", ManagedUnitKind.Directory), Assert.Single(result.Units));
    }

    [Fact]
    public void Large_skill_md_warns_only_when_antigravity_is_a_target()
    {
        var body = "# 很長\n" + new string('x', AgentSkillRenderer.AntigravityPreloadLimitBytes) + "\n";
        var snapshot = ConversionDocs.Snapshot(ConversionDocs.Frontmatter, body);

        var withAntigravity = new AgentSkillRenderer(warnAntigravityPreload: true).Render(snapshot);
        var codexOnly = new AgentSkillRenderer(warnAntigravityPreload: false).Render(snapshot);

        var warning = Assert.Single(withAntigravity.Warnings);
        Assert.Equal(ErrorCodes.ConversionAntigravityPreloadLimit, warning.Code);
        Assert.Equal(ErrorCodes.FileField, warning.Field);
        Assert.Equal(0, warning.Line);
        Assert.StartsWith("antigravity：", warning.Message);
        Assert.Contains(Encoding.UTF8.GetByteCount(ConversionDocs.Text(ConversionDocs.File(withAntigravity, SkillPath))).ToString(), warning.Message);
        Assert.Empty(codexOnly.Warnings);
        Assert.Equal(ConversionDocs.File(withAntigravity, SkillPath).Content, ConversionDocs.File(codexOnly, SkillPath).Content);
    }

    [Fact]
    public void Exactly_at_the_limit_does_not_warn()
    {
        var header = ConversionDocs.Text(ConversionDocs.File(new AgentSkillRenderer(false).Render(ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "x\n")), SkillPath));
        var padding = AgentSkillRenderer.AntigravityPreloadLimitBytes - Encoding.UTF8.GetByteCount(header);
        var snapshot = ConversionDocs.Snapshot(ConversionDocs.Frontmatter, "x" + new string('y', padding) + "\n");

        var result = new AgentSkillRenderer(warnAntigravityPreload: true).Render(snapshot);

        Assert.Equal(AgentSkillRenderer.AntigravityPreloadLimitBytes, ConversionDocs.File(result, SkillPath).Content.Length);
        Assert.Empty(result.Warnings);
    }
}
