using System.Net;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// research R5、contracts/config-and-network.md §3：只接受 https；自行跟隨轉址（最多 5 次），每一次都檢查主機、協定與連接埠，不符時不送出該請求；
/// 每次請求逾時 10 秒；連線失敗、逾時、5xx、429（index 另含 404）重試 3 次，等待 1、2、4 秒（與 003 <see cref="RetryingHttp"/> 共用常數）。
/// 讀到的位元組超過上限立即中止。原因只含主機名稱，不含含簽章的網址。
/// </summary>
public sealed class RegistryHttpClient : IRegistryClient, IDisposable
{
    public const long MaxIndexSize = 16L * 1024 * 1024;
    public const int MaxRedirects = 5;

    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly string _userAgent;

    /// <param name="handler">測試以假的 handler 取代；正式環境為 <see cref="CreateHandler"/>（不自動轉址）。</param>
    public RegistryHttpClient(HttpMessageHandler handler, TimeProvider time, string toolVersion)
    {
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        _time = time;
        _userAgent = $"skillhub/{toolVersion}";
    }

    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
    };

    public Task<RegistryFetch> GetIndexAsync(RegistrySource source, CancellationToken cancellationToken) =>
        FetchAsync(source, source.IndexUrl, isIndex: true, MaxIndexSize, cancellationToken);

    public Task<RegistryFetch> GetPackageAsync(RegistrySource source, Uri url, long expectedSize, CancellationToken cancellationToken) =>
        FetchAsync(source, url, isIndex: false, expectedSize, cancellationToken);

    private async Task<RegistryFetch> FetchAsync(RegistrySource source, Uri url, bool isIndex, long limit, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var (fetch, retryable) = await SendOnceAsync(source, url, isIndex, limit, cancellationToken).ConfigureAwait(false);
            if (!retryable)
            {
                return fetch;
            }

            if (attempt >= RetryingHttp.Delays.Count)
            {
                return new RegistryFetch(RegistryFetchStatus.Failed, null, $"{fetch.Reason}（已重試 {RetryingHttp.Delays.Count} 次）");
            }

            await Task.Delay(RetryingHttp.Delays[attempt], _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<(RegistryFetch Fetch, bool Retryable)> SendOnceAsync(RegistrySource source, Uri url, bool isIndex, long limit, CancellationToken cancellationToken)
    {
        var current = url;
        var redirects = 0;
        while (true)
        {
            var rejected = Check(source, current);
            if (rejected is not null)
            {
                return (new RegistryFetch(RegistryFetchStatus.NotAllowed, null, rejected), false);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RetryingHttp.RequestTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd(_userAgent);
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (Failed($"{current.Host} 逾時"), true);
            }
            catch (HttpRequestException)
            {
                return (Failed($"{current.Host} 連線失敗"), true);
            }

            using (response)
            {
                var status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    var location = response.Headers.Location;
                    if (location is null)
                    {
                        return (Failed($"{current.Host} 轉址缺少目標"), false);
                    }

                    redirects++;
                    if (redirects > MaxRedirects)
                    {
                        return (new RegistryFetch(RegistryFetchStatus.NotAllowed, null, $"轉址超過 {MaxRedirects} 次"), false);
                    }

                    current = location.IsAbsoluteUri ? location : new Uri(current, location);
                    continue;
                }

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return isIndex ? (Failed($"{current.Host} HTTP 404"), true) : (new RegistryFetch(RegistryFetchStatus.NotFound, null, $"{current.Host} HTTP 404"), false);
                }

                if (status >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    return (Failed($"{current.Host} HTTP {status}"), true);
                }

                if (!response.IsSuccessStatusCode)
                {
                    var hint = status is 401 or 403 ? "（私人 Registry 需要 GitHub 憑證）" : "";
                    return (Failed($"{current.Host} HTTP {status}{hint}"), false);
                }

                try
                {
                    var body = await ReadLimitedAsync(response.Content, limit, timeout.Token).ConfigureAwait(false);
                    return body is null
                        ? (new RegistryFetch(RegistryFetchStatus.TooLarge, null, $"{current.Host} 回應超過上限"), false)
                        : (RegistryFetch.Ok(body), false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    return (Failed($"{current.Host} 逾時"), true);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException)
                {
                    return (Failed($"{current.Host} 連線中斷"), true);
                }
            }
        }
    }

    /// <summary>每一次請求（含轉址後）都檢查：https、預設連接埠、沒有使用者資訊、主機在這個 Registry 的允許主機。</summary>
    internal static string? Check(RegistrySource source, Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            return $"{uri.Host} 不是加密連線（{uri.Scheme}）";
        }

        if (!uri.IsDefaultPort || uri.UserInfo.Length > 0)
        {
            return $"{uri.Host} 使用非預設連接埠或含使用者資訊";
        }

        return source.AllowedHosts.Contains(uri.Host) ? null : $"{uri.Host} 不在 Registry「{source.Name}」的允許清單";
    }

    private static RegistryFetch Failed(string reason) => new(RegistryFetchStatus.Failed, null, reason);

    /// <summary>邊讀邊計數，超過 <paramref name="limit"/> 立即停止並回傳 null。</summary>
    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, long limit, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long declared && declared > limit)
        {
            return null;
        }

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return buffer.ToArray();
                }

                if (buffer.Length + read > limit)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }
        }
    }

    public void Dispose() => _http.Dispose();
}
