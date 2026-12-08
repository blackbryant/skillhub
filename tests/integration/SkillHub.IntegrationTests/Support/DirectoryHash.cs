using System.Security.Cryptography;

namespace SkillHub.IntegrationTests.Support;

/// <summary>002 T003：資料夾所有檔案（遞迴、含隱藏資料夾）的相對路徑＋sha256，供轉換前後比對（SC-003）。</summary>
public static class DirectoryHash
{
    /// <summary>相對路徑（<c>/</c> 分隔、序數排序）→ sha256（小寫 hex）。空資料夾以「路徑/」記錄；資料夾不存在時回傳空清單。</summary>
    public static IReadOnlyList<string> Of(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var entries = new List<string>();
        foreach (var path in Directory.EnumerateFileSystemEntries(directory, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            var relative = Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');
            if (Directory.Exists(path))
            {
                if (!Directory.EnumerateFileSystemEntries(path).Any())
                {
                    entries.Add(relative + "/");
                }

                continue;
            }

            entries.Add($"{relative}  {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant()}");
        }

        entries.Sort(StringComparer.Ordinal);
        return entries;
    }

    /// <summary>只列出相對路徑（序數排序）。</summary>
    public static IReadOnlyList<string> Files(string directory) =>
        Of(directory).Where(e => !e.EndsWith('/')).Select(e => e[..e.IndexOf("  ", StringComparison.Ordinal)]).ToList();
}
