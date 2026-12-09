namespace SkillHub.Cli;

/// <summary>contracts/error-codes.md 結束碼。1–6 保留給 F04 安裝器。</summary>
public static class ExitCodes
{
    public const int Passed = 0;
    public const int ValidationFailed = 10;

    /// <summary>002：至少一份 Skill 轉換失敗（含輸出路徑被拒絕）。</summary>
    public const int ConversionFailed = 20;

    public const int UsageError = 64;
    public const int InternalError = 70;
}
