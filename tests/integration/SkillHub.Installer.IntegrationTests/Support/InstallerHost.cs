using System.Text.Json;
using SkillHub.Cli;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// T005：設定 <c>SKILLHUB_HOME</c>、<c>SKILLHUB_ORG_CONFIG</c> 指向暫存資料夾，行程內呼叫 <see cref="CliApp.RunAsync"/>，
/// 注入假的 handler 與 <see cref="TimeProvider"/>。不讀取真實的環境變數與使用者設定。
/// </summary>
public sealed class InstallerHost : IDisposable
{
    public InstallerHost(HttpMessageHandler handler, TimeProvider? time = null)
    {
        Handler = handler;
        Time = time ?? new InstantTimeProvider();
        Home = TempGitRepo.NewTempDirectory("skillhub-home-");
        OrgDirectory = TempGitRepo.NewTempDirectory("skillhub-org-");
    }

    public HttpMessageHandler Handler { get; }

    public TimeProvider Time { get; }

    /// <summary><c>SKILLHUB_HOME</c>。</summary>
    public string Home { get; }

    public string OrgDirectory { get; }

    public string OrgConfigPath => Path.Combine(OrgDirectory, "config.json");

    public Dictionary<string, string> Environment { get; } = new(StringComparer.Ordinal);

    public void WriteUserConfig(string json) => File.WriteAllText(Path.Combine(Home, "config.json"), json);

    public void WriteOrgConfig(string json) => File.WriteAllText(OrgConfigPath, json);

    public async Task<CliRun> RunAsync(string workingDirectory, params string[] args)
    {
        using var stdout = new StringWriter { NewLine = "\n" };
        using var stderr = new StringWriter { NewLine = "\n" };
        var options = new InstallerHostOptions(Handler, Time, workingDirectory, GetVariable);
        var exitCode = await CliApp.RunAsync(args, stdout, stderr, installerHost: options);
        return new CliRun(exitCode, stdout.ToString(), stderr.ToString());
    }

    private string? GetVariable(string name) => name switch
    {
        "SKILLHUB_HOME" => Home,
        "SKILLHUB_ORG_CONFIG" => OrgConfigPath,
        _ => Environment.TryGetValue(name, out var v) ? v : null,
    };

    public IReadOnlyList<string> AuditLines()
    {
        var directory = Path.Combine(Home, "audit");
        return Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.jsonl").SelectMany(File.ReadAllLines).Where(l => l.Length > 0).ToList()
            : [];
    }

    public void Dispose()
    {
        TempGitRepo.DeleteDirectory(Home);
        TempGitRepo.DeleteDirectory(OrgDirectory);
    }
}

public sealed record CliRun(int ExitCode, string Stdout, string Stderr)
{
    public JsonElement Json => JsonDocument.Parse(Stdout).RootElement;

    /// <summary>JSON 中全部錯誤碼（頂層＋各單位）。</summary>
    public IReadOnlyList<string> ErrorCodes
    {
        get
        {
            var json = Json;
            var codes = json.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()!).ToList();
            if (json.TryGetProperty("results", out var results))
            {
                codes.AddRange(results.EnumerateArray().SelectMany(r => r.GetProperty("errors").EnumerateArray()).Select(e => e.GetProperty("code").GetString()!));
            }

            return codes;
        }
    }

    public IReadOnlyList<string> WarningCodes
    {
        get
        {
            var json = Json;
            var codes = json.GetProperty("warnings").EnumerateArray().Select(e => e.GetProperty("code").GetString()!).ToList();
            if (json.TryGetProperty("results", out var results))
            {
                codes.AddRange(results.EnumerateArray().SelectMany(r => r.GetProperty("warnings").EnumerateArray()).Select(e => e.GetProperty("code").GetString()!));
            }

            return codes;
        }
    }
}
