using System.Diagnostics;
using System.Text;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// T003：暫存資料夾＋<c>git init</c>；<see cref="CreateWorktree"/> 另建一個 <c>git worktree</c>（<c>.git</c> 是檔案）。測試結束時刪除。只供測試使用。
/// </summary>
public sealed class TempGitRepo : IDisposable
{
    private readonly List<string> _cleanup = [];

    public TempGitRepo(bool init = true)
    {
        Root = NewTempDirectory("skillhub-installer-it-");
        if (init)
        {
            Git(Root, "init", "-q", "-b", "main");
            Git(Root, "config", "user.name", "SkillHub Test");
            Git(Root, "config", "user.email", "test@example.invalid");
            Git(Root, "config", "core.autocrlf", "false");
            Git(Root, "config", "commit.gpgsign", "false");
        }
    }

    public string Root { get; }

    /// <summary>實際的 Git 資料夾（一般 repo 為 <c>.git</c>）。</summary>
    public string GitDir => Path.Combine(Root, ".git");

    public string Full(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public TempGitRepo Write(string relative, string content) => WriteBytes(relative, new UTF8Encoding(false).GetBytes(content));

    public TempGitRepo WriteBytes(string relative, byte[] content)
    {
        var full = Full(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
        return this;
    }

    public bool Exists(string relative) => File.Exists(Full(relative)) || Directory.Exists(Full(relative));

    public byte[] Read(string relative) => File.ReadAllBytes(Full(relative));

    public string ReadText(string relative) => File.ReadAllText(Full(relative));

    /// <summary>commit 目前內容並以 <c>git worktree add</c> 建立另一個工作目錄（<c>.git</c> 為 <c>gitdir:</c> 檔案）。</summary>
    public string CreateWorktree()
    {
        Write("README.md", "test\n");
        Git(Root, "add", "-A");
        Git(Root, "commit", "-q", "-m", "init");
        var worktree = NewTempDirectory("skillhub-installer-wt-");
        Directory.Delete(worktree);
        Git(Root, "worktree", "add", "-q", "-b", "wt", worktree);
        _cleanup.Add(worktree);
        return worktree;
    }

    public static string NewTempDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    public static string Git(string workingDirectory, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEnd();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} 失敗：{stderr}");
        }

        return stdout;
    }

    public static void DeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(f, FileAttributes.Normal);
            }

            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // 暫存資料夾清不掉不影響測試結果
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        foreach (var path in _cleanup)
        {
            DeleteDirectory(path);
        }

        DeleteDirectory(Root);
    }
}
