namespace SkillHub.Domain.Rules;

/// <summary>腳本路徑的語法檢查（research R5 步驟 1–3）。實際位置與存在與否由 SkillFormatRules 透過 ISkillFileSystem 檢查。</summary>
public static class ScriptPathRules
{
    /// <summary><c>\</c> 與 <c>/</c> 視為相同，統一成 <c>/</c>。</summary>
    public static string Normalize(string raw) => raw.Replace('\\', '/');

    public static bool IsSyntaxValid(string raw, out string reason)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            reason = "腳本路徑是空的";
            return false;
        }

        var path = Normalize(raw);
        if (path.StartsWith('/') || (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':'))
        {
            reason = $"腳本「{path}」是絕對路徑";
            return false;
        }

        if (path.Split('/').Contains(".."))
        {
            reason = $"腳本「{path}」含有 ..，會指向 Skill 資料夾以外";
            return false;
        }

        reason = "";
        return true;
    }
}
