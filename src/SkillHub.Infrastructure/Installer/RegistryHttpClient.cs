using System.Net;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// research R5、contracts/config-and-network.md §3：只接受 https；自行跟隨轉址（最多 5 次），每一次都檢查主機、協定與連接埠，不符時不送出該請求；
/// 每次請求逾時 10 秒；連線失敗、逾時、5xx、429（index 另含 404）重試 3 次，等待 1、2、4 秒（與 003 <see cref="RetryingHttp"/> 共用常數）。
/// 讀到的位元組超過上限立即中止。原因只含主機名稱，不含含簽章的網址。
/// <c>auth: github</c> 且有 Token 時，GitHub Release 下載網址改走 API（research R6，<see cref="GitHubAssetResolver"/>）；
/// <c>Authorization</c> 只加在送往 <c>api.github.com</c> 的請求，轉址到其他主機時不帶（FR-007a）。
/// </summary>
public sealed class RegistryHttpClient : IRegistryClient, IDisposable
{
    public const long MaxIndexSize = 16L * 1024 * 1024;
    public const int MaxRedirects = 5;

    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly string _userAgent;
    private readonly IGitHubTokenSource? _tokens;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);
    private bool _tokenRead;
    private string? _token;

    /// <param name="handler">測試以假的 handler 取代；正式環境為 <see cref="CreateHandler"/>（不自動轉址）。</param>
    /// <param name="tokens"><c>auth: github</c> 的 Token 來源；第一次需要時才讀取，每個 client 只讀一次。</param>
    public RegistryHttpClient(HttpMessageHandler handler, TimeProvider time, string toolVersion, IGitHubTokenSource? tokens = null)
    {
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        _time = time;
        _userAgent = $"skillhub/{toolVersion}";
        _tokens = tokens;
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
        if (source.Auth == RegistryAuth.GitHub && GitHubAssetResolver.TryParse(url, out var asset))
        {
            var token = await GetTokenAsync(cancellationToken).ConfigureAwait(false);
            if (token is not null)
            {
                return await FetchThroughApiAsync(source, asset, token, isIndex, limit, cancellationToken).ConfigureAwait(false);
            }
        }

        return await FetchWithRetryAsync(source, url, isIndex, limit, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>research R6 步驟 2：release 資訊 → 資產 id → 資產（<c>application/octet-stream</c>）。</summary>
    private async Task<RegistryFetch> FetchThroughApiAsync(RegistrySource source, GitHubReleaseAsset asset, string token, bool isIndex, long limit, CancellationToken cancellationToken)
    {
        long? id;
        for (var attempt = 0; ; attempt++)
        {
            var release = await FetchWithRetryAsync(source, asset.ReleaseApiUrl, isIndex, MaxIndexSize, new ApiRequest(token, JsonMediaType), cancellationToken).ConfigureAwait(false);
            if (release.Status != RegistryFetchStatus.Ok)
            {
                return release.Status == RegistryFetchStatus.TooLarge ? new RegistryFetch(RegistryFetchStatus.Failed, null, $"{GitHubAssetResolver.ApiHost} 回應超過上限") : release;
            }

            id = GitHubAssetResolver.FindAssetId(release.Content!, asset.FileName);
            if (id is not null)
            {
                break;
            }

            var reason = $"{GitHubAssetResolver.ApiHost} 的 release 中找不到 {asset.FileName}";
            if (!isIndex)
            {
                return new RegistryFetch(RegistryFetchStatus.NotFound, null, reason);
            }

            // QA U2：index 暫時不在 release 中（003 刪舊傳新的空窗）視同 index 404，等待 1、2、4 秒重試
            if (attempt >= RetryingHttp.Delays.Count)
            {
                return new RegistryFetch(RegistryFetchStatus.Failed, null, $"{reason}（已重試 {RetryingHttp.Delays.Count} 次）");
            }

            await Task.Delay(RetryingHttp.Delays[attempt], _time, cancellationToken).ConfigureAwait(false);
        }

        return await FetchWithRetryAsync(source, asset.AssetApiUrl(id!.Value), isIndex, limit, new ApiRequest(token, OctetStreamMediaType), cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_tokens is null)
        {
            return null;
        }

        await _tokenGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_tokenRead)
            {
                _token = EnvironmentTokenSource.Normalize(await _tokens.GetTokenAsync(cancellationToken).ConfigureAwait(false));
                _tokenRead = true;
            }

            return _token;
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    private const string JsonMediaType = "application/vnd.github+json";
    private const string OctetStreamMediaType = "application/octet-stream";

    /// <summary>送往 GitHub API 的請求：Token 只加在 <c>api.github.com</c>；<see cref="Accept"/> 每一跳都帶。</summary>
    private sealed record ApiRequest(string Token, string Accept);

    private async Task<RegistryFetch> FetchWithRetryAsync(RegistrySource source, Uri url, bool isIndex, long limit, ApiRequest? api, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var (fetch, retryable) = await SendOnceAsync(source, url, isIndex, limit, api, cancellationToken).ConfigureAwait(false);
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

    private async Task<(RegistryFetch Fetch, bool Retryable)> SendOnceAsync(RegistrySource source, Uri url, bool isIndex, long limit, ApiRequest? api, CancellationToken cancellationToken)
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
            if (api is not null)
            {
                request.Headers.Accept.ParseAdd(api.Accept);
                if (string.Equals(current.Host, GitHubAssetResolver.ApiHost, StringComparison.OrdinalIgnoreCase))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", api.Token);
                    request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
                }
            }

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

    public void Dispose()
    {
        _http.Dispose();
        _tokenGate.Dispose();
    }
}
