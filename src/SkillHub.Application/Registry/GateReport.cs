using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry;

public enum CheckStatus
{
    Pass,
    Fail,
    Skipped,
}

/// <summary>受影響 Skill 的變更種類（research R11）；<see cref="Full"/> 用於 publish 的整份檢查。</summary>
public enum SkillChange
{
    Added,
    Modified,
    Deleted,
    Full,
}

public enum GateMode
{
    Pr,
    Publish,
}

/// <summary>一項檢查的結果。<see cref="Status"/> 為 Fail 若且唯若有 error；略過時另有原因。</summary>
public sealed record CheckResult
{
    private CheckResult(GateCheck check, IReadOnlyList<GateIssue> issues, string? skippedReason)
    {
        Check = check;
        Issues = GateIssue.Sort(issues);
        SkippedReason = skippedReason;
    }

    public GateCheck Check { get; }

    public IReadOnlyList<GateIssue> Issues { get; }

    public string? SkippedReason { get; }

    public CheckStatus Status =>
        SkippedReason is not null ? CheckStatus.Skipped
        : Issues.Any(i => i.Severity == Severity.Error) ? CheckStatus.Fail
        : CheckStatus.Pass;

    public static CheckResult From(GateCheck check, IEnumerable<GateIssue> issues) => new(check, issues.ToList(), null);

    public static CheckResult Skipped(GateCheck check, string reason, IEnumerable<GateIssue>? issues = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new CheckResult(check, issues?.ToList() ?? [], reason);
    }
}

/// <summary>一個 Skill 的閘門結果。<see cref="Path"/> 是 SKILL.md 相對 repo 根目錄的路徑。</summary>
public sealed record SkillGateResult(
    string Path,
    string? Name,
    SkillChange Change,
    IReadOnlyList<CheckResult> Checks,
    IReadOnlyList<UsedException> ExceptionsUsed)
{
    public bool Passed => Checks.All(c => c.Status == CheckStatus.Pass);
}

public sealed record GateSummary(int Skills, int PassedSkills, int FailedSkills, int Errors, int Warnings);

/// <summary>整份 Gate Report（contracts/gate-report.schema.json）。</summary>
public sealed record GateReport
{
    public GateReport(GateMode mode, string? @base, string head, IEnumerable<SkillGateResult> skills, IEnumerable<CheckResult> repository)
    {
        Mode = mode;
        Base = @base;
        Head = head;
        Skills = skills.OrderBy(s => s.Path, StringComparer.Ordinal).ToList();
        Repository = repository.ToList();
    }

    public GateMode Mode { get; }

    public string? Base { get; }

    public string Head { get; }

    /// <summary>依 Path 序數排序。</summary>
    public IReadOnlyList<SkillGateResult> Skills { get; }

    /// <summary>不屬於任何 Skill 的檢查（機密、保護檔、下架紀錄）。</summary>
    public IReadOnlyList<CheckResult> Repository { get; }

    /// <summary>沒有任何 error，也沒有任何 skipped。</summary>
    public bool Passed => Skills.All(s => s.Passed) && Repository.All(c => c.Status == CheckStatus.Pass);

    public IEnumerable<GateIssue> AllIssues =>
        Skills.SelectMany(s => s.Checks).Concat(Repository).SelectMany(c => c.Issues);

    public GateSummary Summary
    {
        get
        {
            var issues = AllIssues.ToList();
            var passed = Skills.Count(s => s.Passed);
            return new GateSummary(
                Skills.Count,
                passed,
                Skills.Count - passed,
                issues.Count(i => i.Severity == Severity.Error),
                issues.Count(i => i.Severity == Severity.Warning));
        }
    }
}
