using SkillHub.Domain;

namespace SkillHub.Cli;

/// <summary>001／002／004 contracts/error-codes.md 結束碼。1–9 屬於 004 安裝器。</summary>
public static class ExitCodes
{
    public const int Passed = 0;

    // 004 contracts/error-codes.md §3
    public const int NotFound = 1;
    public const int Unsupported = 2;
    public const int Integrity = 3;
    public const int SourceNotAllowed = 4;
    public const int Conflict = 5;
    public const int Network = 6;
    public const int StateNotAllowed = 7;
    public const int ProjectStateInvalid = 8;
    public const int WriteFailed = 9;

    public const int ValidationFailed = 10;

    /// <summary>002：至少一份 Skill 轉換失敗（含輸出路徑被拒絕）。</summary>
    public const int ConversionFailed = 20;

    public const int UsageError = 64;
    public const int InternalError = 70;

    /// <summary>004 多錯誤時的優先順序（高 → 低）：70 ＞ 4 ＞ 3 ＞ 9 ＞ 8 ＞ 5 ＞ 7 ＞ 2 ＞ 1 ＞ 6。</summary>
    public static IReadOnlyList<int> InstallerPriority { get; } = [InternalError, SourceNotAllowed, Integrity, WriteFailed, ProjectStateInvalid, Conflict, StateNotAllowed, Unsupported, NotFound, Network];

    private static readonly Dictionary<string, int> InstallerCodes = new(StringComparer.Ordinal)
    {
        [ErrorCodes.InstallSkillOrVersionNotFound] = NotFound,
        [ErrorCodes.InstallVersionDeprecated] = NotFound,
        [ErrorCodes.InstallCliUnsupported] = Unsupported,
        [ErrorCodes.InstallIntegrityFailed] = Integrity,
        [ErrorCodes.InstallIndexInvalid] = Integrity,
        [ErrorCodes.InstallSourceNotAllowed] = SourceNotAllowed,
        [ErrorCodes.InstallFileConflict] = Conflict,
        [ErrorCodes.InstallCodexModeConflict] = Conflict,
        [ErrorCodes.InstallFilesModified] = Conflict,
        [ErrorCodes.InstallNetworkFailed] = Network,
        [ErrorCodes.InstallOtherVersionInstalled] = StateNotAllowed,
        [ErrorCodes.InstallSharedVersionMismatch] = StateNotAllowed,
        [ErrorCodes.InstallNotInstalled] = StateNotAllowed,
        [ErrorCodes.InstallNoUpgradeForDeprecated] = StateNotAllowed,
        [ErrorCodes.InstallNotGitRepo] = ProjectStateInvalid,
        [ErrorCodes.InstallLockFileInvalid] = ProjectStateInvalid,
        [ErrorCodes.InstallAgentsMdInvalid] = ProjectStateInvalid,
        [ErrorCodes.InstallWriteLockTimeout] = WriteFailed,
        [ErrorCodes.InstallWriteFailed] = WriteFailed,
        [ErrorCodes.InternalError] = InternalError,
    };

    /// <summary>004 錯誤碼對應的結束碼；不是 004 的碼回傳 null。</summary>
    public static int? ForInstallerCode(string code) => InstallerCodes.TryGetValue(code, out var exit) ? exit : null;

    /// <summary>依 <see cref="InstallerPriority"/> 選出一個結束碼；沒有任何失敗時回傳 0。</summary>
    public static int Select(IEnumerable<int> exitCodes)
    {
        var set = exitCodes.Where(c => c != Passed).ToHashSet();
        if (set.Count == 0)
        {
            return Passed;
        }

        foreach (var candidate in InstallerPriority)
        {
            if (set.Contains(candidate))
            {
                return candidate;
            }
        }

        return set.Max();
    }

    /// <summary>以錯誤碼清單選出結束碼（<see cref="Select(IEnumerable{int})"/>）。</summary>
    public static int SelectForCodes(IEnumerable<string> codes) =>
        Select(codes.Select(ForInstallerCode).Where(c => c is not null).Select(c => c!.Value));
}
