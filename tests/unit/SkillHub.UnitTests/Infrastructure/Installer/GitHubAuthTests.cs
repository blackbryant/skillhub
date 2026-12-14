using System.Net;
using System.Text;
using SkillHub.Application.Installer;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Infrastructure.Installer;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Infrastructure.Installer;

// 004 T048：research R6 — Token 來源順序、GitHub Releases API 轉換、Token 只送 api.github.com（只用假 Token）
public sealed class GitHubAuthTests : IDisposable
{
    private const string FakeToken = "skillhub-unit-token-not-real";
    private const string Index = "https://github.com/contoso/skills/releases/download/registry-index/index.json";
    private const string Package = "https://github.com/contoso/skills/releases/download/pr-check%401.2.0/pr-check-1.2.0-claude.zip";
    private const string Api = "https://api.github.com/repos/contoso/skills/";
    private const string Signed = "https://release-assets.githubusercontent.com/asset/77?sig=not-a-real-signature";

    private static readonly RegistrySource Contoso = new(
        "contoso",
        new Uri(Index),
        "https://github.com/contoso/skills/releases/download/",
        ["release-assets.githubusercontent.com"],
        RegistryAuth.GitHub,
        RegistryOrigin.User);

    private readonly Handler _handler = new();
    private readonly CountingTokens _tokens = new(FakeToken);
    private readonly InstantTimeProvider _time = new();
    private readonly RegistryHttpClient _client;

    public GitHubAuthTests() => _client = new RegistryHttpClient(_handler, _time, "9.9.9", _tokens);

    public void Dispose() => _client.Dispose();

    private static byte[] Release(params (long Id, string Name)[] assets) => Encoding.UTF8.GetBytes(
        "{\"tag_name\":\"x\",\"assets\":[" + string.Join(",", assets.Select(a => $"{{\"id\":{a.Id},\"name\":\"{a.Name}\",\"size\":1}}")) + "]}");

    // ---- 環境變數來源 ----

    [Theory]
    [InlineData("gh", "github", "gh")]
    [InlineData(null, "github", "github")]
    [InlineData("", "github", "github")]
    [InlineData("   ", "github", "github")]
    [InlineData(null, null, null)]
    [InlineData("has space", null, null)]
    [InlineData("line\nbreak", "github", "github")]
    public async Task Environment_source_prefers_gh_token_then_github_token(string? gh, string? github, string? expected)
    {
        var env = new Dictionary<string, string?> { ["GH_TOKEN"] = gh, ["GITHUB_TOKEN"] = github };
        var source = new EnvironmentTokenSource(n => env.GetValueOrDefault(n));

        Assert.Equal(expected, await source.GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Environment_source_trims_surrounding_whitespace()
    {
        var source = new EnvironmentTokenSource(n => n == "GH_TOKEN" ? "  abc123\r\n" : null);

        Assert.Equal("abc123", await source.GetTokenAsync(CancellationToken.None));
    }

    // ---- 來源串接 ----

    [Fact]
    public async Task Chain_returns_first_token_and_does_not_call_later_sources()
    {
        var first = new CountingTokens(null);
        var second = new CountingTokens("b");
        var third = new CountingTokens("c");

        var token = await new GitHubTokenChain(first, second, third).GetTokenAsync(CancellationToken.None);

        Assert.Equal("b", token);
        Assert.Equal((1, 1, 0), (first.Calls, second.Calls, third.Calls));
    }

    // ---- 網址轉換 ----

    [Theory]
    [InlineData(Index, "contoso", "skills", "registry-index", "index.json")]
    [InlineData(Package, "contoso", "skills", "pr-check%401.2.0", "pr-check-1.2.0-claude.zip")]
    public void Parses_release_download_urls(string url, string owner, string repo, string tag, string file)
    {
        Assert.True(GitHubAssetResolver.TryParse(new Uri(url), out var asset));
        Assert.Equal((owner, repo, tag, file), (asset.Owner, asset.Repo, asset.Tag, asset.FileName));
        Assert.Equal($"https://api.github.com/repos/{owner}/{repo}/releases/tags/{tag}", asset.ReleaseApiUrl.AbsoluteUri);
        Assert.Equal($"https://api.github.com/repos/{owner}/{repo}/releases/assets/42", asset.AssetApiUrl(42).AbsoluteUri);
    }

    [Theory]
    [InlineData("https://example.com/contoso/skills/releases/download/t/f.zip")]
    [InlineData("https://github.com/contoso/skills/releases/download/t/f.zip?x=1")]
    [InlineData("https://github.com/contoso/skills/releases/download/t/sub/f.zip")]
    [InlineData("https://github.com/contoso/skills/archive/t/f.zip")]
    [InlineData("https://github.com/contoso/skills/releases/download/t")]
    [InlineData("http://github.com/contoso/skills/releases/download/t/f.zip")]
    [InlineData("https://github.com/con%2Ftoso/skills/releases/download/t/f.zip")]
    public void Other_urls_are_not_converted(string url) => Assert.False(GitHubAssetResolver.TryParse(new Uri(url), out _));

    [Fact]
    public void Finds_asset_id_by_exact_name()
    {
        var json = Release((1, "pr-check-1.2.0-codex.zip"), (2, "pr-check-1.2.0-claude.zip"));

        Assert.Equal(2, GitHubAssetResolver.FindAssetId(json, "pr-check-1.2.0-claude.zip"));
        Assert.Null(GitHubAssetResolver.FindAssetId(json, "PR-CHECK-1.2.0-claude.zip"));
        Assert.Null(GitHubAssetResolver.FindAssetId(Encoding.UTF8.GetBytes("{ not json"), "x"));
        Assert.Null(GitHubAssetResolver.FindAssetId(Encoding.UTF8.GetBytes("{\"assets\":{}}"), "x"));
        Assert.Null(GitHubAssetResolver.FindAssetId(Encoding.UTF8.GetBytes("[]"), "x"));
    }

    // ---- RegistryHttpClient ----

    [Fact]
    public async Task Package_is_fetched_through_api_and_token_goes_only_to_api_github_com()
    {
        _handler.On(Api + "releases/tags/pr-check%401.2.0", _ => Ok(Release((77, "pr-check-1.2.0-claude.zip"))))
            .On(Api + "releases/assets/77", _ => Redirect(Signed))
            .On(Signed, _ => Ok([1, 2, 3]));

        var fetch = await _client.GetPackageAsync(Contoso, new Uri(Package), 3, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(new byte[] { 1, 2, 3 }, fetch.Content);
        Assert.Equal(["api.github.com", "api.github.com", "release-assets.githubusercontent.com"], _handler.Requests.Select(r => r.Host));
        Assert.Equal(["Bearer " + FakeToken, "Bearer " + FakeToken, null], _handler.Requests.Select(r => r.Authorization));
        Assert.Contains("application/octet-stream", _handler.Requests[1].Accept, StringComparison.Ordinal);
        Assert.Contains("application/vnd.github+json", _handler.Requests[0].Accept, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_is_read_once_per_client()
    {
        _handler.On(Api + "releases/tags/registry-index", _ => Ok(Release((5, "index.json"))))
            .On(Api + "releases/assets/5", _ => Redirect(Signed))
            .On(Signed, _ => Ok([7]));

        await _client.GetIndexAsync(Contoso, CancellationToken.None);
        await _client.GetIndexAsync(Contoso, CancellationToken.None);

        Assert.Equal(1, _tokens.Calls);
    }

    [Fact]
    public async Task Auth_none_never_reads_a_token()
    {
        _handler.On(RegistrySource.Official.IndexUrl.AbsoluteUri, _ => Ok([1]));

        var fetch = await _client.GetIndexAsync(RegistrySource.Official, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(0, _tokens.Calls);
        Assert.Null(Assert.Single(_handler.Requests).Authorization);
    }

    [Fact]
    public async Task Without_token_the_public_url_is_used()
    {
        using var client = new RegistryHttpClient(_handler, new InstantTimeProvider(), "9.9.9", new CountingTokens(null));
        _handler.On(Index, _ => Ok([4]));

        var fetch = await client.GetIndexAsync(Contoso, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(["github.com"], _handler.Requests.Select(r => r.Host));
        Assert.Null(_handler.Requests[0].Authorization);
    }

    [Fact]
    public async Task Index_asset_missing_from_release_is_retried_like_index_404()
    {
        // QA U2：003 刪舊傳新資產的空窗，index.json 暫時不在 release 中 → 與 index 404 相同，等待 1、2、4 秒重試
        var calls = 0;
        _handler.On(Api + "releases/tags/registry-index", _ => ++calls < 3 ? Ok(Release((1, "other.json"))) : Ok(Release((5, "index.json"))))
            .On(Api + "releases/assets/5", _ => Redirect(Signed))
            .On(Signed, _ => Ok([7]));

        var fetch = await _client.GetIndexAsync(Contoso, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(3, calls);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], _time.Delays.Where(d => d >= TimeSpan.FromSeconds(1) && d <= TimeSpan.FromSeconds(4)));
    }

    [Fact]
    public async Task Index_asset_still_missing_after_three_retries_fails()
    {
        _handler.On(Api + "releases/tags/registry-index", _ => Ok(Release((1, "other.json"))));

        var fetch = await _client.GetIndexAsync(Contoso, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Failed, fetch.Status);
        Assert.Equal(4, _handler.Requests.Count);
        Assert.Contains("已重試 3 次", fetch.Reason, StringComparison.Ordinal);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], _time.Delays.Where(d => d >= TimeSpan.FromSeconds(1) && d <= TimeSpan.FromSeconds(4)));
    }

    [Fact]
    public async Task Missing_asset_in_release_is_not_found_for_package()
    {
        _handler.On(Api + "releases/tags/pr-check%401.2.0", _ => Ok(Release((1, "other.zip"))));

        var fetch = await _client.GetPackageAsync(Contoso, new Uri(Package), 3, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.NotFound, fetch.Status);
        Assert.Single(_handler.Requests);
        Assert.DoesNotContain(FakeToken, fetch.Reason ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forbidden_api_response_is_not_retried_and_reason_hides_token()
    {
        _handler.On(Api + "releases/tags/pr-check%401.2.0", _ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        var fetch = await _client.GetPackageAsync(Contoso, new Uri(Package), 3, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Failed, fetch.Status);
        Assert.Single(_handler.Requests);
        Assert.Contains("api.github.com", fetch.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeToken, fetch.Reason!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Api_redirect_back_to_api_host_still_carries_token_but_other_hosts_never_do()
    {
        const string Moved = "https://api.github.com/repositories/123/releases/assets/77";
        _handler.On(Api + "releases/tags/pr-check%401.2.0", _ => Ok(Release((77, "pr-check-1.2.0-claude.zip"))))
            .On(Api + "releases/assets/77", _ => Redirect(Moved))
            .On(Moved, _ => Redirect(Signed))
            .On(Signed, _ => Ok([1, 2, 3]));

        var fetch = await _client.GetPackageAsync(Contoso, new Uri(Package), 3, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.All(_handler.Requests, r => Assert.Equal(r.Host == "api.github.com", r.Authorization is not null));
    }

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static HttpResponseMessage Redirect(string to)
    {
        var r = new HttpResponseMessage(HttpStatusCode.Found);
        r.Headers.Location = new Uri(to);
        return r;
    }

    private sealed class CountingTokens(string? token) : IGitHubTokenSource
    {
        public int Calls { get; private set; }

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(token);
        }
    }

    private sealed class Handler : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes = new(StringComparer.Ordinal);

        public List<(string Host, string? Authorization, string Accept)> Requests { get; } = [];

        public Handler On(string url, Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _routes[url] = respond;
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.Host, request.Headers.Authorization?.ToString(), request.Headers.Accept.ToString()));
            return Task.FromResult(_routes.TryGetValue(request.RequestUri.AbsoluteUri, out var route) ? route(request) : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
