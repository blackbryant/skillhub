using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Model;
using static SkillHub.UnitTests.TestSupport.Catalogs;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T014：data-model §4 決策表每一列；選版單位（QA F2）；規則 6／15 的界線（QA N1）
public class VersionSelectorTests
{
    private static readonly CliTarget[] Claude = [CliTarget.Claude];
    private static readonly CliTarget[] Codex = [CliTarget.Codex];
    private static readonly CliTarget[] Antigravity = [CliTarget.Antigravity];
    private static readonly CliTarget[] Pair = [CliTarget.Codex, CliTarget.Antigravity];

    private static VersionSelection Install(CatalogVersion[] versions, CliTarget[] unit, string? requested = null, string? mustEqual = null) =>
        VersionSelector.Select("pr-check", new VersionSelectionRequest(versions, unit, Requested: requested is null ? null : S(requested), MustEqual: mustEqual is null ? null : S(mustEqual)));

    private static VersionSelection Update(CatalogVersion[] versions, CliTarget[] unit, string current, bool major = false, string? requested = null) =>
        VersionSelector.Select("pr-check", new VersionSelectionRequest(versions, unit, IsUpdate: true, Current: S(current), Requested: requested is null ? null : S(requested), AllowMajor: major));

    private static void Selected(VersionSelection result, string version)
    {
        Assert.Equal(VersionSelectionKind.Selected, result.Kind);
        Assert.Equal(version, result.Version!.Version.ToString());
        Assert.Null(result.Error);
    }

    private static void Failed(VersionSelection result, string code)
    {
        Assert.Equal(VersionSelectionKind.Failed, result.Kind);
        Assert.Equal(code, result.Error!.Code);
    }

    // 規則 1
    [Fact]
    public void Rule1_requested_version_missing_is_e001() =>
        Failed(Install([V("1.2.0")], Claude, "9.9.9"), ErrorCodes.InstallSkillOrVersionNotFound);

    // 規則 2
    [Fact]
    public void Rule2_requested_deprecated_version_is_e007_with_reason()
    {
        var result = Install([V("1.2.0"), V("1.3.0", deprecated: true, reason: "有安全問題")], Claude, "1.3.0");

        Failed(result, ErrorCodes.InstallVersionDeprecated);
        Assert.Contains("有安全問題", result.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rule2_also_applies_to_update() =>
        Failed(Update([V("1.2.0"), V("1.3.0", deprecated: true)], Claude, "1.2.0", requested: "1.3.0"), ErrorCodes.InstallVersionDeprecated);

    // 規則 3
    [Fact]
    public void Rule3_requested_version_not_supporting_the_cli_is_e002_listing_supported()
    {
        var result = Install([V("1.2.0", [CliTarget.Claude, CliTarget.Antigravity])], Codex, "1.2.0");

        Failed(result, ErrorCodes.InstallCliUnsupported);
        Assert.Contains("claude、antigravity", result.Error!.Message, StringComparison.Ordinal);
    }

    // 規則 4
    [Theory]
    [InlineData("1.4.0-beta.1")]
    [InlineData("1.1.0")]
    public void Rule4_requested_available_version_is_selected_including_prerelease_and_downgrade(string requested) =>
        Selected(Install([V("1.1.0"), V("1.2.0"), V("1.4.0-beta.1")], Claude, requested), requested);

    [Fact]
    public void Rule4_update_can_downgrade_when_requested() =>
        Selected(Update([V("1.1.0"), V("1.2.0")], Claude, "1.2.0", requested: "1.1.0"), "1.1.0");

    // 規則 5（US1-AS3）
    [Fact]
    public void Rule5_highest_ga_is_selected_ignoring_prerelease_and_deprecated() =>
        Selected(Install([V("1.2.0"), V("1.3.0"), V("1.4.0-beta.1"), V("1.5.0", deprecated: true)], Claude), "1.3.0");

    [Fact]
    public void Rule5_compares_numerically_not_lexically() =>
        Selected(Install([V("1.9.0"), V("1.10.0")], Claude), "1.10.0");

    // 規則 6
    [Fact]
    public void Rule6_no_version_supports_the_cli_is_e002()
    {
        var result = Install([V("1.0.0", [CliTarget.Claude, CliTarget.Codex])], Antigravity);

        Failed(result, ErrorCodes.InstallCliUnsupported);
        Assert.Contains("claude、codex", result.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rule6_units_are_independent_qa_f2()
    {
        // 只支援 [claude, codex] 的 Skill 以 claude,codex,antigravity 安裝：claude、codex 成功，只有 antigravity SH-E002
        CatalogVersion[] versions = [V("1.0.0", [CliTarget.Claude, CliTarget.Codex])];

        Selected(Install(versions, Claude), "1.0.0");
        Selected(Install(versions, Codex), "1.0.0");
        Failed(Install(versions, Antigravity), ErrorCodes.InstallCliUnsupported);
    }

    // 規則 7
    [Fact]
    public void Rule7_only_prerelease_is_e001_with_hint()
    {
        var result = Install([V("1.0.0-beta.1"), V("1.0.0-beta.2")], Claude);

        Failed(result, ErrorCodes.InstallSkillOrVersionNotFound);
        Assert.Contains("1.0.0-beta.2", result.Error!.Message, StringComparison.Ordinal);
        Assert.Contains("pr-check@1.0.0-beta.2", result.Error.Suggestion, StringComparison.Ordinal);
    }

    [Fact]
    public void Rule7_only_deprecated_is_e001() =>
        Failed(Install([V("1.0.0", deprecated: true)], Claude), ErrorCodes.InstallSkillOrVersionNotFound);

    // 規則 8（US3-AS1）
    [Fact]
    public void Rule8_update_picks_highest_ga_in_same_major() =>
        Selected(Update([V("1.2.0"), V("1.3.0"), V("1.4.0"), V("1.5.0-rc.1"), V("2.0.0")], Claude, "1.2.0"), "1.4.0");

    // 規則 9（US3-AS2）
    [Fact]
    public void Rule9_up_to_date()
    {
        var result = Update([V("1.2.0"), V("1.3.0-beta.1")], Claude, "1.2.0");

        Assert.Equal(VersionSelectionKind.UpToDate, result.Kind);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Rule9_prerelease_current_is_not_downgraded_or_moved() =>
        Assert.Equal(VersionSelectionKind.UpToDate, Update([V("1.2.0"), V("1.3.0-beta.1"), V("1.3.0-beta.2")], Claude, "1.3.0-beta.1").Kind);

    [Fact]
    public void Rule9_prerelease_current_moves_to_its_ga() =>
        Selected(Update([V("1.3.0-beta.1"), V("1.3.0")], Claude, "1.3.0-beta.1"), "1.3.0");

    // 規則 10（US3-AS7）
    [Fact]
    public void Rule10_deprecated_current_upgrades_with_w003()
    {
        var result = Update([V("1.2.0", deprecated: true, reason: "壞了"), V("1.2.1")], Claude, "1.2.0");

        Selected(result, "1.2.1");
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ErrorCodes.InstallInstalledVersionDeprecated, warning.Code);
        Assert.Contains("壞了", warning.Message, StringComparison.Ordinal);
    }

    // 規則 11（US3-AS8）
    [Fact]
    public void Rule11_deprecated_current_without_upgrade_is_e013()
    {
        var result = Update([V("1.1.0"), V("1.2.0", deprecated: true), V("2.0.0")], Claude, "1.2.0");

        Failed(result, ErrorCodes.InstallNoUpgradeForDeprecated);
        Assert.Contains("--major", result.Error!.Suggestion, StringComparison.Ordinal);
        Assert.Contains(result.Warnings, w => w.Code == ErrorCodes.InstallInstalledVersionDeprecated);
        Assert.Contains(result.Warnings, w => w.Code == ErrorCodes.InstallNewMajorAvailable);
    }

    // 規則 12
    [Fact]
    public void Rule12_new_major_is_reported_with_w002()
    {
        var result = Update([V("1.2.0"), V("1.3.0"), V("2.0.0"), V("2.1.0")], Claude, "1.2.0");

        Selected(result, "1.3.0");
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ErrorCodes.InstallNewMajorAvailable, warning.Code);
        Assert.Contains("2.1.0", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rule12_up_to_date_still_reports_new_major()
    {
        var result = Update([V("1.2.0"), V("2.0.0")], Claude, "1.2.0");

        Assert.Equal(VersionSelectionKind.UpToDate, result.Kind);
        Assert.Equal(ErrorCodes.InstallNewMajorAvailable, Assert.Single(result.Warnings).Code);
    }

    // 規則 13
    [Fact]
    public void Rule13_major_picks_highest_ga_of_any_major()
    {
        var result = Update([V("1.2.0"), V("1.3.0"), V("2.1.0"), V("3.0.0-beta.1")], Claude, "1.2.0", major: true);

        Selected(result, "2.1.0");
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Rule13_major_without_newer_is_up_to_date() =>
        Assert.Equal(VersionSelectionKind.UpToDate, Update([V("1.2.0")], Claude, "1.2.0", major: true).Kind);

    [Fact]
    public void Rule13_major_with_deprecated_current_and_nothing_newer_is_e013() =>
        Failed(Update([V("1.2.0", deprecated: true)], Claude, "1.2.0", major: true), ErrorCodes.InstallNoUpgradeForDeprecated);

    // 規則 14（Edge Cases「新版本不再支援某個 CLI」）
    [Fact]
    public void Rule14_newer_version_without_the_cli_is_skipped_with_w008()
    {
        CatalogVersion[] versions = [V("1.2.0"), V("1.3.0"), V("1.4.0", [CliTarget.Claude])];

        var codex = Update(versions, Codex, "1.2.0");
        var claude = Update(versions, Claude, "1.2.0");

        Selected(codex, "1.3.0");
        var warning = Assert.Single(codex.Warnings);
        Assert.Equal(ErrorCodes.InstallVersionSkippedUnsupported, warning.Code);
        Assert.Contains("1.4.0", warning.Message, StringComparison.Ordinal);
        Selected(claude, "1.4.0");
        Assert.Empty(claude.Warnings);
    }

    [Fact]
    public void Rule14_all_newer_versions_skipped_is_up_to_date_with_w008()
    {
        var result = Update([V("1.2.0"), V("1.3.0", [CliTarget.Claude])], Codex, "1.2.0");

        Assert.Equal(VersionSelectionKind.UpToDate, result.Kind);
        Assert.Equal(ErrorCodes.InstallVersionSkippedUnsupported, Assert.Single(result.Warnings).Code);
    }

    // 規則 15
    [Fact]
    public void Rule15_pair_uses_the_intersection() =>
        Selected(Install([V("1.2.0"), V("1.3.0", [CliTarget.Codex, CliTarget.Claude])], Pair), "1.2.0");

    [Fact]
    public void Rule15_pair_without_common_version_is_e009()
    {
        // 兩個 CLI 各自都有版本支援，但沒有同一個版本兩者都支援
        var result = Install([V("1.0.0", [CliTarget.Codex]), V("1.1.0", [CliTarget.Antigravity])], Pair);

        Failed(result, ErrorCodes.InstallSharedVersionMismatch);
    }

    [Fact]
    public void Rule15_one_shared_cli_must_equal_the_installed_other() =>
        Failed(Install([V("1.2.0"), V("1.3.0")], Antigravity, mustEqual: "1.2.0"), ErrorCodes.InstallSharedVersionMismatch);

    [Fact]
    public void Rule15_requested_version_must_equal_the_installed_other() =>
        Failed(Install([V("1.2.0"), V("1.3.0")], Antigravity, requested: "1.3.0", mustEqual: "1.2.0"), ErrorCodes.InstallSharedVersionMismatch);

    [Fact]
    public void Rule15_same_version_as_installed_other_is_accepted() =>
        Selected(Install([V("1.2.0"), V("1.3.0")], Antigravity, requested: "1.2.0", mustEqual: "1.2.0"), "1.2.0");

    [Fact]
    public void Rule15_update_of_one_shared_cli_must_equal_the_other()
    {
        var result = VersionSelector.Select("pr-check", new VersionSelectionRequest([V("1.2.0"), V("1.3.0")], Codex, IsUpdate: true, Current: S("1.2.0"), MustEqual: S("1.2.0")));

        Failed(result, ErrorCodes.InstallSharedVersionMismatch);
    }

    // QA N1：規則 6 與規則 15 的界線——成對單位中某個 CLI 完全不被支援 → SH-E002，不是 SH-E009
    [Fact]
    public void N1_pair_where_one_cli_is_never_supported_is_e002_not_e009()
    {
        var result = Install([V("1.0.0", [CliTarget.Claude, CliTarget.Codex]), V("1.1.0", [CliTarget.Claude, CliTarget.Codex])], Pair);

        Failed(result, ErrorCodes.InstallCliUnsupported);
        Assert.Contains("antigravity", result.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void N1_pair_where_neither_cli_is_supported_is_e002() =>
        Failed(Install([V("1.0.0", [CliTarget.Claude])], Pair), ErrorCodes.InstallCliUnsupported);

    [Fact]
    public void N1_pair_where_both_are_supported_but_never_together_is_e009() =>
        Failed(Install([V("1.0.0", [CliTarget.Claude, CliTarget.Codex]), V("2.0.0", [CliTarget.Claude, CliTarget.Antigravity])], Pair), ErrorCodes.InstallSharedVersionMismatch);

    // QA N1：codex（--codex-mode agents-md）是獨立單位，不與 antigravity 成對——codex 不受支援時只有它自己 SH-E002
    [Fact]
    public void N1_codex_agents_md_is_an_independent_unit()
    {
        CatalogVersion[] versions = [V("1.0.0", [CliTarget.Claude, CliTarget.Antigravity])];

        // agents-md 的 codex 自成一個單位（UnitClis 只有 codex）；antigravity 另一個單位
        Failed(Install(versions, Codex), ErrorCodes.InstallCliUnsupported);
        Selected(Install(versions, Antigravity), "1.0.0");
    }

    [Fact]
    public void N1_codex_agents_md_with_antigravity_installed_at_other_version_is_not_constrained()
    {
        // agents-md 的 codex 不共用 .agents/skills/，不帶 MustEqual，版本可以不同
        Selected(Install([V("1.2.0"), V("1.3.0")], Codex), "1.3.0");
    }

    [Fact]
    public void Update_requires_current_version() =>
        Assert.Throws<ArgumentException>(() => VersionSelector.Select("pr-check", new VersionSelectionRequest([V("1.0.0")], Claude, IsUpdate: true)));
}
