namespace SkillHub.Domain.Model;

/// <summary>單一 Skill 的驗證結果。</summary>
public sealed record SkillValidationResult
{
    public SkillValidationResult(string path, SkillMetadata? skill, IEnumerable<ValidationIssue> issues)
    {
        var all = issues.ToList();
        Path = path;
        Errors = ValidationIssue.Sort(all.Where(i => i.Severity == Severity.Error));
        Warnings = ValidationIssue.Sort(all.Where(i => i.Severity == Severity.Warning));
        Skill = Errors.Count == 0 ? skill : null;
    }

    /// <summary>SKILL.md 的完整路徑。</summary>
    public string Path { get; }

    public bool Passed => Errors.Count == 0;

    public SkillMetadata? Skill { get; }

    public IReadOnlyList<ValidationIssue> Errors { get; }

    public IReadOnlyList<ValidationIssue> Warnings { get; }
}
