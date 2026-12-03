using SkillHub.Domain.Model;

namespace SkillHub.Application.Ports;

/// <summary>把使用者給的路徑（檔案或資料夾）轉成要驗證的 Skill 清單（contracts/cli-validate.md 路徑規則）。</summary>
public interface ISkillLocator
{
    Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken);
}

/// <summary>找到的 Skill；或找不到時，代表該路徑的一筆錯誤（SH-E101、SH-E106）。</summary>
public sealed record LocateResult(IReadOnlyList<SkillSource> Sources, string? FailedPath = null, ValidationIssue? Issue = null);
