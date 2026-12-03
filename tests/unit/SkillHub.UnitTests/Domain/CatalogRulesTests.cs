using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.UnitTests.Domain;

// 006 T024：名稱重複警告 SH-W105（contracts/error-codes.md、spec Edge Cases）
public class CatalogRulesTests
{
    private static SkillDisplayInfo Named(string? name, int? line = 2) =>
        SkillDisplayInfo.Empty with { Name = name, NameLine = name is null ? null : line };

    [Fact]
    public void Two_skills_with_the_same_name_both_get_w105()
    {
        var found = CatalogRules.FindDuplicateNames([
            ("team-a/pr-check/SKILL.md", Named("pr-check", 2)),
            ("team-b/pr-check/SKILL.md", Named("pr-check", 3)),
            ("other/SKILL.md", Named("other")),
        ]);

        Assert.Equal(2, found.Count);
        var a = found["team-a/pr-check/SKILL.md"];
        Assert.Equal(ErrorCodes.DuplicateName, a.Code);
        Assert.Equal(Severity.Warning, a.Severity);
        Assert.Equal("name", a.Field);
        Assert.Equal(2, a.Line);
        Assert.Contains("team-b/pr-check/SKILL.md", a.Message);
        Assert.Contains("pr-check", a.Message);
        Assert.Contains("Registry", a.Suggestion);
        Assert.Equal(3, found["team-b/pr-check/SKILL.md"].Line);
        Assert.Contains("team-a/pr-check/SKILL.md", found["team-b/pr-check/SKILL.md"].Message);
    }

    [Fact]
    public void Three_way_duplicate_lists_the_other_two()
    {
        var found = CatalogRules.FindDuplicateNames([
            ("a/SKILL.md", Named("x")),
            ("b/SKILL.md", Named("x")),
            ("c/SKILL.md", Named("x")),
        ]);

        Assert.Equal(3, found.Count);
        Assert.Contains("b/SKILL.md", found["a/SKILL.md"].Message);
        Assert.Contains("c/SKILL.md", found["a/SKILL.md"].Message);
        Assert.DoesNotContain("a/SKILL.md、", found["a/SKILL.md"].Message);
    }

    [Fact]
    public void Different_case_and_null_names_are_not_duplicates()
    {
        var found = CatalogRules.FindDuplicateNames([
            ("a/SKILL.md", Named("demo")),
            ("b/SKILL.md", Named("Demo")),
            ("c/SKILL.md", Named(null)),
            ("d/SKILL.md", Named(null)),
        ]);

        Assert.Empty(found);
    }

    [Fact]
    public void Line_defaults_to_one_when_unknown()
    {
        var found = CatalogRules.FindDuplicateNames([
            ("a/SKILL.md", SkillDisplayInfo.Empty with { Name = "x" }),
            ("b/SKILL.md", SkillDisplayInfo.Empty with { Name = "x" }),
        ]);

        Assert.All(found.Values, w => Assert.Equal(1, w.Line));
    }
}
