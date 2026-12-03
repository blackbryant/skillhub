using SkillHub.Domain.Model;

namespace SkillHub.Domain.Rules;

/// <summary>目錄層級的規則：名稱重複警告 SH-W105（006 research R6）。全域唯一性正式由 Registry（003）負責。</summary>
public static class CatalogRules
{
    /// <returns>以相對路徑為鍵，名稱重複的每一筆各一個 SH-W105。</returns>
    public static IReadOnlyDictionary<string, ValidationIssue> FindDuplicateNames(IReadOnlyList<(string RelativePath, SkillDisplayInfo Display)> skills)
    {
        var result = new Dictionary<string, ValidationIssue>(StringComparer.Ordinal);
        var groups = skills
            .Where(s => s.Display.Name is not null)
            .GroupBy(s => s.Display.Name!, StringComparer.Ordinal)
            .Where(g => g.Count() > 1);

        foreach (var group in groups)
        {
            foreach (var skill in group)
            {
                var others = string.Join("、", group.Where(o => o.RelativePath != skill.RelativePath).Select(o => o.RelativePath));
                result[skill.RelativePath] = new ValidationIssue(
                    ErrorCodes.DuplicateName,
                    "name",
                    skill.Display.NameLine ?? 1,
                    $"名稱「{group.Key}」與 {others} 重複",
                    "改用不同的名稱；全域唯一性正式由 Registry（003）檢查");
            }
        }

        return result;
    }
}
