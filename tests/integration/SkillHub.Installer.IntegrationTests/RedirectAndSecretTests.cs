using SkillHub.Domain.Model;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>
/// T044：轉址與 Token（research R5、R6；FR-007a、FR-009、SC-009）。
/// 只用假 Token；<c>git credential fill</c> 由 <see cref="InstallerHost.GitCredentialToken"/> 取代，不會讀到電腦上的真實憑證。
/// </summary>
public sealed class RedirectAndSecretTests : IDisposable
{
    private const string FakeToken = "ghp_FAKE0000000000000000000000000000test";
    private const string Prefix = "https://github.com/contoso/skills/releases/download/";
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly TestRegistry _official = new();
    private readonly TestRegistry _private;
    private readonly InstallerHost _host;

    public RedirectAndSecretTests()
    {
        _private = new TestRegistry(_official.Http, Prefix, githubApi: true);
        _host = new InstallerHost(_official.Http);
        _host.WriteUserConfig($$"""
            {
              "registries": [
                {
                  "name": "contoso",
                  "indexUrl": "{{Prefix}}registry-index/index.json",
                  "redirectHosts": ["release-assets.githubusercontent.com"],
                  "auth": "github"
                }
              ]
            }
            """);
    }

    public void Dispose()
    {
        _host.Dispose();
        _repo.Dispose();
    }

    private FakeRegistry Http => _official.Http;

    private Task<CliRun> Run(params string[] args) => _host.RunAsync(_repo.Root, args);

    [Fact]
    public async Task Official_redirect_to_release_assets_succeeds_without_authorization_even_with_token_set()
    {
        _host.Environment["GH_TOKEN"] = FakeToken;
        _official.Publish("pr-check", "1.2.0", All, redirect: true).ServeIndex();

        var run = await Run("install", "pr-check", "--target", "claude", "--format", "json");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains(Http.Requests, r => r.Host == "release-assets.githubusercontent.com");
        Assert.All(Http.Requests, r => Assert.False(r.HasAuthorization, $"{r.Host} 不應收到 Authorization（official 是 auth: none）"));
        Assert.Equal(0, _host.GitCredentialCalls);
    }

    [Theory]
    [InlineData("https://evil.example.net/asset")]
    [InlineData("http://release-assets.githubusercontent.com/asset")]
    [InlineData("https://release-assets.githubusercontent.com:8443/asset")]
    public async Task Redirect_to_disallowed_target_is_e004_and_not_requested(string location)
    {
        _official.Publish("pr-check", "1.2.0", All).ServeIndex();
        Http.Redirect(TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude), location);
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await Run("install", "pr-check", "--target", "claude", "--format", "json");

        Assert.Equal(4, run.ExitCode);
        Assert.Contains("SH-E004", run.ErrorCodes);
        Assert.DoesNotContain(Http.Requests, r => r.Url == new Uri(location).AbsoluteUri);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
    }

    [Fact]
    public async Task Index_redirect_to_disallowed_host_is_e004()
    {
        Http.Redirect(TestRegistry.IndexUrl, "https://evil.example.net/index.json");

        var run = await Run("install", "pr-check", "--target", "claude", "--format", "json");

        Assert.Equal(4, run.ExitCode);
        Assert.Contains("SH-E004", run.ErrorCodes);
        Assert.DoesNotContain(Http.Requests, r => r.Host == "evil.example.net");
    }

    [Fact]
    public async Task Github_auth_sends_token_only_to_api_github_com()
    {
        _host.Environment["GH_TOKEN"] = FakeToken;
        _private.Publish("pr-check", "1.2.0", All).ServeIndex();

        var run = await Run("install", "pr-check", "--target", "claude,codex", "--registry", "contoso", "--format", "json");

        Assert.Equal(0, run.ExitCode);
        var requests = Http.Requests.ToList();
        Assert.Contains(requests, r => r.Host == "api.github.com");
        Assert.Contains(requests, r => r.Host == "release-assets.githubusercontent.com");
        Assert.All(requests.Where(r => r.Host != "api.github.com"), r => Assert.False(r.HasAuthorization, $"{r.Url} 收到了 Authorization"));
        Assert.All(requests.Where(r => r.Host == "api.github.com"), r => Assert.Equal("Bearer " + FakeToken, r.Authorization));
        Assert.All(requests.Where(r => r.Url.Contains("/releases/assets/", StringComparison.Ordinal)), r => Assert.Contains("application/octet-stream", r.Accept, StringComparison.Ordinal));
        // 有 Token 時改走 API，不直接請求 github.com 的下載網址
        Assert.DoesNotContain(requests, r => r.Host == "github.com");
        Assert.Equal(0, _host.GitCredentialCalls);
        // lock 檔記錄的仍是 index 的網址，不是 API 網址
        Assert.Contains(Prefix + "registry-index/index.json", _repo.ReadText("skillhub.lock.json"), StringComparison.Ordinal);
        Assert.DoesNotContain("api.github.com", _repo.ReadText("skillhub.lock.json"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_token_falls_back_to_github_token_then_git_credential()
    {
        _private.Publish("pr-check", "1.2.0", All).ServeIndex();
        _host.Environment["GITHUB_TOKEN"] = FakeToken;

        Assert.Equal(0, (await Run("install", "pr-check", "--target", "claude", "--registry", "contoso")).ExitCode);
        Assert.Contains(Http.Requests, r => r.Host == "api.github.com" && r.Authorization == "Bearer " + FakeToken);
        Assert.Equal(0, _host.GitCredentialCalls);

        _host.Environment.Remove("GITHUB_TOKEN");
        _host.GitCredentialToken = FakeToken + "-git";
        Http.Requests.Clear();
        Assert.Equal(0, (await Run("install", "pr-check", "--target", "codex", "--registry", "contoso")).ExitCode);
        Assert.Contains(Http.Requests, r => r.Host == "api.github.com" && r.Authorization == "Bearer " + FakeToken + "-git");
        Assert.Equal(1, _host.GitCredentialCalls);
    }

    [Fact]
    public async Task Github_auth_without_any_token_uses_public_urls_without_authorization()
    {
        _private.Publish("pr-check", "1.2.0", All).ServeIndex();

        var run = await Run("install", "pr-check", "--target", "claude", "--registry", "contoso");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(1, _host.GitCredentialCalls);
        Assert.DoesNotContain(Http.Requests, r => r.Host == "api.github.com");
        Assert.All(Http.Requests, r => Assert.False(r.HasAuthorization));
    }

    [Fact]
    public async Task Token_never_appears_in_project_cache_audit_or_output()
    {
        _host.Environment["GH_TOKEN"] = FakeToken;
        _private.Publish("pr-check", "1.2.0", All).ServeIndex();

        var ok = await Run("install", "pr-check", "--target", "claude", "--registry", "contoso", "--verbose");
        Http.Status(_private.ApiRepoPrefix + "releases/tags/pr-check%401.2.0", System.Net.HttpStatusCode.Forbidden);
        var fail = await Run("install", "pr-check", "--target", "codex", "--registry", "contoso", "--verbose", "--format", "json");

        Assert.Equal(0, ok.ExitCode);
        foreach (var text in new[] { ok.Stdout, ok.Stderr, fail.Stdout, fail.Stderr })
        {
            Assert.DoesNotContain(FakeToken, text, StringComparison.Ordinal);
            Assert.DoesNotContain("sig=", text, StringComparison.Ordinal);
        }

        foreach (var root in new[] { _repo.Root, _host.Home })
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}objects", StringComparison.Ordinal)))
            {
                Assert.DoesNotContain(FakeToken, File.ReadAllText(file), StringComparison.Ordinal);
                Assert.DoesNotContain(FakeToken, Path.GetRelativePath(root, file), StringComparison.Ordinal);
            }
        }

        Assert.NotEmpty(_host.AuditLines());
    }
}
