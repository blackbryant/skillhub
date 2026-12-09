using System.Text;
using SkillHub.Domain;
using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Conversion;

// 002 T026：ConvertSkillsUseCase 成功路徑（US1-AS1、AS5、FR-002、FR-005、FR-008）
public class ConvertSkillsUseCaseTests
{
    [Fact]
    public async Task Without_targets_converts_every_declared_cli()
    {
        var world = new ConversionWorld();
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check", extra: "min_cli: { claude: \"2.0\", antigravity: \"1.2\" }\n"));

        var report = await world.RunAsync();

        var result = Assert.Single(report.Results);
        Assert.True(result.Passed);
        Assert.Equal("pr-check", result.Name);
        Assert.Equal("1.0.0", result.Version);
        Assert.Equal([CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity], result.Targets.Select(t => t.Cli));
        Assert.Equal(["2.0", null, "1.2"], result.Targets.Select(t => t.MinCli));
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], result.Targets[0].Files);
        Assert.Equal([".agents/skills/pr-check/SKILL.md", ".skillhub/agents-md/pr-check.md"], result.Targets[1].Files);
        Assert.Equal([".agents/skills/pr-check/SKILL.md"], result.Targets[2].Files);
    }

    [Fact]
    public async Task Codex_and_antigravity_share_one_agent_skill_written_once()
    {
        var world = new ConversionWorld();
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check"));

        var report = await world.RunAsync([CliTarget.Codex, CliTarget.Antigravity]);

        Assert.True(report.Passed);
        var write = Assert.Single(world.Writes);
        Assert.Equal(
            [".agents/skills/pr-check", ".skillhub/agents-md/pr-check.md"],
            write.Units.Select(u => u.RelativePath).Order(StringComparer.Ordinal));
        Assert.Equal(write.Files.Count, write.Files.Select(f => f.RelativePath).Distinct().Count());
        Assert.Single(write.Files, f => f.RelativePath == ".agents/skills/pr-check/SKILL.md");
    }

    [Fact]
    public async Task In_memory_codex_and_antigravity_files_are_the_same_objects()
    {
        var world = new ConversionWorld();
        var path = world.AddSkill("pr-check", ConversionWorld.Skill("pr-check"));

        var converted = await world.UseCase().ConvertInMemoryAsync(new SkillHub.Application.SkillSource(path, "/skills/pr-check"), null, CancellationToken.None);

        var codex = Assert.Single(converted.Files[CliTarget.Codex], f => f.RelativePath == ".agents/skills/pr-check/SKILL.md");
        var antigravity = Assert.Single(converted.Files[CliTarget.Antigravity]);
        Assert.Same(codex, antigravity);
    }

    [Fact]
    public async Task Subset_outputs_only_the_subset()
    {
        var world = new ConversionWorld();
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check"));

        var report = await world.RunAsync([CliTarget.Antigravity]);

        var result = Assert.Single(report.Results);
        Assert.Equal([CliTarget.Antigravity], result.Targets.Select(t => t.Cli));
        Assert.DoesNotContain(world.Writes[0].Files, f => f.RelativePath.StartsWith(".skillhub/", StringComparison.Ordinal));
        Assert.DoesNotContain(world.Writes[0].Files, f => f.RelativePath.StartsWith(".claude/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Claude_shell_syntax_fails_the_whole_skill_for_every_target()
    {
        var world = new ConversionWorld();
        world.AddSkill("shell", ConversionWorld.Skill("shell", body: "# 指令\n!`ls`\n"));

        var all = await world.RunAsync();

        var result = Assert.Single(all.Results);
        Assert.False(result.Passed);
        Assert.Equal(ErrorCodes.ConversionAutoExecSyntax, Assert.Single(result.Errors).Code);
        Assert.All(result.Targets, t => Assert.Empty(t.Files));
        Assert.Empty(world.Writes);

        var withoutClaude = await world.RunAsync([CliTarget.Codex, CliTarget.Antigravity]);
        Assert.True(withoutClaude.Passed);
    }

    [Fact]
    public async Task Warnings_from_001_and_converters_are_listed()
    {
        var world = new ConversionWorld();
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check", extra: "scripts: [scripts/check.ps1]\ntags: [x]\n"));
        world.AddScript("pr-check", "scripts/check.ps1", Encoding.UTF8.GetBytes("Write-Host ok\r\n"));

        var report = await world.RunAsync();

        var result = Assert.Single(report.Results);
        Assert.Equal([ErrorCodes.UnknownField, ErrorCodes.ConversionCodexScriptsNotInAgentsMd], result.Warnings.Select(w => w.Code).Order(StringComparer.Ordinal));
        Assert.Equal("Write-Host ok\r\n", Encoding.UTF8.GetString(world.Writes[0].Files.Single(f => f.RelativePath == ".claude/skills/pr-check/scripts/check.ps1").Content));
    }

    [Fact]
    public async Task Scripts_declared_with_backslash_or_twice_are_read_once()
    {
        var world = new ConversionWorld();
        world.AddSkill("deep", ConversionWorld.Skill("deep", extra: "scripts:\n  - scripts\\sub\\x.sh\n  - scripts/sub/x.sh\n"));
        world.AddScript("deep", "scripts/sub/x.sh", [1, 2, 3]);

        var report = await world.RunAsync([CliTarget.Claude]);

        Assert.True(report.Passed);
        Assert.Equal(["/skills/deep/scripts/sub/x.sh"], world.ScriptReads);
        Assert.Contains(".claude/skills/deep/scripts/sub/x.sh", report.Results[0].Targets[0].Files);
    }

    [Fact]
    public async Task Results_are_sorted_by_path()
    {
        var world = new ConversionWorld();
        world.AddSkill("zeta", ConversionWorld.Skill("zeta"));
        world.AddSkill("alpha", ConversionWorld.Skill("alpha"));

        var report = await world.RunAsync();

        Assert.Equal(["/skills/alpha/SKILL.md", "/skills/zeta/SKILL.md"], report.Results.Select(r => r.Path));
        Assert.Equal(2, world.Writes.Count);
    }
}
