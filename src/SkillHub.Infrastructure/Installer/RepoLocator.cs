using SkillHub.Application.Installer.Ports;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// contracts/cli-installer.md §2 步驟 2：從目前目錄往上找 <c>.git</c>（資料夾，或 worktree／submodule 的 <c>gitdir:</c> 檔案）。
/// </summary>
public sealed class RepoLocator : IRepoLocator
{
    public RepoLocation? Locate(string startDirectory)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(startDirectory)); dir is not null; dir = dir.Parent)
        {
            var dotGit = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(dotGit))
            {
                return new RepoLocation(dir.FullName, dotGit);
            }

            if (File.Exists(dotGit))
            {
                var gitDir = ReadGitDirFile(dotGit, dir.FullName);
                return gitDir is null ? null : new RepoLocation(dir.FullName, gitDir);
            }
        }

        return null;
    }

    /// <summary><c>gitdir: &lt;path&gt;</c>，相對路徑以 repo 根目錄為基準。格式不對或指向不存在的資料夾回傳 null。</summary>
    internal static string? ReadGitDirFile(string dotGitFile, string root)
    {
        string text;
        try
        {
            text = File.ReadAllText(dotGitFile).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        const string Prefix = "gitdir:";
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var value = text[Prefix.Length..].Trim();
        if (value.Length == 0)
        {
            return null;
        }

        var full = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(root, value));
        return Directory.Exists(full) ? full : null;
    }
}
