using SkillHub.Domain;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T029：FR-007a、FR-007
public class OwnerTeamRulesTests
{
    [Fact]
    public void Approved_teams_skip_comments_and_blank_lines()
    {
        var (teams, error) = OwnerTeamRules.ParseApprovedTeams("# 註解\n\n  @example-org/dev-team-a  \r\n@example-org/qa-team\n");
        Assert.Null(error);
        Assert.Equal(2, teams!.Count);
    }

    [Theory]
    [InlineData("example-org/dev-team-a")]
    [InlineData("@someone")]
    [InlineData("@a/b c")]
    public void Malformed_line_invalidates_the_whole_list(string line)
    {
        var (teams, error) = OwnerTeamRules.ParseApprovedTeams($"@example-org/dev-team-a\n{line}\n");
        Assert.Null(teams);
        Assert.Contains("第 2 行", error);
    }

    [Fact]
    public void Matching_is_case_insensitive()
    {
        var teams = OwnerTeamRules.ParseApprovedTeams("@Example-Org/Dev-Team-A").Teams!;
        Assert.Null(OwnerTeamRules.Check("@example-org/dev-team-a", 5, "skills/x/SKILL.md", teams));
    }

    [Fact]
    public void Unapproved_owner_is_sh_e309_at_the_owner_line()
    {
        var teams = OwnerTeamRules.ParseApprovedTeams("@example-org/dev-team-a").Teams!;
        var issue = OwnerTeamRules.Check("@example-org/ghost-team", 5, "skills/x/SKILL.md", teams)!;
        Assert.Equal(ErrorCodes.OwnerNotApproved, issue.Code);
        Assert.Equal(5, issue.Line);
        Assert.Equal("owner", issue.Field);
        Assert.Contains("@example-org/ghost-team", issue.Message);
    }

    [Fact]
    public void Repository_approved_teams_file_is_valid() =>
        Assert.Null(OwnerTeamRules.ParseApprovedTeams(File.ReadAllText(SkillHub.UnitTests.TestSupport.RepoPaths.Combine("registry", "policy", "approved-teams.txt"))).Error);
}

public class NameUniquenessRulesTests
{
    [Fact]
    public void Unique_name_passes()
    {
        var all = new[] { new NamedSkill("skills/a/SKILL.md", "a", 2), new NamedSkill("skills/b/SKILL.md", "b", 2) };
        Assert.Null(NameUniquenessRules.Check(all[0], all));
    }

    [Fact]
    public void Duplicate_name_lists_all_other_paths_in_ordinal_order()
    {
        var self = new NamedSkill("skills/b/SKILL.md", "pr-check", 2);
        var all = new[] { new NamedSkill("skills/z/SKILL.md", "pr-check", 2), self, new NamedSkill("skills/a/SKILL.md", "pr-check", 3), new NamedSkill("skills/c/SKILL.md", "other", 2) };
        var issue = NameUniquenessRules.Check(self, all)!;
        Assert.Equal(ErrorCodes.DuplicateSkillName, issue.Code);
        Assert.Equal(["skills/a/SKILL.md", "skills/z/SKILL.md"], issue.Related);
        Assert.Equal(2, issue.Line);
        Assert.Equal("name", issue.Field);
    }

    [Fact]
    public void Comparison_is_ordinal()
    {
        var self = new NamedSkill("skills/a/SKILL.md", "abc", 2);
        Assert.Null(NameUniquenessRules.Check(self, [self, new NamedSkill("skills/b/SKILL.md", "ABC", 2)]));
    }
}
