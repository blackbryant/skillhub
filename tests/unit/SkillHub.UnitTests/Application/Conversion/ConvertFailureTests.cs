using System.Text;
using SkillHub.Application.Conversion.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Conversion;

// 002 T036：失敗路徑（US2-AS1、AS2、AS4、AS5、FR-001、FR-009、F1、F5）
public class ConvertFailureTests
{
    [Fact]
    public async Task Invalid_001_skill_reports_001_errors_and_never_writes()
    {
        var world = new ConversionWorld();
        world.AddSkill("bad", "---\nname: Bad_Name\nversion: 1.0.0\ndescription: x\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n---\n# 指令\n");

        var report = await world.RunAsync();

        var result = Assert.Single(report.Results);
        Assert.False(result.Passed);
        Assert.Equal(ErrorCodes.InvalidName, Assert.Single(result.Errors).Code);
        Assert.Null(result.Name);
        Assert.Null(result.Version);
        Assert.Empty(result.Targets);
        Assert.Empty(world.Writes);
    }

    [Fact]
    public async Task Unsupported_target_reports_e210_listing_supported_clis()
    {
        var world = new ConversionWorld();
        world.AddSkill("log-redact", ConversionWorld.Skill("log-redact", targets: "[antigravity, claude]"));

        var report = await world.RunAsync([CliTarget.Codex]);

        var result = Assert.Single(report.Results);
        var error = Assert.Single(result.Errors);
        Assert.Equal(ErrorCodes.ConversionTargetUnsupported, error.Code);
        Assert.Equal("targets", error.Field);
        Assert.Equal(6, error.Line);
        Assert.Equal("這個 Skill 不支援 codex（支援：claude、antigravity）", error.Message);
        Assert.Equal("log-redact", result.Name);
        Assert.Empty(result.Targets);
        Assert.Empty(world.Writes);
    }

    [Fact]
    public async Task One_failure_in_a_batch_does_not_stop_the_others()
    {
        var world = new ConversionWorld();
        world.AddSkill("one", ConversionWorld.Skill("one"));
        world.AddSkill("two", "---\nname: two\nversion: 1.0.0\ndescription: x\ntargets: [claude]\n---\n# 指令\n");
        world.AddSkill("three", ConversionWorld.Skill("three"));

        var report = await world.RunAsync();

        Assert.False(report.Passed);
        Assert.Equal([true, true, false], report.Results.Select(r => r.Passed));
        Assert.Equal(2, world.Writes.Count);
        Assert.Equal(new SkillHub.Application.Conversion.ConversionSummary(3, 2, 1, 1, 0), report.Summary);
    }

    [Fact]
    public async Task Same_names_all_fail_with_e211_and_others_convert()
    {
        var world = new ConversionWorld();
        world.AddSkill("a", ConversionWorld.Skill("same-name"));
        world.AddSkill("b", ConversionWorld.Skill("same-name"));
        world.AddSkill("c", ConversionWorld.Skill("unique-name"));

        var report = await world.RunAsync();

        Assert.Equal([false, false, true], report.Results.Select(r => r.Passed));
        foreach (var result in report.Results.Take(2))
        {
            var error = Assert.Single(result.Errors);
            Assert.Equal(ErrorCodes.ConversionDuplicateName, error.Code);
            Assert.Equal("name", error.Field);
            Assert.Equal(2, error.Line);
            Assert.Equal("名稱「same-name」重複：a/SKILL.md、b/SKILL.md", error.Message);
            Assert.All(result.Targets, t => Assert.Empty(t.Files));
        }

        var write = Assert.Single(world.Writes);
        Assert.All(write.Files, f => Assert.Contains("unique-name", f.RelativePath));
    }

    [Fact]
    public async Task Same_names_are_compared_across_all_001_passing_skills_regardless_of_target()
    {
        // F1：A 宣告 [claude]、B 宣告 [codex]，--target claude → 兩份都不輸出
        var world = new ConversionWorld();
        world.AddSkill("a", ConversionWorld.Skill("same-name", targets: "[claude]"));
        world.AddSkill("b", ConversionWorld.Skill("same-name", targets: "[codex]"));

        var report = await world.RunAsync([CliTarget.Claude]);

        Assert.Equal([ErrorCodes.ConversionDuplicateName], report.Results[0].Errors.Select(e => e.Code));
        Assert.Equal(
            [ErrorCodes.ConversionTargetUnsupported, ErrorCodes.ConversionDuplicateName],
            report.Results[1].Errors.Select(e => e.Code).Order(StringComparer.Ordinal));
        Assert.Single(report.Results[0].Targets);
        Assert.Empty(report.Results[1].Targets);
        Assert.Empty(world.Writes);
    }

    [Fact]
    public async Task Invalid_001_skills_are_not_part_of_the_name_comparison()
    {
        var world = new ConversionWorld();
        world.AddSkill("a", ConversionWorld.Skill("same-name"));
        world.AddSkill("b", "---\nname: same-name\nversion: x\ndescription: d\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n---\n# 指令\n");

        var report = await world.RunAsync();

        Assert.True(report.Results[0].Passed);
        Assert.Equal(ErrorCodes.InvalidVersion, Assert.Single(report.Results[1].Errors).Code);
    }

    [Fact]
    public async Task Unreadable_script_reports_e216_at_the_declared_item()
    {
        var world = new ConversionWorld();
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check", extra: "scripts:\n  - scripts/ok.ps1\n  - scripts/locked.ps1\n"));
        world.AddScript("pr-check", "scripts/ok.ps1", Encoding.UTF8.GetBytes("ok"));
        world.AddScript("pr-check", "scripts/locked.ps1", Encoding.UTF8.GetBytes("x"));
        world.UnreadableScripts.Add("/skills/pr-check/scripts/locked.ps1");

        var report = await world.RunAsync();

        var error = Assert.Single(report.Results[0].Errors);
        Assert.Equal(ErrorCodes.ConversionScriptUnreadable, error.Code);
        Assert.Equal("scripts[1]", error.Field);
        Assert.Equal(9, error.Line);
        Assert.Contains("scripts/locked.ps1", error.Message);
        Assert.Equal(3, report.Results[0].Targets.Count);
        Assert.Empty(world.Writes);
    }

    [Fact]
    public async Task Marker_conflict_only_matters_when_codex_is_a_target()
    {
        var world = new ConversionWorld();
        world.AddSkill("m", ConversionWorld.Skill("m", body: "# 指令\n<!-- skillhub:x -->\n"));

        var withCodex = await world.RunAsync([CliTarget.Codex]);
        var withoutCodex = await world.RunAsync([CliTarget.Claude, CliTarget.Antigravity]);

        Assert.Equal(ErrorCodes.ConversionMarkerConflict, Assert.Single(withCodex.Results[0].Errors).Code);
        Assert.True(withoutCodex.Passed);
        Assert.Single(world.Writes);
    }

    [Fact]
    public async Task Write_failure_reports_e215_and_lists_targets_without_files()
    {
        var world = new ConversionWorld { NextOutcome = WriteOutcome.Failed("IOException") };
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check"));

        var report = await world.RunAsync();

        var result = Assert.Single(report.Results);
        var error = Assert.Single(result.Errors);
        Assert.Equal(ErrorCodes.ConversionWriteFailed, error.Code);
        Assert.Equal(ErrorCodes.FileField, error.Field);
        Assert.Equal(0, error.Line);
        Assert.Equal(3, result.Targets.Count);
        Assert.All(result.Targets, t => Assert.Empty(t.Files));
    }

    [Fact]
    public async Task Rejected_output_path_converts_nothing()
    {
        var world = new ConversionWorld
        {
            GuardIssue = new ValidationIssue(ErrorCodes.ConversionOutputPathRejected, ErrorCodes.FileField, 0, "輸出在來源內", "換位置"),
        };
        world.AddSkill("pr-check", ConversionWorld.Skill("pr-check"));

        var report = await world.RunAsync();

        var result = Assert.Single(report.Results);
        Assert.Equal(ConversionWorld.Out, result.Path);
        Assert.Equal(ErrorCodes.ConversionOutputPathRejected, Assert.Single(result.Errors).Code);
        Assert.Empty(result.Targets);
        Assert.Null(result.Name);
        Assert.Empty(world.Writes);
        Assert.Empty(world.ScriptReads);
    }
}
