using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Domain.Installer;

public enum VersionSelectionKind
{
    Selected,
    UpToDate,
    Failed,
}

/// <param name="Versions">index 中該 Skill 的全部版本。</param>
/// <param name="UnitClis">選版單位的 CLI：獨立單位 1 個；成對單位為 codex（原生）＋antigravity（QA F2）。</param>
/// <param name="IsUpdate">update（規則 8–14）；否則 install（規則 1–7）。</param>
/// <param name="Current">update：目前安裝的版本。</param>
/// <param name="Requested">使用者指定的版本（<c>name@version</c>）。</param>
/// <param name="AllowMajor"><c>update --major</c>。</param>
/// <param name="MustEqual">只處理 codex（原生）／antigravity 其中一個而另一個已安裝時，另一個的版本（規則 15）。</param>
public sealed record VersionSelectionRequest(
    IReadOnlyList<CatalogVersion> Versions,
    IReadOnlyList<CliTarget> UnitClis,
    bool IsUpdate = false,
    SemVersion? Current = null,
    SemVersion? Requested = null,
    bool AllowMajor = false,
    SemVersion? MustEqual = null);

public sealed record VersionSelection(VersionSelectionKind Kind, CatalogVersion? Version, InstallerIssue? Error, IReadOnlyList<InstallerIssue> Warnings)
{
    public static VersionSelection Fail(string code, string message, string? suggestion = null) =>
        new(VersionSelectionKind.Failed, null, new InstallerIssue(code, message, suggestion), []);
}

/// <summary>
/// data-model §4 版本選擇決策表（research R12）。純函式；每個選版單位呼叫一次，各自成功或失敗（FR-010）。
/// 規則 6／15 的界線（QA N1）：先確認單位中每個 CLI 都至少有一個版本支援（否則 SH-E002），再取成對交集（沒有共同版本 → SH-E009）。
/// </summary>
public static class VersionSelector
{
    public static VersionSelection Select(string skillName, VersionSelectionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var unit = request.UnitClis;
        var unitLabel = string.Join("、", unit.Select(c => c.ToValue()));

        if (request.Requested is not null)
        {
            return CheckMustEqual(skillName, request, SelectRequested(skillName, request, unitLabel));
        }

        // 規則 6：整份 Skill 沒有任何版本支援這個 CLI
        foreach (var cli in unit)
        {
            if (!request.Versions.Any(v => v.Supports(cli)))
            {
                return VersionSelection.Fail(
                    ErrorCodes.InstallCliUnsupported,
                    $"{skillName} 沒有任何版本支援 {cli.ToValue()}（支援：{SupportedByAny(request.Versions)}）");
            }
        }

        var candidates = request.Versions.Where(v => unit.All(v.Supports)).ToList();
        if (candidates.Count == 0)
        {
            // 規則 15：成對單位沒有兩者都支援的版本
            return VersionSelection.Fail(
                ErrorCodes.InstallSharedVersionMismatch,
                $"{skillName} 沒有同時支援 {unitLabel} 的版本；codex 與 antigravity 共用 .agents/skills/{skillName}/，必須同版本");
        }

        var result = request.IsUpdate ? SelectForUpdate(skillName, request, candidates, unitLabel) : SelectForInstall(skillName, candidates);
        return CheckMustEqual(skillName, request, result);
    }

    private static VersionSelection SelectRequested(string skillName, VersionSelectionRequest request, string unitLabel)
    {
        var requested = request.Requested!;
        var version = request.Versions.FirstOrDefault(v => v.Version.CompareTo(requested) == 0);
        if (version is null)
        {
            return VersionSelection.Fail(ErrorCodes.InstallSkillOrVersionNotFound, $"{skillName} 沒有 {requested} 版");
        }

        if (version.Deprecated)
        {
            var reason = version.Deprecation?.Reason ?? "（未提供原因）";
            return VersionSelection.Fail(ErrorCodes.InstallVersionDeprecated, $"{skillName} {requested} 已下架：{reason}");
        }

        var unsupported = request.UnitClis.Where(c => !version.Supports(c)).ToList();
        if (unsupported.Count > 0)
        {
            return VersionSelection.Fail(
                ErrorCodes.InstallCliUnsupported,
                $"{skillName} {requested} 不支援 {string.Join("、", unsupported.Select(c => c.ToValue()))}（支援：{string.Join("、", version.Targets.Select(t => t.ToValue()))}）");
        }

        return new VersionSelection(VersionSelectionKind.Selected, version, null, []);
    }

    private static VersionSelection SelectForInstall(string skillName, List<CatalogVersion> candidates)
    {
        var best = candidates.Where(v => v.IsGa).MaxBy(v => v.Version, VersionComparer.Instance);
        if (best is not null)
        {
            return new VersionSelection(VersionSelectionKind.Selected, best, null, []);
        }

        // 規則 7：只有預發布或已下架
        var pre = candidates.Where(v => !v.Deprecated && v.Version.IsPreRelease).MaxBy(v => v.Version, VersionComparer.Instance);
        var hint = pre is null ? "" : $"（有預發布 {pre.Version}）";
        var suggestion = pre is null ? "用 skillhub search 確認可用版本" : $"指定版本 {skillName}@{pre.Version}";
        return VersionSelection.Fail(ErrorCodes.InstallSkillOrVersionNotFound, $"{skillName} 沒有可安裝的正式版本{hint}", suggestion);
    }

    private static VersionSelection SelectForUpdate(string skillName, VersionSelectionRequest request, List<CatalogVersion> candidates, string unitLabel)
    {
        var current = request.Current ?? throw new ArgumentException("update 必須提供目前版本", nameof(request));
        var warnings = new List<InstallerIssue>();
        var currentEntry = request.Versions.FirstOrDefault(v => v.Version.CompareTo(current) == 0);
        var currentDeprecated = currentEntry?.Deprecated == true;

        bool InRange(CatalogVersion v) => v.IsGa && v.Version.CompareTo(current) > 0 && (request.AllowMajor || v.Version.Major == current.Major);

        // 規則 14：較新的版本不支援要更新的 CLI
        var skipped = request.Versions.Where(v => InRange(v) && !request.UnitClis.All(v.Supports)).OrderBy(v => v.Version, VersionComparer.Instance).ToList();
        foreach (var v in skipped)
        {
            var missing = request.UnitClis.Where(c => !v.Supports(c)).Select(c => c.ToValue());
            warnings.Add(new InstallerIssue(ErrorCodes.InstallVersionSkippedUnsupported, $"{skillName} {v.Version} 不支援 {string.Join("、", missing)}，已略過", null));
        }

        if (currentDeprecated)
        {
            warnings.Add(new InstallerIssue(ErrorCodes.InstallInstalledVersionDeprecated, $"{skillName} {current} 已下架：{currentEntry!.Deprecation?.Reason ?? "（未提供原因）"}", null));
        }

        // 規則 12：有更高 major 的 GA、沒有 --major
        if (!request.AllowMajor)
        {
            var newMajor = candidates.Where(v => v.IsGa && v.Version.Major > current.Major).MaxBy(v => v.Version, VersionComparer.Instance);
            if (newMajor is not null)
            {
                warnings.Add(new InstallerIssue(ErrorCodes.InstallNewMajorAvailable, $"{skillName} {newMajor.Version} 是新的 major 版本，加 --major 才會升級", null));
            }
        }

        var best = candidates.Where(InRange).MaxBy(v => v.Version, VersionComparer.Instance);
        if (best is not null)
        {
            return new VersionSelection(VersionSelectionKind.Selected, best, null, warnings);
        }

        if (currentDeprecated)
        {
            // 規則 11：不降版、不說已是最新
            var range = request.AllowMajor ? "所有 major" : $"{current.Major}.x";
            return new VersionSelection(
                VersionSelectionKind.Failed,
                null,
                new InstallerIssue(ErrorCodes.InstallNoUpgradeForDeprecated, $"{skillName} {current} 已下架，{range} 沒有可升級的未下架版本", $"指定版本（{skillName}@<version>）、加 --major，或移除"),
                warnings);
        }

        return new VersionSelection(VersionSelectionKind.UpToDate, currentEntry, null, warnings);
    }

    private static VersionSelection CheckMustEqual(string skillName, VersionSelectionRequest request, VersionSelection result)
    {
        if (request.MustEqual is null || result.Kind != VersionSelectionKind.Selected || result.Version!.Version.CompareTo(request.MustEqual) == 0)
        {
            return result;
        }

        return new VersionSelection(
            VersionSelectionKind.Failed,
            null,
            new InstallerIssue(
                ErrorCodes.InstallSharedVersionMismatch,
                $"codex 與 antigravity 共用 .agents/skills/{skillName}/，必須同版本（已安裝 {request.MustEqual}，要求 {result.Version.Version}）"),
            result.Warnings);
    }

    private static string SupportedByAny(IReadOnlyList<CatalogVersion> versions)
    {
        var set = versions.SelectMany(v => v.Targets).Distinct().Order().Select(c => c.ToValue()).ToList();
        return set.Count == 0 ? "無" : string.Join("、", set);
    }

    private sealed class VersionComparer : IComparer<SemVersion>
    {
        public static readonly VersionComparer Instance = new();

        public int Compare(SemVersion? x, SemVersion? y) => x is null ? (y is null ? 0 : -1) : x.CompareTo(y);
    }
}
