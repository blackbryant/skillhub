using System.Diagnostics;
using System.Text;

namespace SkillHub.Registry.IntegrationTests.Support;

/// <summary>暫存 git repo（main 分支、固定作者與時間），測試結束時刪除。只供測試使用。</summary>
public sealed class TempGitRepo : IDisposable
{
    private int _tick;

    public TempGitRepo()
    {
        Root = Path.Combine(Path.GetTempPath(), "skillhub-registry-it-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "SkillHub Test");
        Git("config", "user.email", "test@example.invalid");
        Git("config", "core.autocrlf", "false");
        Git("config", "commit.gpgsign", "false");
    }

    public string Root { get; }

    public string Path_(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public TempGitRepo Write(string relative, string content) => WriteBytes(relative, new UTF8Encoding(false).GetBytes(content));

    public TempGitRepo WriteBytes(string relative, byte[] content)
    {
        var full = Path_(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
        return this;
    }

    public TempGitRepo Delete(string relative)
    {
        var full = Path_(relative);
        if (Directory.Exists(full))
        {
            Directory.Delete(full, recursive: true);
        }
        else
        {
            File.Delete(full);
        }

        return this;
    }

    public TempGitRepo Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path_(to))!);
        File.Move(Path_(from), Path_(to));
        return this;
    }

    /// <summary>加入所有變更並 commit，回傳 commit SHA。</summary>
    public string Commit(string message = "change")
    {
        Git("add", "-A");
        var date = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(_tick++).ToString("yyyy-MM-ddTHH:mm:ssZ");
        Git(new Dictionary<string, string> { ["GIT_AUTHOR_DATE"] = date, ["GIT_COMMITTER_DATE"] = date }, "commit", "-q", "--allow-empty", "-m", message);
        return Git("rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] args) => Git(new Dictionary<string, string>(), args);

    private string Git(IDictionary<string, string> env, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        foreach (var (k, v) in env)
        {
            psi.Environment[k] = v;
        }

        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} 失敗：{stderr}");
        }

        return stdout.Result;
    }

    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(f, FileAttributes.Normal);
            }

            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // 暫存資料夾清不掉不影響測試結果
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
