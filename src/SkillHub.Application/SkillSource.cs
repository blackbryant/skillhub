namespace SkillHub.Application;

/// <summary>一份要驗證的 Skill 來源檔。</summary>
/// <param name="Path">SKILL.md 的完整路徑。</param>
/// <param name="SkillDirectory">SKILL.md 所在資料夾，也就是腳本路徑的根目錄。</param>
public sealed record SkillSource(string Path, string SkillDirectory)
{
    public static SkillSource ForFile(string fullPath) =>
        new(fullPath, System.IO.Path.GetDirectoryName(fullPath) ?? fullPath);
}
