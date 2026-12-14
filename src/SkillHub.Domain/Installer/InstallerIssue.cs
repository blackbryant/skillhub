using System.Security.Cryptography;

namespace SkillHub.Domain.Installer;

/// <summary>
/// 004 的一筆錯誤或警告（contracts/error-codes.md）：碼、訊息、建議、相關檔案（相對 repo 根目錄、<c>/</c> 分隔）。
/// 訊息不得含 Token、密碼或含簽章的網址（FR-009）。
/// </summary>
public sealed record InstallerIssue(string Code, string Message, string? Suggestion, IReadOnlyList<string> Files)
{
    public InstallerIssue(string code, string message, string? suggestion = null)
        : this(code, message, suggestion ?? InstallerSuggestions.For(code), [])
    {
    }

    public bool IsError => Code.StartsWith("SH-E", StringComparison.Ordinal);

    public InstallerIssue WithFiles(IEnumerable<string> files) => this with { Files = files.ToList() };
}

/// <summary>contracts/error-codes.md 的建議範本（呼叫端沒有更具體的建議時使用）。</summary>
public static class InstallerSuggestions
{
    private static readonly Dictionary<string, string> Defaults = new(StringComparer.Ordinal)
    {
        [ErrorCodes.InstallSkillOrVersionNotFound] = "用 skillhub search 確認名稱與可用版本",
        [ErrorCodes.InstallCliUnsupported] = "改用支援的 CLI",
        [ErrorCodes.InstallIntegrityFailed] = "不要安裝這個套件，並通知 Registry 管理者",
        [ErrorCodes.InstallSourceNotAllowed] = "由使用者或組織層級設定加入 Registry（專案設定不能加入）",
        [ErrorCodes.InstallFileConflict] = "移走這些檔案，或加 --force 覆蓋",
        [ErrorCodes.InstallNetworkFailed] = "檢查網路後重新執行；已快取的版本可離線安裝",
        [ErrorCodes.InstallVersionDeprecated] = "安裝其他版本",
        [ErrorCodes.InstallOtherVersionInstalled] = "改用 skillhub update 更新到其他版本",
        [ErrorCodes.InstallSharedVersionMismatch] = "一起指定 --target codex,antigravity，或把 codex 改用 --codex-mode agents-md",
        [ErrorCodes.InstallCodexModeConflict] = "加 --force 改用新方式（舊方式的檔案或區塊會被移除）",
        [ErrorCodes.InstallFilesModified] = "備份修改後加 --force",
        [ErrorCodes.InstallNotInstalled] = "用 skillhub list 查看已安裝的 Skill",
        [ErrorCodes.InstallNoUpgradeForDeprecated] = "指定版本、加 --major 升到新 major，或移除",
        [ErrorCodes.InstallNotGitRepo] = "到專案的 repo 中執行",
        [ErrorCodes.InstallLockFileInvalid] = "從版本控制還原 lock 檔（git checkout -- skillhub.lock.json）；或刪除 lock 檔與已安裝的檔案後重新安裝",
        [ErrorCodes.InstallAgentsMdInvalid] = "手動修正或刪除不完整的區塊後重新執行",
        [ErrorCodes.InstallIndexInvalid] = "更新 SkillHub 安裝器；或通知 Registry 管理者",
        [ErrorCodes.InstallWriteLockTimeout] = "等另一個指令結束後重新執行",
        [ErrorCodes.InstallWriteFailed] = "確認寫入權限後重新執行",
        [ErrorCodes.InternalError] = "加 --verbose 重新執行並回報",
    };

    public static string? For(string code) => Defaults.TryGetValue(code, out var s) ? s : null;
}

/// <summary>小寫 16 進位 SHA-256。</summary>
public static class Sha256Hex
{
    public static string Of(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static bool IsValid(string? value) =>
        value is { Length: 64 } && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}
