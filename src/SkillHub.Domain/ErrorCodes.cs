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

    /// <summary>檔案層級欄位標示（spec Edge Cases，全形括號）。</summary>
    public const string FileField = "（檔案）";
    public const string FrontmatterField = "（描述資訊）";
    public const string BodyField = "（指令內容）";
}
