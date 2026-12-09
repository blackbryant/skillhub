using SkillHub.Domain;
using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T025：contracts/cli-syntax.md C1–C8（US1-AS6、FR-005a）
public class CliSyntaxScannerTests
{
    private const int FirstBodyLine = 8;

    private static (IReadOnlyList<ValidationIssue> Errors, IReadOnlyList<ValidationIssue> Warnings) Claude(string body, string extraFrontmatter = "") =>
        CliSyntaxScanner.Scan(ConversionDocs.Snapshot(ConversionDocs.Frontmatter + extraFrontmatter, body), CliTarget.Claude);

    [Theory]
    [InlineData("!`ls`")]
    [InlineData("目前分支 !`git branch`")]
    [InlineData("KEY=!`cmd`")]
    [InlineData("    !`indented`")]
    public void C1_inline_shell_is_rejected_anywhere(string line)
    {
        var (errors, _) = Claude(line + "\n");

        var error = Assert.Single(errors);
        Assert.Equal(ErrorCodes.ConversionAutoExecSyntax, error.Code);
        Assert.Equal(ErrorCodes.BodyField, error.Field);
        Assert.Equal(FirstBodyLine, error.Line);
        Assert.StartsWith("claude：", error.Message);
    }

    [Fact]
    public void C1_inside_code_block_is_rejected_and_all_lines_are_listed_once()
    {
        var (errors, _) = Claude("!`a` !`b`\n一般\n```bash\necho !`ls`\n```\n");

        var error = Assert.Single(errors);
        Assert.Equal(FirstBodyLine, error.Line);
        Assert.Contains($"第 {FirstBodyLine}、{FirstBodyLine + 3} 行", error.Message);
    }

    [Theory]
    [InlineData("```!")]
    [InlineData("```` !")]
    [InlineData("~~~!")]
    [InlineData("~~~ !")]
    [InlineData("   ```!")]
    [InlineData("\t```!")]
    public void C2_shell_fence_is_rejected(string fence)
    {
        var (errors, _) = Claude("# 指令\n" + fence + "\ndotnet --info\n```\n");

        var error = Assert.Single(errors);
        Assert.Equal(ErrorCodes.ConversionAutoExecSyntax, error.Code);
        Assert.Equal(FirstBodyLine + 1, error.Line);
    }

    [Theory]
    [InlineData("```bash")]
    [InlineData("``!")]
    [InlineData("text ```!")]
    public void Ordinary_fences_are_not_rejected(string fence)
    {
        var (errors, _) = Claude("# 指令\n" + fence + "\nx\n```\n");

        Assert.Empty(errors);
    }

    [Fact]
    public void C1_and_c2_are_reported_separately()
    {
        var (errors, _) = Claude("!`ls`\n```!\nx\n```\n");

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void C3_hooks_key_is_rejected_at_its_line()
    {
        var (errors, _) = Claude("# 指令\n", "hooks:\n  PreToolUse: []\n");

        var error = Assert.Single(errors);
        Assert.Equal(ErrorCodes.ConversionAutoExecSyntax, error.Code);
        Assert.Equal("hooks", error.Field);
        Assert.Equal(7, error.Line);
    }

    [Theory]
    [InlineData("$ARGUMENTS")]
    [InlineData("$ARGUMENTS[0]")]
    [InlineData("第一個 $1 參數")]
    [InlineData("$0")]
    [InlineData("${CLAUDE_SKILL_DIR}/scripts")]
    [InlineData("${CLAUDE_SESSION_ID}")]
    public void C4_c5_c7_placeholders_warn(string line)
    {
        var (errors, warnings) = Claude(line + "\n");

        Assert.Empty(errors);
        var warning = Assert.Single(warnings);
        Assert.Equal(ErrorCodes.ConversionClaudeSubstitution, warning.Code);
        Assert.Equal(ErrorCodes.BodyField, warning.Field);
        Assert.Equal(FirstBodyLine, warning.Line);
        Assert.StartsWith("claude：", warning.Message);
    }

    [Theory]
    [InlineData("價格 \\$1.00")]
    [InlineData("$x 沒有宣告")]
    [InlineData("$ 單獨的錢號")]
    [InlineData("{CLAUDE_SKILL_DIR}")]
    public void Escaped_or_undeclared_dollar_does_not_warn(string line)
    {
        var (_, warnings) = Claude(line + "\n");

        Assert.Empty(warnings);
    }

    [Fact]
    public void C6_declared_argument_names_warn_only_on_exact_names()
    {
        var (_, hit) = Claude("議題 $issue\n", "arguments: [issue]\n");
        var (_, miss) = Claude("議題 $issues 與 $issue_2\n", "arguments: [issue]\n");
        var (_, scalarList) = Claude("$branch\n", "arguments: issue branch\n");

        Assert.Single(hit);
        Assert.DoesNotContain(miss, w => w.Code == ErrorCodes.ConversionClaudeSubstitution);
        Assert.Single(scalarList);
    }

    [Fact]
    public void Placeholders_are_merged_into_one_warning_listing_lines_and_syntax()
    {
        var (_, warnings) = Claude("$ARGUMENTS\n一般\n${CLAUDE_SKILL_DIR} 與 $ARGUMENTS\n");

        var warning = Assert.Single(warnings);
        Assert.Contains($"第 {FirstBodyLine}、{FirstBodyLine + 2} 行", warning.Message);
        Assert.Contains("$ARGUMENTS、${CLAUDE_SKILL_DIR}", warning.Message);
    }

    [Fact]
    public void C8_allowed_tools_warns_at_its_line()
    {
        var (errors, warnings) = Claude("# 指令\n", "allowed-tools: Bash Read\n");

        Assert.Empty(errors);
        var warning = Assert.Single(warnings);
        Assert.Equal(ErrorCodes.ConversionClaudeAllowedTools, warning.Code);
        Assert.Equal("allowed-tools", warning.Field);
        Assert.Equal(7, warning.Line);
    }

    [Theory]
    [InlineData(CliTarget.Codex)]
    [InlineData(CliTarget.Antigravity)]
    public void Codex_and_antigravity_have_no_rules(CliTarget target)
    {
        var snapshot = ConversionDocs.Snapshot(
            ConversionDocs.Frontmatter + "hooks: {}\nallowed-tools: Bash\narguments: [issue]\n",
            "!`ls`\n```!\nx\n```\n$ARGUMENTS $1 $issue ${CLAUDE_SKILL_DIR}\n");

        var (errors, warnings) = CliSyntaxScanner.Scan(snapshot, target);

        Assert.Empty(errors);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Rules_table_covers_c1_to_c8_for_claude_only()
    {
        Assert.Equal(["C1", "C2", "C3", "C4", "C5", "C6", "C7", "C8"], CliSyntaxRules.All.Select(r => r.Id));
        Assert.All(CliSyntaxRules.All, r => Assert.Equal(CliTarget.Claude, r.Cli));
    }
}
