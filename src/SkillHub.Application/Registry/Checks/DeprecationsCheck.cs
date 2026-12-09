using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry.Checks;

/// <summary>
/// PR 修改 <c>registry/deprecations.json</c> 時的 repository 區段檢查（contracts/registry-cli.md、registry-files.md §6，SH-E314）：
/// 格式、原因非空白、指向已發佈版本、既有紀錄不可刪除或修改。已發佈版本讀自 <c>--index</c>；讀不到（404 以外）→ SH-E312。
/// </summary>
public static class DeprecationsCheck
{
    public static async Task<CheckResult> RunAsync(IGitRepository git, string baseCommit, string headCommit, PublishedVersionsResult published, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(git);
        if (published is PublishedVersionsResult.Unavailable unavailable)
        {
            return CheckResult.From(GateCheck.Deprecations, [new GateIssue(
                ErrorCodes.ExternalServiceUnavailable, DeprecationLedger.FilePath, 0,
                $"無法讀取 index.json（{unavailable.Reason}），下架紀錄檢查未完成",
                "稍後重新執行檢查")]);
        }

        var available = (PublishedVersionsResult.Available)published;
        var baseContent = await git.ReadFileAtAsync(baseCommit, DeprecationLedger.FilePath, cancellationToken).ConfigureAwait(false);
        var headContent = await git.ReadFileAtAsync(headCommit, DeprecationLedger.FilePath, cancellationToken).ConfigureAwait(false);
        return CheckResult.From(GateCheck.Deprecations, DeprecationLedger.ValidateChange(baseContent, headContent, available.HasVersion));
    }
}
