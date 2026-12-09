using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T007：SemVer 2.0.0 解析與 §11 優先順序（data-model SemVersion）
public class SemVersionTests
{
    [Theory]
    [InlineData("1.2.3", 1, 2, 3, "", null)]
    [InlineData("0.0.0", 0, 0, 0, "", null)]
    [InlineData("1.0.0-alpha.1", 1, 0, 0, "alpha.1", null)]
    [InlineData("1.0.0-0.3.7", 1, 0, 0, "0.3.7", null)]
    [InlineData("1.0.0+build.5", 1, 0, 0, "", "build.5")]
    [InlineData("1.0.0-rc.1+sha.abc", 1, 0, 0, "rc.1", "sha.abc")]
    public void Parses_valid_versions(string text, int major, int minor, int patch, string pre, string? build)
    {
        var v = SemVersion.TryParse(text);

        Assert.NotNull(v);
        Assert.Equal(major, v.Major);
        Assert.Equal(minor, v.Minor);
        Assert.Equal(patch, v.Patch);
        Assert.Equal(pre, string.Join('.', v.PreRelease));
        Assert.Equal(build, v.Build);
        Assert.Equal(pre.Length > 0, v.IsPreRelease);
        Assert.Equal(build is not null, v.HasBuild);
        Assert.Equal(text, v.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("01.2.3")]
    [InlineData("1.2.3-01")]
    [InlineData("v1.2.3")]
    [InlineData("1.2.3-")]
    [InlineData("１.2.3")]
    [InlineData("1.2.3 ")]
    [InlineData("99999999999.0.0")]
    public void Rejects_invalid_versions(string text) => Assert.Null(SemVersion.TryParse(text));

    [Fact]
    public void Orders_by_semver_precedence()
    {
        // semver.org §11 範例
        string[] ordered = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "1.0.1", "1.1.0", "2.0.0", "10.0.0"];
        var parsed = ordered.Select(t => SemVersion.TryParse(t)!).ToList();

        var shuffled = parsed.AsEnumerable().Reverse().OrderBy(v => v).Select(v => v.ToString());

        Assert.Equal(ordered, shuffled);
        for (var i = 1; i < parsed.Count; i++)
        {
            Assert.True(parsed[i - 1].CompareTo(parsed[i]) < 0, $"{parsed[i - 1]} < {parsed[i]}");
            Assert.True(parsed[i].CompareTo(parsed[i - 1]) > 0);
        }
    }

    [Fact]
    public void Numeric_identifiers_compare_numerically_and_sort_before_alphanumeric()
    {
        Assert.True(SemVersion.TryParse("1.0.0-2")!.CompareTo(SemVersion.TryParse("1.0.0-10")!) < 0);
        Assert.True(SemVersion.TryParse("1.0.0-999")!.CompareTo(SemVersion.TryParse("1.0.0-a")!) < 0);
    }

    [Fact]
    public void Build_metadata_does_not_affect_precedence()
    {
        var a = SemVersion.TryParse("1.2.0+build.1")!;
        var b = SemVersion.TryParse("1.2.0+build.2")!;

        Assert.Equal(0, a.CompareTo(b));
        Assert.Equal(0, a.CompareTo(SemVersion.TryParse("1.2.0")!));
    }
}
