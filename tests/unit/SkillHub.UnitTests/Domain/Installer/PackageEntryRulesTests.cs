using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T012：research R7 每條規則各一個拒絕案例；每個 CLI 的合法套件
public class PackageEntryRulesTests
{
    private static PackageEntry F(string name) => new(name, PackageEntryKind.File);

    private static readonly PackageEntry[] ClaudeOk = [F(".claude/skills/pr-check/SKILL.md"), F(".claude/skills/pr-check/scripts/check.ps1")];

    private static readonly PackageEntry[] CodexOk = [F(".agents/skills/pr-check/SKILL.md"), F(".skillhub/agents-md/pr-check.md")];

    private static readonly PackageEntry[] AntigravityOk = [F(".agents/skills/pr-check/SKILL.md")];

    [Fact]
    public void Valid_packages_pass_for_each_cli()
    {
        Assert.Null(PackageEntryRules.Check(ClaudeOk, CliTarget.Claude, "pr-check"));
        Assert.Null(PackageEntryRules.Check(CodexOk, CliTarget.Codex, "pr-check"));
        Assert.Null(PackageEntryRules.Check(AntigravityOk, CliTarget.Antigravity, "pr-check"));
    }

    [Fact]
    public void Directory_entries_are_allowed() =>
        Assert.Null(PackageEntryRules.Check([new PackageEntry(".claude/skills/pr-check/", PackageEntryKind.Directory), .. ClaudeOk], CliTarget.Claude, "pr-check"));

    [Theory]
    [InlineData("", "空白")]
    [InlineData(".claude/skills/pr-check/../x.md", ". 或 ..")]
    [InlineData("/abs/SKILL.md", "絕對路徑")]
    [InlineData("C:x", "磁碟代號")]
    [InlineData(".claude\\skills\\pr-check\\x.md", "反斜線")]
    [InlineData(".claude//skills/x.md", "空段")]
    [InlineData(".claude/./skills/x.md", ". 或 ..")]
    [InlineData(".claude/skills/pr-check/a\u0001.md", "控制字元")]
    [InlineData(".claude/skills/pr-check/a<b.md", "Windows 不允許")]
    [InlineData(".claude/skills/pr-check/a:b.md", "Windows 不允許")]
    [InlineData(".claude/skills/pr-check/a\"b.md", "Windows 不允許")]
    [InlineData(".claude/skills/pr-check/a|b.md", "Windows 不允許")]
    [InlineData(".claude/skills/pr-check/a?b.md", "Windows 不允許")]
    [InlineData(".claude/skills/pr-check/a*b.md", "Windows 不允許")]
    [InlineData(".claude/skills/pr-check/a.", "段尾")]
    [InlineData(".claude/skills/pr-check/a ", "段尾")]
    [InlineData(".claude/skills/pr-check/CON", "保留名稱")]
    [InlineData(".claude/skills/pr-check/nul.txt", "保留名稱")]
    [InlineData(".claude/skills/pr-check/com1.md", "保留名稱")]
    public void Bad_names_are_rejected(string name, string reason) =>
        Assert.Contains(reason, PackageEntryRules.CheckName(name), StringComparison.Ordinal);

    [Fact]
    public void Bad_name_in_a_package_is_reported_without_control_characters()
    {
        var error = PackageEntryRules.Check([.. ClaudeOk, F(".claude/skills/pr-check/a\u0007.md")], CliTarget.Claude, "pr-check");

        Assert.NotNull(error);
        Assert.DoesNotContain('\u0007', error);
    }

    [Theory]
    [InlineData(PackageEntryKind.SymbolicLink, "符號連結")]
    [InlineData(PackageEntryKind.Other, "不是一般檔案")]
    public void Links_and_special_entries_are_rejected(PackageEntryKind kind, string reason) =>
        Assert.Contains(reason, PackageEntryRules.Check([.. ClaudeOk, new PackageEntry(".claude/skills/pr-check/link", kind)], CliTarget.Claude, "pr-check"), StringComparison.Ordinal);

    [Theory]
    [InlineData(CliTarget.Claude, ".agents/skills/pr-check/x.md")]
    [InlineData(CliTarget.Claude, ".claude/skills/other/x.md")]
    [InlineData(CliTarget.Claude, "README.md")]
    [InlineData(CliTarget.Claude, ".skillhub/agents-md/pr-check.md")]
    [InlineData(CliTarget.Antigravity, ".skillhub/agents-md/pr-check.md")]
    [InlineData(CliTarget.Codex, ".skillhub/agents-md/other.md")]
    [InlineData(CliTarget.Codex, ".claude/skills/pr-check/x.md")]
    public void Entries_outside_the_cli_scope_are_rejected(CliTarget cli, string extra)
    {
        PackageEntry[] baseline = cli switch { CliTarget.Claude => ClaudeOk, CliTarget.Codex => CodexOk, _ => AntigravityOk };

        Assert.Contains("範圍", PackageEntryRules.Check([.. baseline, F(extra)], cli, "pr-check"), StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_skill_md_is_rejected() =>
        Assert.Contains("SKILL.md", PackageEntryRules.Check([F(".claude/skills/pr-check/scripts/check.ps1")], CliTarget.Claude, "pr-check"), StringComparison.Ordinal);

    [Fact]
    public void Codex_without_agents_md_block_is_rejected() =>
        Assert.Contains(".skillhub/agents-md/pr-check.md", PackageEntryRules.Check(AntigravityOk, CliTarget.Codex, "pr-check"), StringComparison.Ordinal);

    [Fact]
    public void Case_insensitive_duplicates_are_rejected() =>
        Assert.Contains("重複", PackageEntryRules.Check([.. ClaudeOk, F(".claude/skills/pr-check/skill.md".Replace("skill.md", "Skill.MD", StringComparison.Ordinal))], CliTarget.Claude, "pr-check") ?? "", StringComparison.Ordinal);

    [Fact]
    public void Too_many_entries_are_rejected()
    {
        var entries = Enumerable.Range(0, PackageEntryRules.MaxEntries + 1).Select(i => F($".claude/skills/pr-check/f{i}.md")).ToList();

        Assert.Contains("上限", PackageEntryRules.Check(entries, CliTarget.Claude, "pr-check"), StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_match_contract()
    {
        Assert.Equal(32L * 1024 * 1024, PackageEntryRules.MaxPackageSize);
        Assert.Equal(1000, PackageEntryRules.MaxEntries);
        Assert.Equal(8L * 1024 * 1024, PackageEntryRules.MaxFileSize);
        Assert.Equal(32L * 1024 * 1024, PackageEntryRules.MaxTotalSize);
    }
}
