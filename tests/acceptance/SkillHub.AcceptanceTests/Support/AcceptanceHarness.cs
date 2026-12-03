using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SkillHub.AcceptanceTests.Support;

internal sealed record CliProcessResult(
    int ExitCode,
    byte[] StdoutBytes,
    string Stdout,
    string Stderr,
    long ElapsedMs);

internal static class AcceptanceCli
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static string RepoRoot { get; } = FindRepoRoot();

    public static string CliDllPath => ResolveCliDllPath();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SkillHub.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException($"找不到 SkillHub.sln（起點：{AppContext.BaseDirectory}）");
    }

    private static string ResolveCliDllPath()
    {
        var config = AppContext.BaseDirectory.Contains(
            $"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}",
            StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";

        var primary = Path.Combine(RepoRoot, "src", "SkillHub.Cli", "bin", config, "net8.0", "skillhub.dll");
        if (File.Exists(primary))
        {
            return primary;
        }

        var fallbackConfig = config == "Release" ? "Debug" : "Release";
        var fallback = Path.Combine(RepoRoot, "src", "SkillHub.Cli", "bin", fallbackConfig, "net8.0", "skillhub.dll");
        if (File.Exists(fallback))
        {
            return fallback;
        }

        throw new FileNotFoundException($"找不到建置後的 skillhub.dll：{primary}");
    }

    public static async Task<CliProcessResult> RunAsync(string workingDirectory, params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
        };

        psi.ArgumentList.Add(CliDllPath);
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        var sw = Stopwatch.StartNew();
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("無法啟動 dotnet skillhub.dll");

        using var stdoutMem = new MemoryStream();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var stdoutTask = process.StandardOutput.BaseStream.CopyToAsync(stdoutMem, cts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);

        try
        {
            await process.WaitForExitAsync(cts.Token);
            await Task.WhenAll(stdoutTask, stderrTask);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // best effort
            }

            throw new TimeoutException($"skillhub.dll 執行逾時（參數：{string.Join(' ', args)}）");
        }

        sw.Stop();

        var stdoutBytes = stdoutMem.ToArray();
        var stdout = Utf8NoBom.GetString(stdoutBytes);
        return new CliProcessResult(process.ExitCode, stdoutBytes, stdout, await stderrTask, sw.ElapsedMilliseconds);
    }

    public static JsonDocument ParseJson(CliProcessResult result)
    {
        Assert.False(string.IsNullOrWhiteSpace(result.Stdout), $"stdout 為空；stderr={result.Stderr}");
        return JsonDocument.Parse(result.Stdout);
    }
}

internal sealed class TempAcceptanceWorkspace : IDisposable
{
    public string RootPath { get; }

    public TempAcceptanceWorkspace()
    {
        RootPath = Path.Combine(Path.GetTempPath(), "skillhub-qa-acceptance-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(RootPath);
    }

    public string WriteSkill(string relativeSkillDir, string content, Encoding? encoding = null)
    {
        var dir = string.IsNullOrEmpty(relativeSkillDir)
            ? RootPath
            : Path.Combine(RootPath, relativeSkillDir);
        Directory.CreateDirectory(dir);
        var filePath = Path.Combine(dir, "SKILL.md");
        File.WriteAllText(filePath, content, encoding ?? new UTF8Encoding(false));
        return filePath;
    }

    public string WriteFile(string relativePath, string content, Encoding? encoding = null)
    {
        var fullPath = Path.Combine(RootPath, relativePath);
        var parent = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        File.WriteAllText(fullPath, content, encoding ?? new UTF8Encoding(false));
        return fullPath;
    }

    public string WriteBytes(string relativePath, byte[] bytes)
    {
        var fullPath = Path.Combine(RootPath, relativePath);
        var parent = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        File.WriteAllBytes(fullPath, bytes);
        return fullPath;
    }

    public string CreateDirectory(string relativePath)
    {
        var fullPath = Path.Combine(RootPath, relativePath);
        Directory.CreateDirectory(fullPath);
        return fullPath;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }
        catch
        {
            // ignore cleanup errors on temp files
        }
    }
}

internal sealed class QaSymlinkFactAttribute : FactAttribute
{
    private static readonly string? SkipReasonCache = ProbeSymlinkSupport();

    public QaSymlinkFactAttribute()
    {
        if (SkipReasonCache is not null)
        {
            Skip = SkipReasonCache;
        }
    }

    private static string? ProbeSymlinkSupport()
    {
        var probeDir = Path.Combine(Path.GetTempPath(), "skillhub-qa-symlink-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(probeDir);
            var target = Path.Combine(probeDir, "target.txt");
            var link = Path.Combine(probeDir, "link.txt");
            File.WriteAllText(target, "ok");
            File.CreateSymbolicLink(link, target);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return $"本機環境無建立符號連結權限（Windows 未啟用開發人員模式或系統管理員權限）：{ex.Message}";
        }
        finally
        {
            try
            {
                if (Directory.Exists(probeDir))
                {
                    Directory.Delete(probeDir, recursive: true);
                }
            }
            catch
            {
                // ignore
            }
        }
    }
}
