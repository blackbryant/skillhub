using SkillHub.Application.Registry;

namespace SkillHub.UnitTests.Application.Registry;

// T031：research R11
public class ChangedSkillResolverTests
{
    private static RepoChange A(string p) => new(RepoChangeStatus.Added, p);

    private static RepoChange M(string p) => new(RepoChangeStatus.Modified, p);

    private static RepoChange D(string p) => new(RepoChangeStatus.Deleted, p);

    [Fact]
    public void Changed_file_belongs_to_the_nearest_skill_folder_including_nested_paths()
    {
        string[] head = ["skills/team/x/SKILL.md", "skills/team/x/scripts/a.ps1", "skills/team/SKILL.md"];
        var result = ChangedSkillResolver.Resolve([M("skills/team/x/scripts/a.ps1")], head, head);
        var skill = Assert.Single(result.Skills);
        Assert.Equal("skills/team/x", skill.SkillDirectory);
        Assert.Equal(SkillChange.Modified, skill.Change);
        Assert.Equal("skills/team/x/SKILL.md", skill.SkillFile);
    }

    [Fact]
    public void Script_only_change_counts_as_skill_modification()
    {
        string[] files = ["skills/a/SKILL.md", "skills/a/scripts/x.sh"];
        var skill = Assert.Single(ChangedSkillResolver.Resolve([M("skills/a/scripts/x.sh")], files, files).Skills);
        Assert.Equal(["skills/a/scripts/x.sh"], skill.ChangedFiles);
    }

    [Fact]
    public void New_skill_is_added()
    {
        var skill = Assert.Single(ChangedSkillResolver.Resolve([A("skills/a/SKILL.md")], ["skills/a/SKILL.md"], []).Skills);
        Assert.Equal(SkillChange.Added, skill.Change);
    }

    [Fact]
    public void Whole_folder_deleted_is_deleted()
    {
        var skill = Assert.Single(ChangedSkillResolver.Resolve(
            [D("skills/a/SKILL.md"), D("skills/a/x.sh")], [], ["skills/a/SKILL.md", "skills/a/x.sh"]).Skills);
        Assert.Equal(SkillChange.Deleted, skill.Change);
        Assert.Equal(2, skill.ChangedFiles.Count);
    }

    [Fact]
    public void Rename_is_old_deleted_plus_new_added()
    {
        var result = ChangedSkillResolver.Resolve(
            [D("skills/old/SKILL.md"), A("skills/new/SKILL.md")], ["skills/new/SKILL.md"], ["skills/old/SKILL.md"]);
        Assert.Equal([("skills/new", SkillChange.Added), ("skills/old", SkillChange.Deleted)], result.Skills.Select(s => (s.SkillDirectory, s.Change)));
    }

    [Fact]
    public void Files_outside_skills_do_not_belong_to_any_skill()
    {
        var result = ChangedSkillResolver.Resolve([M("src/a.cs"), M("skills/README.md")], ["skills/README.md"], ["skills/README.md"]);
        Assert.Empty(result.Skills);
        Assert.Contains("src/a.cs", result.ChangedPaths);
    }

    [Theory]
    [InlineData("registry/policy/approved-licenses.json")]
    [InlineData("registry/deprecations.json")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData(".github/rulesets/main.json")]
    [InlineData(".gitleaks.toml")]
    [InlineData(".gitleaksignore")]
    [InlineData("CODEOWNERS")]
    [InlineData("skills/team/x/skillhub-exceptions.yml")]
    public void Protected_files_are_listed(string path)
    {
        var result = ChangedSkillResolver.Resolve([M(path)], [], []);
        Assert.Equal([path], result.ProtectedFiles);
    }

    [Theory]
    [InlineData("registry/README.md")]
    [InlineData("src/CODEOWNERS.cs")]
    [InlineData("docs/skillhub-exceptions.yml")]
    public void Other_files_are_not_protected(string path) => Assert.False(ChangedSkillResolver.IsProtected(path));
}
