namespace SkillHub.Domain;

/// <summary>contracts/error-codes.md 定義的錯誤碼與警告碼。一經發佈不改號、不重用。</summary>
public static class ErrorCodes
{
    public const string FileUnreadable = "SH-E101";
    public const string NotUtf8 = "SH-E102";
    public const string FrontmatterMissing = "SH-E103";
    public const string FrontmatterSyntax = "SH-E104";
    public const string BodyEmpty = "SH-E105";
    public const string NoSkillFound = "SH-E106";
    public const string RequiredMissing = "SH-E110";
    public const string InvalidName = "SH-E111";
    public const string InvalidVersion = "SH-E112";
    public const string InvalidDescription = "SH-E113";
    public const string InvalidOwner = "SH-E114";
    public const string InvalidTargets = "SH-E115";
    public const string MinCliUndeclared = "SH-E116";
    public const string InvalidMinCliVersion = "SH-E117";
    public const string InvalidScriptPath = "SH-E118";
    public const string ScriptNotFile = "SH-E119";
    public const string InvalidType = "SH-E120";
    public const string UsageError = "SH-E190";
    public const string InternalError = "SH-E199";

    public const string UnknownField = "SH-W101";
    public const string DuplicateTarget = "SH-W102";
    public const string DuplicateScript = "SH-W103";

    // 006-web-ui（specs/006-web-ui/contracts/error-codes.md）
    public const string ScriptUnverifiedOnline = "SH-W104";
    public const string DuplicateName = "SH-W105";
    public const string SkillNotFound = "SH-E201";
    public const string ContentTooLarge = "SH-E202";
    public const string UnsupportedUpload = "SH-E203";
    public const string BadRequest = "SH-E204";
    public const string PortInUse = "SH-E206";
    public const string WebInternalError = "SH-E299";

    // 002-format-converter（specs/002-format-converter/contracts/error-codes.md）；SH-W212 保留不用
    public const string ConversionTargetUnsupported = "SH-E210";
    public const string ConversionDuplicateName = "SH-E211";
    public const string ConversionAutoExecSyntax = "SH-E212";
    public const string ConversionMarkerConflict = "SH-E213";
    public const string ConversionOutputPathRejected = "SH-E214";
    public const string ConversionWriteFailed = "SH-E215";
    public const string ConversionScriptUnreadable = "SH-E216";
    public const string ConversionClaudeSubstitution = "SH-W210";
    public const string ConversionClaudeAllowedTools = "SH-W211";
    public const string ConversionCodexScriptsNotInAgentsMd = "SH-W213";
    public const string ConversionAgentsMdTooLarge = "SH-W214";
    public const string ConversionAntigravityPreloadLimit = "SH-W215";

    // 003-registry-ci-gate（specs/003-registry-ci-gate/contracts/error-codes.md）
    public const string SecretDetected = "SH-E301";
    public const string DangerousCommand = "SH-E302";
    public const string InvalidExceptionList = "SH-E303";
    public const string LicenseNotApproved = "SH-E304";
    public const string LicenseUnknown = "SH-E305";
    public const string PackageNotFound = "SH-E306";
    public const string VersionNotExact = "SH-E307";
    public const string DuplicateSkillName = "SH-E308";
    public const string OwnerNotApproved = "SH-E309";
    public const string NotTextFile = "SH-E310";
    public const string PublishedSourceDeleted = "SH-E311";
    public const string ExternalServiceUnavailable = "SH-E312";
    public const string CheckIncomplete = "SH-E313";
    public const string InvalidDeprecation = "SH-E314";
    public const string ExceptionUsed = "SH-W301";
    public const string StaleException = "SH-W302";
    public const string VersionNotBumped = "SH-W303";
    public const string ConverterWarning = "SH-W304";
    public const string ProtectedFileChanged = "SH-W305";
    public const string TagVersionMismatch = "SH-E320";
    public const string TagSkillNotFound = "SH-E321";
    public const string TagHasBuildMetadata = "SH-E322";
    public const string TagNotOnMain = "SH-E323";
    public const string AlreadyPublished = "SH-E324";
    public const string PrePublishCheckFailed = "SH-E325";
    public const string PackagingFailed = "SH-E326";
    public const string IndexWriteConflict = "SH-E327";
    public const string IndexInvalid = "SH-E328";
    public const string CompensationFailed = "SH-E329";
    public const string RegistryUsageError = "SH-E390";
    public const string RegistryInternalError = "SH-E399";

    // 004-cli-installer（specs/004-cli-installer/contracts/error-codes.md）；SH-E020–E099、SH-W015–W099 保留給 004
    public const string InstallSkillOrVersionNotFound = "SH-E001";
    public const string InstallCliUnsupported = "SH-E002";
    public const string InstallIntegrityFailed = "SH-E003";
    public const string InstallSourceNotAllowed = "SH-E004";
    public const string InstallFileConflict = "SH-E005";
    public const string InstallNetworkFailed = "SH-E006";
    public const string InstallVersionDeprecated = "SH-E007";
    public const string InstallOtherVersionInstalled = "SH-E008";
    public const string InstallSharedVersionMismatch = "SH-E009";
    public const string InstallCodexModeConflict = "SH-E010";
    public const string InstallFilesModified = "SH-E011";
    public const string InstallNotInstalled = "SH-E012";
    public const string InstallNoUpgradeForDeprecated = "SH-E013";
    public const string InstallNotGitRepo = "SH-E014";
    public const string InstallLockFileInvalid = "SH-E015";
    public const string InstallAgentsMdInvalid = "SH-E016";
    public const string InstallIndexInvalid = "SH-E017";
    public const string InstallWriteLockTimeout = "SH-E018";
    public const string InstallWriteFailed = "SH-E019";
    public const string InstallAgentsMdOmitsScripts = "SH-W001";
    public const string InstallNewMajorAvailable = "SH-W002";
    public const string InstallInstalledVersionDeprecated = "SH-W003";
    public const string InstallUsingCachedIndex = "SH-W004";
    public const string InstallUpdatesUnavailable = "SH-W005";
    public const string InstallAuditWriteFailed = "SH-W006";
    public const string InstallProjectConfigIgnored = "SH-W007";
    public const string InstallVersionSkippedUnsupported = "SH-W008";
    public const string InstallCachedPackageCorrupt = "SH-W009";
    public const string InstallForced = "SH-W010";
    public const string InstallMinCli = "SH-W011";
    public const string InstallRecoveredInterrupted = "SH-W012";
    public const string InstallSourceNoLongerAllowed = "SH-W013";
    public const string InstallConfigInvalid = "SH-W014";

    /// <summary>檔案層級欄位標示（spec Edge Cases，全形括號）。</summary>
    public const string FileField = "（檔案）";
    public const string FrontmatterField = "（描述資訊）";
    public const string BodyField = "（指令內容）";
}
