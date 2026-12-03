using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SkillHub.AcceptanceTests.Support;

internal sealed class RunningWebApp : IAsyncDisposable
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly Process _process;
    private readonly StringBuilder _stdout = new();
    private readonly StringBuilder _stderr = new();

    public int Port { get; }
    public Uri BaseUri { get; }
    public HttpClient Http { get; }
    public string Stdout => _stdout.ToString();
    public string Stderr => _stderr.ToString();

    private RunningWebApp(Process process, int port, StringBuilder stdout, StringBuilder stderr)
    {
        _process = process;
        Port = port;
        BaseUri = new Uri($"http://localhost:{port}/");
        _stdout = stdout;
        _stderr = stderr;
        Http = new HttpClient { BaseAddress = BaseUri, Timeout = TimeSpan.FromSeconds(15) };
    }

    public static string ResolveWebDllPath()
    {
        var config = AppContext.BaseDirectory.Contains(
            $"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}",
            StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";

        var primary = Path.Combine(AcceptanceCli.RepoRoot, "src", "SkillHub.Web", "bin", config, "net8.0", "SkillHub.Web.dll");
        if (File.Exists(primary))
        {
            return primary;
        }

        var fallbackConfig = config == "Release" ? "Debug" : "Release";
        var fallback = Path.Combine(AcceptanceCli.RepoRoot, "src", "SkillHub.Web", "bin", fallbackConfig, "net8.0", "SkillHub.Web.dll");
        if (File.Exists(fallback))
        {
            return fallback;
        }

        throw new FileNotFoundException($"找不到建置後的 SkillHub.Web.dll：{primary}");
    }

    public static int AllocateFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static async Task<RunningWebApp> StartAsync(string skillsDir, int? explicitPort = null)
    {
        var port = explicitPort ?? AllocateFreePort();
        var webDll = ResolveWebDllPath();

        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = AcceptanceCli.RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
        };
        psi.ArgumentList.Add(webDll);
        psi.ArgumentList.Add("--skills");
        psi.ArgumentList.Add(skillsDir);
        psi.ArgumentList.Add("--port");
        psi.ArgumentList.Add(port.ToString());

        var process = Process.Start(psi) ?? throw new InvalidOperationException("無法啟動 SkillHub.Web.dll");
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (stdout)
                {
                    stdout.AppendLine(e.Data);
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (stderr)
                {
                    stderr.AppendLine(e.Data);
                }
            }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var app = new RunningWebApp(process, port, stdout, stderr);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(20);

        while (DateTimeOffset.UtcNow < deadline)
        {
            if (process.HasExited)
            {
                var err = app.Stderr;
                var outText = app.Stdout;
                await app.DisposeAsync();
                throw new InvalidOperationException(
                    $"SkillHub.Web.dll 提前結束（exit={process.ExitCode}）\nstdout:\n{outText}\nstderr:\n{err}");
            }

            try
            {
                using var resp = await app.Http.GetAsync("/api/health");
                if (resp.StatusCode == HttpStatusCode.OK)
                {
                    return app;
                }
            }
            catch (HttpRequestException)
            {
                // still starting
            }

            await Task.Delay(100);
        }

        var timeoutErr = app.Stderr;
        var timeoutOut = app.Stdout;
        await app.DisposeAsync();
        throw new TimeoutException($"等待 SkillHub.Web 啟動逾時（port={port}）\nstdout:\n{timeoutOut}\nstderr:\n{timeoutErr}");
    }

    public static async Task<CliProcessResult> RunOneShotAsync(params string[] args)
    {
        var webDll = ResolveWebDllPath();
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = AcceptanceCli.RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
        };
        psi.ArgumentList.Add(webDll);
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        var sw = Stopwatch.StartNew();
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("無法啟動 SkillHub.Web.dll");
        using var stdoutMem = new MemoryStream();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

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

            throw new TimeoutException($"SkillHub.Web 單次指令執行逾時（args={string.Join(' ', args)}）");
        }

        sw.Stop();
        var bytes = stdoutMem.ToArray();
        return new CliProcessResult(process.ExitCode, bytes, Utf8NoBom.GetString(bytes), await stderrTask, sw.ElapsedMilliseconds);
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _process.WaitForExitAsync(cts.Token);
            }
        }
        catch
        {
            // ignore shutdown cleanup errors
        }
        finally
        {
            _process.Dispose();
        }
    }
}
