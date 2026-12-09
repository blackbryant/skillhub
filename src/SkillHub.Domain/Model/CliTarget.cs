namespace SkillHub.Domain.Model;

/// <summary>支援的 AI CLI。YAML 中的文字值固定為小寫，區分大小寫。</summary>
public enum CliTarget
{
    Claude,
    Codex,
    Antigravity,
}

public static class CliTargets
{
    /// <summary>可用的值，依 contracts 的順序。</summary>
    public static IReadOnlyList<string> AllowedValues { get; } = ["claude", "codex", "antigravity"];

    public static bool TryParse(string? value, out CliTarget target)
    {
        switch (value)
        {
            case "claude": target = CliTarget.Claude; return true;
            case "codex": target = CliTarget.Codex; return true;
            case "antigravity": target = CliTarget.Antigravity; return true;
            default: target = default; return false;
        }
    }

    public static string ToValue(this CliTarget target) => target switch
    {
        CliTarget.Claude => "claude",
        CliTarget.Codex => "codex",
        CliTarget.Antigravity => "antigravity",
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };
}
