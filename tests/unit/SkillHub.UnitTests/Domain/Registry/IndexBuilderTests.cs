using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Index;
using SkillHub.UnitTests.TestSupport;
using static SkillHub.UnitTests.TestSupport.IndexSamples;

namespace SkillHub.UnitTests.Domain.Registry;

// T065：排序、prerelease、代表版本三段規則（QA 提醒 2）、stale 邊界、全部下架、網址編碼
public class IndexBuilderTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 4);

    private static RegistryIndex Build(DeprecationLedger? ledger = null, DateOnly? asOf = null, params ReleaseRecord[] records) =>
        IndexBuilder.Build(records, ledger ?? DeprecationLedger.Empty, asOf ?? AsOf, UrlBase);

    [Fact]
    public void Empty_registry_has_no_skills()
    {
        var index = Build();
        Assert.Empty(index.Skills);
        Assert.Equal(AsOf, index.AsOf);
    }

    [Fact]
    public void Skills_are_sorted_by_ordinal_name()
    {
        var index = Build(null, null, Record("pr-check", "1.0.0"), Record("log-redact", "1.0.0"), Record("api-doc", "1.0.0"));
        Assert.Equal(["api-doc", "log-redact", "pr-check"], index.Skills.Select(s => s.Name));
    }

    [Fact]
    public void Versions_are_sorted_by_semver_not_publish_time()
    {
        var index = Build(null, null,
            Record("pr-check", "1.3.0", "2026-11-01T00:00:00Z"),
            Record("pr-check", "1.2.5", "2026-12-01T00:00:00Z"),
            Record("pr-check", "1.3.0-beta.1", "2026-10-01T00:00:00Z"));
        var skill = Assert.Single(index.Skills);
        Assert.Equal(["1.2.5", "1.3.0-beta.1", "1.3.0"], skill.Versions.Select(v => v.Version.ToString()));
        Assert.Equal([false, true, false], skill.Versions.Select(v => v.Prerelease));
        Assert.Equal(DeterministicJson.ParseUtc("2026-12-01T00:00:00Z"), skill.LastPublishedAt);
    }

    [Fact]
    public void Representative_is_highest_active_stable()
    {
        var index = Build(null, null,
            Record("pr-check", "1.2.0", description: "舊說明"),
            Record("pr-check", "1.3.0", description: "新說明", owner: "@example-org/dev-team-b"),
            Record("pr-check", "2.0.0-rc.1", description: "預發布說明"));
        var skill = Assert.Single(index.Skills);
        Assert.Equal("新說明", skill.Description);
        Assert.Equal("@example-org/dev-team-b", skill.Owner);
    }

    [Fact]
    public void Representative_skips_deprecated_stable()
    {
        var index = Build(Ledger(Deprecated("pr-check", "1.3.0")), null,
            Record("pr-check", "1.2.0", description: "1.2.0 說明"),
            Record("pr-check", "1.3.0", description: "1.3.0 說明"));
        Assert.Equal("1.2.0 說明", Assert.Single(index.Skills).Description);
    }

    [Fact]
    public void Representative_is_prerelease_when_only_prereleases_exist()
    {
        var index = Build(null, null, Record("new-skill", "0.1.0-beta.1", description: "只有預發布版"));
        var skill = Assert.Single(index.Skills);
        Assert.Equal("只有預發布版", skill.Description);
        Assert.True(Assert.Single(skill.Versions).Prerelease);
    }

    [Fact]
    public void Representative_is_highest_version_when_all_deprecated()
    {
        var index = Build(Ledger(Deprecated("pr-check", "1.2.0"), Deprecated("pr-check", "1.3.0")), null,
            Record("pr-check", "1.2.0", description: "1.2.0 說明"),
            Record("pr-check", "1.3.0", description: "1.3.0 說明"));
        var skill = Assert.Single(index.Skills);
        Assert.Equal("1.3.0 說明", skill.Description);
        Assert.True(skill.AllDeprecated);
        Assert.False(skill.Stale);
    }

    [Theory]
    [InlineData(180, false)]
    [InlineData(181, true)]
    public void Stale_boundary(int days, bool stale)
    {
        var published = new DateOnly(2026, 6, 1);
        var index = Build(null, published.AddDays(days), Record("pr-check", "1.0.0", "2026-06-01T23:59:59Z"));
        Assert.Equal(stale, Assert.Single(index.Skills).Stale);
    }

    [Fact]
    public void Deprecated_versions_do_not_count_for_stale()
    {
        var index = Build(Ledger(Deprecated("pr-check", "1.3.0")), new DateOnly(2026, 12, 4),
            Record("pr-check", "1.2.0", "2026-01-01T00:00:00Z"),
            Record("pr-check", "1.3.0", "2026-12-01T00:00:00Z"));
        var skill = Assert.Single(index.Skills);
        Assert.True(skill.Stale);
        Assert.False(skill.AllDeprecated);
    }

    [Fact]
    public void Deprecation_is_attached_to_version()
    {
        var index = Build(Ledger(Deprecated("pr-check", "1.3.0", reason: "請改用 1.3.1")), null, Record("pr-check", "1.2.0"), Record("pr-check", "1.3.0"));
        var versions = Assert.Single(index.Skills).Versions;
        Assert.Null(versions[0].Deprecation);
        Assert.Equal("請改用 1.3.1", versions[1].Deprecation!.Reason);
    }

    [Fact]
    public void Package_url_encodes_at_sign()
    {
        var index = Build(null, null, Record("pr-check", "1.3.0"));
        var package = Assert.Single(index.Skills).Versions[0].Packages[0];
        Assert.Equal("https://github.com/example-org/skillhub/releases/download/pr-check%401.3.0/pr-check-1.3.0-antigravity.zip", package.Url);
    }

    [Fact]
    public void Packages_are_sorted_by_cli()
    {
        var index = Build(null, null, Record("pr-check", "1.3.0"));
        Assert.Equal(["antigravity", "claude", "codex"], Assert.Single(index.Skills).Versions[0].Packages.Select(p => p.Cli.ToString().ToLowerInvariant()));
    }

    [Fact]
    public void Built_index_passes_invariants() =>
        Assert.Empty(IndexInvariants.Check(Build(Ledger(Deprecated("pr-check", "1.3.0")), null,
            Record("pr-check", "1.2.0"), Record("pr-check", "1.3.0"), Record("log-redact", "0.1.0-beta.1"))));
}
