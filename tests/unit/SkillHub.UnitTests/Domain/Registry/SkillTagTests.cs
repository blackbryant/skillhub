using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T008：tag「<name>@<version>」解析；不是 Skill tag 回傳 null（略過不報錯）
public class SkillTagTests
{
    [Fact]
    public void Parses_skill_tag()
    {
        var tag = SkillTag.TryParse("pr-check@1.3.0");

        Assert.NotNull(tag);
        Assert.Equal("pr-check", tag.Name);
        Assert.Equal("1.3.0", tag.Version.ToString());
        Assert.False(tag.HasBuild);
        Assert.Equal("pr-check@1.3.0", tag.ToString());
    }

    [Fact]
    public void Parses_prerelease_tag() => Assert.True(SkillTag.TryParse("log-redact@2.0.0-rc.1")!.Version.IsPreRelease);

    [Theory]
    [InlineData("v0.2.0")]
    [InlineData("pr-check")]
    [InlineData("Pr-Check@1.0.0")]
    [InlineData("a@b@1.0.0")]
    [InlineData("pr-check@1.2")]
    [InlineData("@1.0.0")]
    [InlineData("pr-check@")]
    [InlineData("")]
    public void Returns_null_for_non_skill_tags(string text) => Assert.Null(SkillTag.TryParse(text));

    [Fact]
    public void Build_metadata_parses_but_is_flagged()
    {
        var tag = SkillTag.TryParse("pr-check@1.2.0+build.1");

        Assert.NotNull(tag);
        Assert.True(tag.HasBuild);
    }
}
