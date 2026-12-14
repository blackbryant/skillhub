using System.Text.Json;
using SkillHub.Application.Installer.Ports;
using SkillHub.Cli;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// T005：設定 <c>SKILLHUB_HOME</c>、<c>SKILLHUB_ORG_CONFIG</c> 指向暫存資料夾，行程內呼叫 <see cref="CliApp.RunAsync"/>，
/// 注入假的 handler 與 <see cref="TimeProvider"/>。不讀取真實的環境變數與使用者設定；
/// <c>git credential fill</c> 以 <see cref="GitCredentialToken"/> 取代，測試絕不會讀到電腦上真正的 GitHub 憑證。
/// </summary>
public sealed class InstallerHost : IDisposable
{
    public InstallerHost(HttpMessageHandler handler, TimeProvider? time = null)
    {
        Handler = handler;
        Time = time ?? new InstantTimeProvider();
        Home = TempGitRepo.NewTempDirectory("skillhub-home-");
        OrgDirectory = TempGitRepo.NewTempDirectory("skillhub-org-");
        _credentials = new FakeCredentialSource(this);
    }

    public HttpMessageHandler Handler { get; }

    public TimeProvider Time { get; }

    /// <summary><c>SKILLHUB_HOME</c>。</summary>
    public string Home { get; }

    public string OrgDirectory { get; }

    public string OrgConfigPath => Path.Combine(OrgDirectory, "config.json");

    public Dictionary<string, string> Environment { get; } = new(StringComparer.Ordinal);

    /// <summary>假的 <c>git credential fill</c> 結果（null＝沒有憑證）。</summary>
    public string? GitCredentialToken { get; set; }

    /// <summary>假的 <c>git credential fill</c> 被呼叫的次數。</summary>
    public int GitCredentialCalls => _credentials.Calls;

    /// <summary>包裝實體檔案系統（例如模擬寫入中途失敗）。</summary>
    public Func<IProjectFileSystem, IProjectFileSystem>? DecorateFileSystem { get; set; }

    private readonly FakeCredentialSource _credentials;

    public void WriteUserConfig(string json) => File.WriteAllText(Path.Combine(Home, "config.json"), json);

    public void WriteOrgConfig(string json) => File.WriteAllText(OrgConfigPath, json);

    public async Task<CliRun> RunAsync(string workingDirectory, params string[] args)
    {
        using var stdout = new StringWriter { NewLine = "\n" };
        using var stderr = new StringWriter { NewLine = "\n" };
        var options = new InstallerHostOptions(Handler, Time, workingDirectory, GetVariable, _credentials, DecorateFileSystem);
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

internal sealed class FakeCredentialSource(InstallerHost host) : IGitHubTokenSource
{
    private int _calls;

    public int Calls => _calls;

    public Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(host.GitCredentialToken);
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
