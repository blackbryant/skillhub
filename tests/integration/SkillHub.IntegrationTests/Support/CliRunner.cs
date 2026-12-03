using System.Diagnostics;
using System.Text;

namespace SkillHub.IntegrationTests.Support;

public sealed record CliRun(int ExitCode, string Stdout, string Stderr, TimeSpan Elapsed);

/// <summary>以子程序執行 skillhub.dll，取得結束碼與 stdout／stderr。</summary>
public static class CliRunner
{
    public static string BaseDirectory => AppContext.BaseDirectory;

    public static string Fixture(string relative) => Path.Combine(BaseDirectory, "Fixtures", relative);

    public static CliRun RunIn(string workingDirectory, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add(Path.Combine(BaseDirectory, "skillhub.dll"));
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment.Remove("NO_COLOR");

        var stopwatch = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("skillhub 執行超過 60 秒");
        }

        stopwatch.Stop();
        return new CliRun(process.ExitCode, stdout.Result, stderr.Result, stopwatch.Elapsed);
    }

    public static CliRun Run(params string[] args) => RunIn(BaseDirectory, args);
}
