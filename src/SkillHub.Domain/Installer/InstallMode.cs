using SkillHub.Domain.Model;

namespace SkillHub.Domain.Installer;

/// <summary>安裝方式（FR-005）：原生 Skill 目錄，或只把區塊合併進 <c>AGENTS.md</c>（只有 codex）。</summary>
public enum InstallMode
{
    Native,
    AgentsMd,
}

public static class InstallModes
{
    public static string ToValue(this InstallMode mode) => mode switch
    {
        InstallMode.Native => "native",
        InstallMode.AgentsMd => "agents-md",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static bool TryParse(string? value, out InstallMode mode)
    {
        switch (value)
        {
            case "native": mode = InstallMode.Native; return true;
            case "agents-md": mode = InstallMode.AgentsMd; return true;
            default: mode = default; return false;
        }
    }

    /// <summary>codex 原生與 antigravity 共用 <c>.agents/skills/&lt;name&gt;/</c>（FR-005a）。</summary>
    public static bool UsesSharedAgentsFolder(CliTarget cli, InstallMode mode) =>
        mode == InstallMode.Native && cli is CliTarget.Codex or CliTarget.Antigravity;
}
