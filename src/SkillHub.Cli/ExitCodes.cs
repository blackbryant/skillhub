namespace SkillHub.Cli;

/// <summary>contracts/error-codes.md 結束碼。1–6 保留給 F04 安裝器。</summary>
public static class ExitCodes
{
    public const int Passed = 0;
    public const int ValidationFailed = 10;
    public const int UsageError = 64;
    public const int InternalError = 70;
}
