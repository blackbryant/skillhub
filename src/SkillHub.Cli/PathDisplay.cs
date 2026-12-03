namespace SkillHub.Cli;

/// <summary>顯示用路徑：相對於工作目錄、分隔符號為 /；不在工作目錄下時輸出完整路徑。</summary>
public static class PathDisplay
{
    public static string ToDisplay(string fullPath, string workingDirectory)
    {
        var relative = Path.GetRelativePath(workingDirectory, fullPath);
        var display = relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? fullPath
            : relative;
        return display.Replace('\\', '/');
    }
}
