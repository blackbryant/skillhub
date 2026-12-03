namespace SkillHub.Domain.Rules;

/// <summary>判斷路徑是否在某個資料夾底下（F01 腳本檢查與 006 目錄共用）。</summary>
public static class PathContainment
{
    /// <summary><paramref name="path"/> 是否在 <paramref name="root"/> 底下（不含 root 本身）。/ 與 \ 視為相同；Linux 分大小寫，其他平台不分。</summary>
    public static bool IsUnder(string path, string root)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var p = path.Replace('\\', '/');
        var r = root.Replace('\\', '/').TrimEnd('/') + "/";
        return p.StartsWith(r, comparison);
    }
}
