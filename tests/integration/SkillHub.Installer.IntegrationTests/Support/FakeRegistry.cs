using System.Collections.Concurrent;
using System.Net;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// T005：扮演 Registry 的 <see cref="HttpMessageHandler"/>。依完整網址回應：內容、轉址、狀態碼、逾時、連線失敗；
/// 記錄每個請求的主機、網址與是否帶 <c>Authorization</c>。沒有設定的網址回 404。
/// </summary>
public sealed class FakeRegistry : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes = new(StringComparer.Ordinal);

    public ConcurrentQueue<RecordedRequest> Requests { get; } = new();

    public FakeRegistry Serve(string url, byte[] content)
    {
        _routes[url] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        return this;
    }

    public FakeRegistry Redirect(string url, string location, HttpStatusCode status = HttpStatusCode.Found)
    {
        _routes[url] = _ =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return response;
        };
        return this;
    }

    public FakeRegistry Status(string url, HttpStatusCode status)
    {
        _routes[url] = _ => new HttpResponseMessage(status);
        return this;
    }

    /// <summary>每次請求都逾時（以 <see cref="TaskCanceledException"/> 模擬，不實際等待）。</summary>
    public FakeRegistry Timeout(string url)
    {
        _routes[url] = _ => throw new TaskCanceledException("模擬逾時", new TimeoutException());
        return this;
    }

    public FakeRegistry ConnectionFailure(string url)
    {
        _routes[url] = _ => throw new HttpRequestException("模擬連線失敗");
        return this;
    }

    /// <summary>所有網址都連不上（離線）。</summary>
    public bool Offline { get; set; }

    public int CountFor(string url) => Requests.Count(r => r.Url == url);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.AbsoluteUri;
        Requests.Enqueue(new RecordedRequest(request.RequestUri.Host, url, request.Headers.Authorization is not null, request.Headers.UserAgent.ToString(), request.Headers.Authorization?.ToString(), request.Headers.Accept.ToString()));
        if (Offline)
        {
            throw new HttpRequestException("模擬離線");
        }

        return Task.FromResult(_routes.TryGetValue(url, out var route) ? route(request) : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

/// <param name="Authorization">完整的 Authorization 值（只在測試中比對假 Token）。</param>
public sealed record RecordedRequest(string Host, string Url, bool HasAuthorization, string UserAgent, string? Authorization = null, string Accept = "");
