using System.Net;
using SkillHub.Registry.Cli;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T097：--verbose 下 gate、publish、index 的輸出不含 Skill 指令內容、命中行原文、GITHUB_TOKEN 值、Authorization 標頭（research R19、FR-003）
public class LoggingSafetyTests
{
    // 與 Fixtures/secrets/ 中的假值相同；分段組出，原始碼中沒有完整字串
    private static readonly string FakeValue = string.Join("-", "FakeValue", "For", "Test", "Only", "42");

    // 假 Token：不是 GitHub Token 格式，不會觸發 gitleaks
    private const string Token = "skillhub-logging-test-token-not-real";

    private const string SkillBody = "部署前檢查。";

    private static readonly string SecretsReport = Path.Combine(GateSampleRepo.FixturesRoot, "secrets", "gitleaks-report.json");

    private static async Task<CliResult> RunAsync(HttpMessageHandler handler, IReadOnlyDictionary<string, string> env, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exit = await RegistryCliApp.RunAsync(args, stdout, stderr,
            dependencies: new RegistryDependencies(() => handler, new ImmediateTimeProvider(), n => env.GetValueOrDefault(n)));
        return new CliResult(exit, stdout.ToString(), stderr.ToString());
    }

    private static void AssertClean(CliResult result, bool checkBodyInStdout = true)
    {
        foreach (var (name, text) in new[] { ("stdout", result.Stdout), ("stderr", result.Stderr) })
        {
            Assert.False(text.Contains(FakeValue, StringComparison.Ordinal), $"{name} 含有假機密");
            Assert.False(text.Contains("Password=", StringComparison.Ordinal), $"{name} 含有命中行原文");
            Assert.False(text.Contains(Token, StringComparison.Ordinal), $"{name} 含有 Token");
            Assert.False(text.Contains("Authorization", StringComparison.OrdinalIgnoreCase), $"{name} 含有授權標頭");
            if (name == "stderr" || checkBodyInStdout)
            {
                Assert.False(text.Contains(SkillBody, StringComparison.Ordinal), $"{name} 含有 Skill 指令內容");
            }
        }
    }

    private static GateSampleRepo SecretRepo()
    {
        var repo = GateSampleRepo.FromFixture("secrets", "one-secret");
        repo.Repo.Git("tag", "deploy@1.0.0");
        return repo;
    }

    [Fact]
    public async Task Gate_verbose_output_is_clean()
    {
        using var repo = SecretRepo();
        var result = await RunAsync(new FakePackageRegistryHandler(), new Dictionary<string, string> { ["GITHUB_TOKEN"] = Token },
            repo.GateArgs("--secrets-report", SecretsReport, "--verbose"));
        Assert.Equal(RegistryExitCodes.GateFailed, result.ExitCode);
        AssertClean(result);
    }

    [Fact]
    public async Task Publish_verbose_rejected_by_secret_is_clean()
    {
        using var repo = SecretRepo();
        var result = await RunAsync(new FakePackageRegistryHandler(), new Dictionary<string, string> { ["GITHUB_TOKEN"] = Token },
            "publish", "--repo", repo.Repo.Root, "--tag", "deploy@1.0.0", "--github", "example-org/skillhub",
            "--secrets-report", SecretsReport, "--dry-run", "--store", repo.TempFile("store"), "--verbose");
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains("SH-E301", result.Stdout, StringComparison.Ordinal);
        AssertClean(result);
    }

    [Fact]
    public async Task Successful_publish_verbose_is_clean()
    {
        using var repo = new PublishRepo("pr-check");
        repo.Tag("pr-check@1.0.0");
        var result = await RunAsync(new FakePackageRegistryHandler(), new Dictionary<string, string> { ["GITHUB_TOKEN"] = Token }, repo.PublishArgs("pr-check@1.0.0", "--verbose"));
        Assert.Equal(0, result.ExitCode);
        AssertClean(result);
        Assert.DoesNotContain("PR 自檢", result.Stderr, StringComparison.Ordinal);
    }

    public static TheoryData<string> GitHubFailures => new() { "status", "exception" };

    [Theory]
    [MemberData(nameof(GitHubFailures))]
    public async Task Publish_against_failing_github_does_not_leak_token(string failure)
    {
        using var repo = new PublishRepo("pr-check");
        repo.Tag("pr-check@1.0.0");
        var result = await RunAsync(new BrokenGitHub(failure), new Dictionary<string, string> { ["GITHUB_TOKEN"] = Token },
            "publish", "--repo", repo.Repo.Root, "--tag", "pr-check@1.0.0", "--github", "example-org/skillhub", "--secrets-report", repo.EmptyReport, "--verbose");
        Assert.NotEqual(0, result.ExitCode);
        AssertClean(result);
    }

    [Theory]
    [MemberData(nameof(GitHubFailures))]
    public async Task Index_against_failing_github_does_not_leak_token(string failure)
    {
        using var repo = new PublishRepo();
        var result = await RunAsync(new BrokenGitHub(failure), new Dictionary<string, string> { ["GITHUB_TOKEN"] = Token },
            "index", "--repo", repo.Repo.Root, "--github", "example-org/skillhub", "--verbose");
        Assert.NotEqual(0, result.ExitCode);
        AssertClean(result);
    }

    /// <summary>GitHub API 一律失敗：回 401／500，或丟出例外（訊息刻意包含請求的 Authorization 值，驗證工具不會轉印例外訊息）。</summary>
    private sealed class BrokenGitHub(string failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (failure == "exception")
            {
                throw new InvalidOperationException("handler failure " + request.Headers.Authorization);
            }

            var status = request.Method == HttpMethod.Get ? HttpStatusCode.Unauthorized : HttpStatusCode.InternalServerError;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("{\"message\":\"Bad credentials\"}") });
        }
    }
}
