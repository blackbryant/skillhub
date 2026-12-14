using System.Net;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Infrastructure.Installer;
using SkillHub.Infrastructure.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Infrastructure.Installer;

// 004 T011：research R5 — 轉址逐次檢查、無 Authorization、逾時與重試（不實際等待）、404、大小上限
public sealed class RegistryHttpClientTests : IDisposable
{
    private const string Index = "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json";
    private const string Package = "https://github.com/blackbryant/skillhub/releases/download/pr-check%401.2.0/pr-check-1.2.0-claude.zip";
    private readonly ScriptedHandler _handler = new();
    private readonly InstantTimeProvider _time = new();
    private readonly RegistryHttpClient _client;

    public RegistryHttpClientTests() => _client = new RegistryHttpClient(_handler, _time, "9.9.9");

    public void Dispose() => _client.Dispose();

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static HttpResponseMessage Redirect(string to)
    {
        var r = new HttpResponseMessage(HttpStatusCode.Found);
        r.Headers.Location = new Uri(to);
        return r;
    }

    private Task<RegistryFetch> GetIndex() => _client.GetIndexAsync(RegistrySource.Official, CancellationToken.None);

    private Task<RegistryFetch> GetPackage(long size = 100) => _client.GetPackageAsync(RegistrySource.Official, new Uri(Package), size, CancellationToken.None);

    [Fact]
    public async Task Fetches_index_with_user_agent_and_no_authorization()
    {
        _handler.On(Index, _ => Ok([1, 2, 3]));

        var fetch = await GetIndex();

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(new byte[] { 1, 2, 3 }, fetch.Content);
        var request = Assert.Single(_handler.Requests);
        Assert.False(request.HasAuthorization);
        Assert.StartsWith("skillhub/9.9.9", request.UserAgent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Allowed_redirect_is_followed_without_authorization()
    {
        const string Asset = "https://release-assets.githubusercontent.com/x?sig=fake";
        _handler.On(Package, _ => Redirect(Asset)).On(Asset, _ => Ok([9]));

        var fetch = await GetPackage();

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(["github.com", "release-assets.githubusercontent.com"], _handler.Requests.Select(r => r.Host));
        Assert.All(_handler.Requests, r => Assert.False(r.HasAuthorization));
    }

    [Theory]
    [InlineData("https://evil.example/x.zip", "evil.example")]
    [InlineData("http://release-assets.githubusercontent.com/x.zip", "加密")]
    [InlineData("https://release-assets.githubusercontent.com:8443/x.zip", "連接埠")]
    [InlineData("https://user:pw@release-assets.githubusercontent.com/x.zip", "使用者資訊")]
    public async Task Disallowed_redirect_is_rejected_before_the_request_is_sent(string target, string reason)
    {
        _handler.On(Package, _ => Redirect(target));

        var fetch = await GetPackage();

        Assert.Equal(RegistryFetchStatus.NotAllowed, fetch.Status);
        Assert.Contains(reason, fetch.Reason, StringComparison.Ordinal);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task Sixth_redirect_is_rejected_and_not_sent()
    {
        var hops = Enumerable.Range(0, 7).Select(i => $"https://release-assets.githubusercontent.com/hop{i}").ToList();
        _handler.On(Package, _ => Redirect(hops[0]));
        for (var i = 0; i < 6; i++)
        {
            var next = hops[i + 1];
            _handler.On(hops[i], _ => Redirect(next));
        }

        var fetch = await GetPackage();

        Assert.Equal(RegistryFetchStatus.NotAllowed, fetch.Status);
        Assert.Equal(6, _handler.Requests.Count); // 原始請求＋5 次轉址；第 6 次轉址沒有送出
        Assert.Equal(RegistryHttpClient.MaxRedirects, 5);
    }

    [Fact]
    public async Task Timeout_and_server_errors_retry_with_1_2_4_seconds()
    {
        var calls = 0;
        _handler.On(Index, _ => ++calls switch
        {
            1 => throw new TaskCanceledException("逾時"),
            2 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            3 => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            _ => Ok([7]),
        });

        var fetch = await GetIndex();

        Assert.Equal(RegistryFetchStatus.Ok, fetch.Status);
        Assert.Equal(4, calls);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], _time.Delays);
        Assert.Equal(TimeSpan.FromSeconds(10), RetryingHttp.RequestTimeout);
    }

    [Fact]
    public async Task Gives_up_after_three_retries()
    {
        _handler.On(Index, _ => throw new HttpRequestException("連不上"));

        var fetch = await GetIndex();

        Assert.Equal(RegistryFetchStatus.Failed, fetch.Status);
        Assert.Equal(4, _handler.Requests.Count);
        Assert.Contains("已重試 3 次", fetch.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Index_404_is_retried_package_404_is_not()
    {
        var index = await GetIndex();
        var indexCalls = _handler.Requests.Count;
        _handler.Requests.Clear();
        var package = await GetPackage();

        Assert.Equal(RegistryFetchStatus.Failed, index.Status);
        Assert.Equal(4, indexCalls);
        Assert.Equal(RegistryFetchStatus.NotFound, package.Status);
        Assert.Single(_handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "憑證")]
    [InlineData(HttpStatusCode.BadRequest, "400")]
    public async Task Other_client_errors_are_not_retried(HttpStatusCode status, string reason)
    {
        _handler.On(Index, _ => new HttpResponseMessage(status));

        var fetch = await GetIndex();

        Assert.Equal(RegistryFetchStatus.Failed, fetch.Status);
        Assert.Contains(reason, fetch.Reason, StringComparison.Ordinal);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task Package_larger_than_size_is_aborted()
    {
        _handler.On(Package, _ => Ok(new byte[101]));

        Assert.Equal(RegistryFetchStatus.TooLarge, (await GetPackage(100)).Status);
    }

    [Fact]
    public async Task Package_larger_than_size_without_content_length_is_aborted()
    {
        _handler.On(Package, _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new NonSeekableStream(new byte[200])) });

        Assert.Equal(RegistryFetchStatus.TooLarge, (await GetPackage(100)).Status);
    }

    [Fact]
    public async Task Index_larger_than_16_mib_is_aborted()
    {
        _handler.On(Index, _ => Ok(new byte[RegistryHttpClient.MaxIndexSize + 1]));

        Assert.Equal(RegistryFetchStatus.TooLarge, (await GetIndex()).Status);
        Assert.Equal(16L * 1024 * 1024, RegistryHttpClient.MaxIndexSize);
    }

    [Fact]
    public async Task Insecure_index_url_is_rejected_without_request()
    {
        var source = RegistrySource.Official with { IndexUrl = new Uri("http://github.com/blackbryant/skillhub/releases/download/registry-index/index.json") };

        var fetch = await _client.GetIndexAsync(source, CancellationToken.None);

        Assert.Equal(RegistryFetchStatus.NotAllowed, fetch.Status);
        Assert.Empty(_handler.Requests);
    }

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes = new(StringComparer.Ordinal);

        public List<(string Host, bool HasAuthorization, string UserAgent)> Requests { get; } = [];

        public ScriptedHandler On(string url, Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _routes[url] = respond;
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.Host, request.Headers.Authorization is not null, request.Headers.UserAgent.ToString()));
            return Task.FromResult(_routes.TryGetValue(request.RequestUri.AbsoluteUri, out var route) ? route(request) : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
