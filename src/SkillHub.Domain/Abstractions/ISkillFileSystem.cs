namespace SkillHub.Domain.Abstractions;

/// <summary>
/// 檢查腳本路徑所需的檔案系統中繼資料。只提供中繼資料查詢，
/// 沒有讀取內容或執行的方法（FR-005、research R5）。
/// 放在 Domain，因為 SkillFormatRules 需要它，而 Domain 不能參考 Application。
/// </summary>
public interface ISkillFileSystem
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>解析所有符號連結後的完整路徑。路徑不存在（含斷掉的連結）時回傳 false。</summary>
    bool TryResolveRealPath(string path, out string realPath);
}
