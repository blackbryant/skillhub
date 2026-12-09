using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// T018：US1 — 合法格式通過並讀出描述資訊
public class SkillFormatRulesValidTests
{
    [Fact]
    public void Valid_required_fields_produce_metadata()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter);

        Assert.True(result.Passed, TestDocs.Describe(result));
        var skill = result.Skill!;
        Assert.Equal("pr-check", skill.Name);
        Assert.Equal("1.2.0", skill.Version);
        Assert.Equal("提交 PR 前執行檢查", skill.Description);
        Assert.Equal("@example-org/dev-team-a", skill.Owner);
        Assert.Equal(new[] { CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity }, skill.Targets);
        Assert.Empty(skill.MinCli);
        Assert.Empty(skill.Scripts);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Only_declared_targets_are_listed()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("[claude, codex, antigravity]", "[claude, antigravity]"));

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Equal(new[] { CliTarget.Claude, CliTarget.Antigravity }, result.Skill!.Targets);
    }

    [Fact]
    public void Optional_min_cli_and_scripts_are_read()
    {
        var fs = new FakeFileSystem()
            .WithDirectory("/skills/demo/scripts")
            .WithFile("/skills/demo/scripts/check.ps1")
            .WithDirectory("/skills/demo/scripts/sub")
            .WithFile("/skills/demo/scripts/sub/b.sh");
        var yaml = TestDocs.ValidFrontmatter +
                   "min_cli: { claude: \"2.0\", antigravity: 0.10.1 }\n" +
                   "scripts: [scripts/check.ps1, 'scripts\\sub\\b.sh']\n";

        var result = TestDocs.Validate(yaml, fs: fs);

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Equal(
            new[] { new KeyValuePair<CliTarget, string>(CliTarget.Claude, "2.0"), new KeyValuePair<CliTarget, string>(CliTarget.Antigravity, "0.10.1") },
            result.Skill!.MinCli);
        Assert.Equal(new[] { "scripts/check.ps1", "scripts/sub/b.sh" }, result.Skill.Scripts);
    }

    [Fact]
    public void Empty_scripts_list_means_no_scripts()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + "scripts: []\n");

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Empty(result.Skill!.Scripts);
    }

    [Theory]
    [InlineData("1.3.0-beta.1")]
    [InlineData("1.2.0+build.1")]
    [InlineData("0.0.1")]
    [InlineData("10.20.30-rc.1+sha.5114f85")]
    public void Prerelease_and_build_versions_are_accepted(string version)
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("1.2.0", version));

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Equal(version, result.Skill!.Version);
    }

    [Fact]
    public void Description_is_trimmed_only_for_validation_not_rewritten()
    {
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter.Replace("description: 提交 PR 前執行檢查", "description: \"  前後有空白  \""));

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Equal("  前後有空白  ", result.Skill!.Description);
    }
}
