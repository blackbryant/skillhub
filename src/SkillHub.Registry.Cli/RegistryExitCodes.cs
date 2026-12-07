namespace SkillHub.Registry.Cli;

/// <summary>contracts/error-codes.md「結束碼（skillhub-registry）」。</summary>
public static class RegistryExitCodes
{
    public const int Success = 0;
    public const int GateFailed = 30;
    public const int PublishFailed = 31;
    public const int IndexConflict = 32;
    public const int CoverageFailed = 33;
    public const int UsageError = 64;
    public const int InternalError = 70;
    public const int ExternalUnavailable = 75;
}
