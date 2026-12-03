using SkillHub.Domain.Model;

namespace SkillHub.Application;

public sealed record ValidationReport(IReadOnlyList<SkillValidationResult> Results)
{
    public bool Passed => Results.All(r => r.Passed);
}
