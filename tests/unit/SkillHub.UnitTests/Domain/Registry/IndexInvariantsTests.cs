using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Index;
using static SkillHub.UnitTests.TestSupport.IndexSamples;

namespace SkillHub.UnitTests.Domain.Registry;

// T066：違反任一不變條件 → 有錯誤（呼叫端回報 SH-E328）
public class IndexInvariantsTests
{
    private static RegistryIndex Valid() =>
        IndexBuilder.Build([Record("pr-check", "1.2.0"), Record("pr-check", "1.3.0"), Record("log-redact", "1.0.0")], DeprecationLedger.Empty, new DateOnly(2026, 12, 4), UrlBase);

    private static RegistryIndex WithSkill(RegistryIndex index, int at, Func<IndexSkill, IndexSkill> change) =>
        index with { Skills = index.Skills.Select((s, i) => i == at ? change(s) : s).ToList() };

    private static IndexSkill WithVersion(IndexSkill skill, int at, Func<IndexVersion, IndexVersion> change) =>
        skill with { Versions = skill.Versions.Select((v, i) => i == at ? change(v) : v).ToList() };

    [Fact]
    public void Valid_index_has_no_errors() => Assert.Empty(IndexInvariants.Check(Valid()));

    [Fact]
    public void Unsorted_skills() =>
        Assert.NotEmpty(IndexInvariants.Check(Valid() with { Skills = Valid().Skills.Reverse().ToList() }));

    [Fact]
    public void Duplicate_skill_names() =>
        Assert.NotEmpty(IndexInvariants.Check(Valid() with { Skills = [Valid().Skills[0], Valid().Skills[0]] }));

    [Fact]
    public void Unsorted_versions() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 1, s => s with { Versions = s.Versions.Reverse().ToList() })));

    [Fact]
    public void Packages_not_matching_targets() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 1, s => WithVersion(s, 0, v => v with { Packages = v.Packages.Take(2).ToList() }))));

    [Fact]
    public void All_deprecated_inconsistent() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => s with { AllDeprecated = true })));

    [Fact]
    public void Blank_deprecation_reason() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => WithVersion(s, 0, v => v with { Deprecation = new IndexDeprecation(" ", DateTimeOffset.UnixEpoch) }) with { AllDeprecated = true })));

    [Fact]
    public void Bad_sha256() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => WithVersion(s, 0, v => v with { Packages = v.Packages.Select(p => p with { Sha256 = "abc" }).ToList() }))));

    [Fact]
    public void Url_outside_github_releases() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => WithVersion(s, 0, v => v with { Packages = v.Packages.Select(p => p with { Url = "https://evil.example/x.zip" }).ToList() }))));

    [Fact]
    public void Empty_targets() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => WithVersion(s, 0, v => v with { Targets = [], Packages = [] }))));

    [Fact]
    public void Description_too_long() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => s with { Description = new string('字', 201) })));

    [Fact]
    public void Zero_size_package() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => WithVersion(s, 0, v => v with { Packages = v.Packages.Select(p => p with { Size = 0 }).ToList() }))));

    [Fact]
    public void Duplicate_targets() =>
        Assert.NotEmpty(IndexInvariants.Check(WithSkill(Valid(), 0, s => WithVersion(s, 0, v => v with { Targets = [CliTarget.Claude, CliTarget.Claude] }))));
}
