namespace SkillHub.Domain.Rules;

/// <summary>腳本檢查方式（006 research R2）。</summary>
public enum ScriptCheckMode
{
    /// <summary>F01：語法、重複、存在、是否資料夾、符號連結逃逸都檢查。</summary>
    FileSystem,

    /// <summary>線上驗證：只檢查語法（SH-E118）與重複（SH-W103），其餘改為 SH-W104。</summary>
    SyntaxOnly,
}
