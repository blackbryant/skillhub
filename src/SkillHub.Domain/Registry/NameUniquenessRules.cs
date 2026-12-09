using SkillHub.Domain.Model;

namespace SkillHub.Domain.Registry;

/// <summary>skills/ 下的一份 Skill（只需要名稱與位置）。</summary>
public sealed record NamedSkill(string SkillFile, string Name, int NameLine);

/// <summary>FR-007：Registry 內 Skill 名稱全域唯一（序數比較）。</summary>
public static class NameUniquenessRules
{
    /// <summary><paramref name="skill"/> 與 <paramref name="all"/> 中其他同名 Skill 衝突時回傳 SH-E308，<c>related</c> 列出其他路徑（序數排序）。</summary>
    public static GateIssue? Check(NamedSkill skill, IEnumerable<NamedSkill> all)
    {
        var others = all
            .Where(s => string.Equals(s.Name, skill.Name, StringComparison.Ordinal) && !string.Equals(s.SkillFile, skill.SkillFile, StringComparison.Ordinal))
            .Select(s => s.SkillFile)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        return others.Count == 0
            ? null
            : new GateIssue(
                ErrorCodes.DuplicateSkillName, skill.SkillFile, skill.NameLine,
                $"名稱「{skill.Name}」與 {string.Join("、", others)} 重複",
                "改用不同名稱；Registry 中的名稱必須全域唯一")
            { Field = "name", Related = others };
    }
}
