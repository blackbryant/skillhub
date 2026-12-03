using SkillHub.Domain.Rules;

namespace SkillHub.UnitTests.Domain;

// 006 T007：由 SkillFormatRules 私有方法提升，供 Web 目錄排除逃逸的 SKILL.md（research R4）
public class PathContainmentTests
{
    [Theory]
    [InlineData("/skills/a/SKILL.md", "/skills", true)]
    [InlineData("/skills/a/b/c.ps1", "/skills/a", true)]
    [InlineData("/skills/a/SKILL.md", "/skills/", true)]
    [InlineData("\\skills\\a\\SKILL.md", "/skills", true)]
    [InlineData("/skills/a/SKILL.md", "\\skills\\", true)]
    [InlineData("/skills", "/skills", false)]
    [InlineData("/skills2/a/SKILL.md", "/skills", false)]
    [InlineData("/other/SKILL.md", "/skills", false)]
    public void Detects_whether_path_is_inside_root(string path, string root, bool expected) =>
        Assert.Equal(expected, PathContainment.IsUnder(path, root));

    [Fact]
    public void Case_rule_follows_platform()
    {
        var inside = PathContainment.IsUnder("/Skills/a/SKILL.md", "/skills");

        Assert.Equal(!OperatingSystem.IsLinux(), inside);
    }
}
