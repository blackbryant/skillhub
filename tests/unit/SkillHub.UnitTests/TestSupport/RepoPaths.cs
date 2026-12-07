namespace SkillHub.UnitTests.TestSupport;

/// <summary>從測試輸出資料夾往上找到含 SkillHub.sln 的 repo 根目錄（讀 contracts、政策檔、workflow 用）。</summary>
public static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Combine(params string[] relative) => Path.Combine([Root, .. relative]);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SkillHub.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException($"找不到 SkillHub.sln（起點：{AppContext.BaseDirectory}）");
    }
}
