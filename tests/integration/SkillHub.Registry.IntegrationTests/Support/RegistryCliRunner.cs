using System.Diagnostics;
using System.Text;
using SkillHub.Registry.Cli;

namespace SkillHub.Registry.IntegrationTests.Support;

public sealed record CliResult(int ExitCode, string Stdout, string Stderr);

/// <summary>
/// 執行 <c>skillhub-registry</c>。<see cref="RunProcessAsync"/> 以子程序執行建置好的組件（T037）；
/// 需要假套件 registry 的樣本用 <see cref="RunInProcessAsync"/>，把假 <see cref="HttpMessageHandler"/> 注入組合根
/// （正式程式不提供以環境變數改 registry 網址的後門，所以子程序無法接上假 registry）。
/// </summary>
public static class RegistryCliRunner
{
    private static readonly string Assembly = Path.Combine(AppContext.BaseDirectory, "skillhub-registry.dll");

    public static async Task<CliResult> RunProcessAsync(params string[] args)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add(Assembly);
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        return new CliResult(process.ExitCode, await stdout, await stderr);
    }

    public static async Task<CliResult> RunInProcessAsync(HttpMessageHandler handler, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var dependencies = new RegistryDependencies(() => handler, new ImmediateTimeProvider(), _ => null);
        var exit = await RegistryCliApp.RunAsync(args, stdout, stderr, dependencies: dependencies);
        return new CliResult(exit, stdout.ToString(), stderr.ToString());
    }
}

/// <summary>重試等待立即完成（測試不實際等 1s／2s／4s）。</summary>
public sealed class ImmediateTimeProvider : TimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ThreadPool.QueueUserWorkItem(_ => callback(state));
        return new NoopTimer();
    }

    private sealed class NoopTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
