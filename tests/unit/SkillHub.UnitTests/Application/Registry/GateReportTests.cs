using SkillHub.Application.Registry;
using SkillHub.Domain;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Application.Registry;

// T017：CheckResult／SkillGateResult／GateReport 的通過判定、排序與摘要（data-model §1）
public class GateReportTests
{
    private static GateIssue Issue(string code, string file = "skills/a/SKILL.md") => new(code, file, 1, "m", "s");

    [Fact]
    public void Check_status_is_fail_only_with_errors()
    {
        Assert.Equal(CheckStatus.Pass, CheckResult.From(GateCheck.Encoding, []).Status);
        Assert.Equal(CheckStatus.Pass, CheckResult.From(GateCheck.DangerousCommands, [Issue(ErrorCodes.ExceptionUsed)]).Status);
        Assert.Equal(CheckStatus.Fail, CheckResult.From(GateCheck.DangerousCommands, [Issue(ErrorCodes.ExceptionUsed), Issue(ErrorCodes.DangerousCommand)]).Status);
        Assert.Equal(CheckStatus.Skipped, CheckResult.Skipped(GateCheck.Secrets, "本機演練").Status);
    }

    [Fact]
    public void Issues_are_sorted_within_a_check()
    {
        var check = CheckResult.From(GateCheck.Secrets, [Issue("SH-E301", "b"), Issue("SH-E301", "a")]);

        Assert.Equal(["a", "b"], check.Issues.Select(i => i.File));
    }

    [Fact]
    public void Report_sorts_skills_and_counts_summary()
    {
        var ok = new SkillGateResult("skills/b/SKILL.md", "b", SkillChange.Added, [CheckResult.From(GateCheck.Format, [Issue(ErrorCodes.UnknownField)])], []);
        var bad = new SkillGateResult("skills/a/SKILL.md", "a", SkillChange.Modified, [CheckResult.From(GateCheck.Format, [Issue(ErrorCodes.RequiredMissing)])], []);

        var report = new GateReport(GateMode.Pr, "base", "head", [ok, bad], [CheckResult.From(GateCheck.Secrets, [])]);

        Assert.Equal(["skills/a/SKILL.md", "skills/b/SKILL.md"], report.Skills.Select(s => s.Path));
        Assert.False(report.Passed);
        Assert.Equal(new GateSummary(2, 1, 1, 1, 1), report.Summary);
    }

    [Fact]
    public void Skipped_check_makes_report_fail_without_errors()
    {
        var report = new GateReport(GateMode.Pr, "b", "h", [], [CheckResult.Skipped(GateCheck.Secrets, "--skip-secrets")]);

        Assert.False(report.Passed);
        Assert.Equal(0, report.Summary.Errors);
    }

    [Fact]
    public void Empty_report_passes() => Assert.True(new GateReport(GateMode.Publish, null, "h", [], []).Passed);
}
