using SkillHub.Domain.Model;

namespace SkillHub.Domain.Installer;

/// <summary>
/// 每個 CLI 套件允許的範圍（research R7，沿用 002 contracts/output-formats.md §1）。路徑相對 repo 根目錄、<c>/</c> 分隔。
/// </summary>
public static class ManagedScope
{
    public const string AgentsMdFile = "AGENTS.md";
    public const string LockFileName = "skillhub.lock.json";

    /// <summary>原生方式的 Skill 資料夾（以 <c>/</c> 結尾）。</summary>
    public static string SkillFolder(CliTarget cli, string skillName) => cli switch
    {
        CliTarget.Claude => $".claude/skills/{skillName}/",
        CliTarget.Codex or CliTarget.Antigravity => $".agents/skills/{skillName}/",
        _ => throw new ArgumentOutOfRangeException(nameof(cli)),
    };

    /// <summary>codex 套件中的 <c>AGENTS.md</c> 區塊檔。</summary>
    public static string AgentsMdBlockPath(string skillName) => $".skillhub/agents-md/{skillName}.md";

    /// <summary>套件項目是否在該 CLI 的允許範圍內。</summary>
    public static bool IsInScope(CliTarget cli, string skillName, string entryPath) =>
        entryPath.StartsWith(SkillFolder(cli, skillName), StringComparison.Ordinal)
        || (cli == CliTarget.Codex && entryPath == AgentsMdBlockPath(skillName));

    /// <summary>原生方式必須有的 <c>SKILL.md</c>。</summary>
    public static string SkillManifest(CliTarget cli, string skillName) => SkillFolder(cli, skillName) + "SKILL.md";

    /// <summary>Skill 資料夾中 <c>scripts/</c> 之下的檔案（SH-W001 用）。</summary>
    public static bool IsScript(CliTarget cli, string skillName, string path) =>
        path.StartsWith(SkillFolder(cli, skillName) + "scripts/", StringComparison.Ordinal);
}
