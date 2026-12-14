using System.Security.Cryptography;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// T003（SC-002、SC-003 共用）：repo 中（不含 <c>.git/</c>）所有檔案的相對路徑＋sha256，以及所有資料夾。
/// 前後兩份相同＝專案沒有任何變動。
/// </summary>
public sealed record RepoSnapshot(IReadOnlyDictionary<string, string> Files, IReadOnlyList<string> Directories)
{
    public static RepoSnapshot Take(string root)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var directories = new List<string>();
        foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, entry).Replace('\\', '/');
            if (relative == ".git" || relative.StartsWith(".git/", StringComparison.Ordinal))
            {
                continue;
            }

            if (Directory.Exists(entry))
            {
                directories.Add(relative);
            }
            else
            {
                files[relative] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry))).ToLowerInvariant();
            }
        }

        directories.Sort(StringComparer.Ordinal);
        return new RepoSnapshot(files, directories);
    }

    public void AssertSameAs(RepoSnapshot other)
    {
        Assert.Equal(other.Directories, Directories);
        Assert.Equal(other.Files.Keys, Files.Keys);
        foreach (var (path, hash) in other.Files)
        {
            Assert.True(Files[path] == hash, $"{path} 的內容不同");
        }
    }

    /// <summary>Git 資料夾的 <c>skillhub/</c> 中沒有殘留 <c>tx-*</c>。</summary>
    public static void AssertNoTransactions(string gitDir)
    {
        var area = Path.Combine(gitDir, "skillhub");
        var leftovers = Directory.Exists(area) ? Directory.GetDirectories(area, "tx-*") : [];
        Assert.Empty(leftovers);
    }
}
