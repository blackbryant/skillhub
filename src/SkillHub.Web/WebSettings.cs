namespace SkillHub.Web;

/// <summary>執行時設定。測試以設定鍵 SkillHub:SkillsRoot 覆寫 Skill 資料夾。</summary>
public sealed record WebSettings(string SkillsRoot)
{
    public const string SkillsRootKey = "SkillHub:SkillsRoot";
}
