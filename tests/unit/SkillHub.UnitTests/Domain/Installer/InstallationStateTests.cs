using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T028：data-model §5 — Intact／Missing／Modified／Corrupt，修改優先於缺少
public class InstallationStateTests
{
    private static readonly string A = new('a', 64);
    private static readonly string B = new('b', 64);

    private static Installation Native() => new(
        CliTarget.Claude, InstallMode.Native, Catalogs.S("1.0.0"), "https://x/index.json", A, null, "2026-12-09T20:15:00+08:00",
        [new InstalledFile(".claude/skills/a/SKILL.md", A), new InstalledFile(".claude/skills/a/x.md", B)], null);

    private static Installation AgentsMd() => new(
        CliTarget.Codex, InstallMode.AgentsMd, Catalogs.S("1.0.0"), "https://x/index.json", A, null, "2026-12-09T20:15:00+08:00", [], new AgentsMdBlockRecord(A, false));

    [Fact]
    public void Intact() =>
        Assert.Equal(InstallationStateKind.Intact, InstallationStateEvaluator.EvaluateNative(Native(), new Dictionary<string, string?> { [".claude/skills/a/SKILL.md"] = A, [".claude/skills/a/x.md"] = B }).Kind);

    [Fact]
    public void Missing()
    {
        var state = InstallationStateEvaluator.EvaluateNative(Native(), new Dictionary<string, string?> { [".claude/skills/a/SKILL.md"] = A });

        Assert.Equal(InstallationStateKind.Missing, state.Kind);
        Assert.Equal([".claude/skills/a/x.md"], state.MissingFiles);
    }

    [Fact]
    public void Modified_wins_over_missing()
    {
        var state = InstallationStateEvaluator.EvaluateNative(Native(), new Dictionary<string, string?> { [".claude/skills/a/SKILL.md"] = B });

        Assert.Equal(InstallationStateKind.Modified, state.Kind);
        Assert.Equal([".claude/skills/a/SKILL.md"], state.ModifiedFiles);
        Assert.Equal([".claude/skills/a/x.md"], state.MissingFiles);
    }

    [Theory]
    [InlineData(true, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null, InstallationStateKind.Intact)]
    [InlineData(true, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", null, InstallationStateKind.Modified)]
    [InlineData(true, null, null, InstallationStateKind.Missing)]
    [InlineData(false, null, null, InstallationStateKind.Missing)]
    [InlineData(true, null, "標記不完整", InstallationStateKind.Corrupt)]
    public void Agents_md(bool exists, string? sha, string? corrupt, InstallationStateKind expected) =>
        Assert.Equal(expected, InstallationStateEvaluator.EvaluateAgentsMd(AgentsMd(), new AgentsMdBlockStatus(exists, sha, corrupt)).Kind);
}
