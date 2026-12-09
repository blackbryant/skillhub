using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SkillHub.Application.Registry.Ports;

namespace SkillHub.Infrastructure.Registry;

/// <summary>GitHub Release 資產。</summary>
public sealed record GitHubAsset(long Id, string Name, long Size, string UpdatedAt);

/// <summary>GitHub Release（含 draft）。</summary>
public sealed record GitHubRelease(long Id, string TagName, bool Draft, bool Prerelease, IReadOnlyList<GitHubAsset> Assets)
{
    public GitHubAsset? Asset(string name) => Assets.FirstOrDefault(a => a.Name == name);
}

/// <summary>
/// research R18：GitHub REST API（版本 <c>2022-11-28</c>）的最小用戶端。Token 只放在請求標頭，
/// 不出現在日誌、例外訊息與結果中；錯誤訊息只含方法、API 路徑（不含查詢字串與簽章網址）與 HTTP 狀態碼。
/// 讀取（GET）遇到逾時、5xx、429 依 <see cref="RetryingHttp.Delays"/> 重試；寫入不重試（由上層流程決定重跑）。
/// </summary>
public sealed class GitHubApiClient
{
    public const string ApiVersion = "2022-11-28";
    public const string TokenVariable = "GITHUB_TOKEN";
    public const int PageSize = 100;

    private static readonly Uri ApiBase = new("https://api.github.com/");
    private static readonly Uri UploadBase = new("https://uploads.github.com/");

    private readonly HttpClient _http;
    private readonly string _repository;
    private readonly string _token;
    private readonly TimeProvider _time;

    /// <param name="repository"><c>owner/repo</c>。</param>
    public GitHubApiClient(HttpClient http, string repository, string token, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(token);
        _http = http;
        _repository = repository;
        _token = token;
        _time = time;
    }

    public string Repository => _repository;

    private string ReposPath => "repos/" + _repository;

    /// <summary>列出所有 Release（含 draft；需要 <c>contents: write</c>），依 API 的分頁讀完。</summary>
    public async Task<IReadOnlyList<GitHubRelease>> ListReleasesAsync(CancellationToken cancellationToken)
    {
        var releases = new List<GitHubRelease>();
        for (var page = 1; ; page++)
        {
            using var document = await GetJsonAsync($"{ReposPath}/releases?per_page={PageSize}&page={page}", cancellationToken).ConfigureAwait(false)
                ?? throw new RegistryStoreException("GitHub API GET releases 回應 HTTP 404");
            var items = document.RootElement.EnumerateArray().Select(ParseRelease).ToList();
            releases.AddRange(items);
            if (items.Count < PageSize)
            {
                return releases;
            }
        }
    }

    /// <summary>依 tag 取得公開 Release（API 的 tags 端點不回傳 draft）；不存在時為 null。</summary>
    public async Task<GitHubRelease?> GetPublishedReleaseAsync(string tag, CancellationToken cancellationToken)
    {
        using var document = await GetJsonAsync($"{ReposPath}/releases/tags/{Uri.EscapeDataString(tag)}", cancellationToken).ConfigureAwait(false);
        return document is null ? null : ParseRelease(document.RootElement);
    }

    /// <summary>依 tag 找 Release（含 draft）。</summary>
    public async Task<GitHubRelease?> FindReleaseAsync(string tag, CancellationToken cancellationToken) =>
        (await ListReleasesAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(r => r.TagName == tag);

    public async Task<GitHubRelease> CreateReleaseAsync(string tag, string targetCommitish, bool draft, bool prerelease, CancellationToken cancellationToken)
    {
        var body = Json(json =>
        {
            json.WriteString("tag_name", tag);
            json.WriteString("target_commitish", targetCommitish);
            json.WriteString("name", tag);
            json.WriteBoolean("draft", draft);
            json.WriteBoolean("prerelease", prerelease);
            json.WriteString("make_latest", "false");
        });
        using var document = await SendJsonAsync(HttpMethod.Post, $"{ReposPath}/releases", body, cancellationToken).ConfigureAwait(false);
        return ParseRelease(document.RootElement);
    }

    public async Task<GitHubRelease> UpdateReleaseAsync(long releaseId, bool draft, bool? prerelease, CancellationToken cancellationToken)
    {
        var body = Json(json =>
        {
            json.WriteBoolean("draft", draft);
            if (prerelease is { } value)
            {
                json.WriteBoolean("prerelease", value);
            }

            json.WriteString("make_latest", "false");
        });
        using var document = await SendJsonAsync(HttpMethod.Patch, $"{ReposPath}/releases/{releaseId}", body, cancellationToken).ConfigureAwait(false);
        return ParseRelease(document.RootElement);
    }

    public Task DeleteReleaseAsync(long releaseId, CancellationToken cancellationToken) =>
        SendNoContentAsync(HttpMethod.Delete, new Uri(ApiBase, $"{ReposPath}/releases/{releaseId}"), $"releases/{releaseId}", cancellationToken);

    public async Task<GitHubAsset> UploadAssetAsync(long releaseId, string name, byte[] content, CancellationToken cancellationToken)
    {
        var uri = new Uri(UploadBase, $"{ReposPath}/releases/{releaseId}/assets?name={Uri.EscapeDataString(name)}");
        using var request = Request(HttpMethod.Post, uri);
        request.Content = new ByteArrayContent(content);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await SendAsync(request, "POST", $"releases/{releaseId}/assets", cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, "POST", $"releases/{releaseId}/assets").ConfigureAwait(false);
        using var document = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
        return ParseAsset(document.RootElement);
    }

    public Task DeleteAssetAsync(long assetId, CancellationToken cancellationToken) =>
        SendNoContentAsync(HttpMethod.Delete, new Uri(ApiBase, $"{ReposPath}/releases/assets/{assetId}"), $"releases/assets/{assetId}", cancellationToken);

    public async Task<GitHubAsset> RenameAssetAsync(long assetId, string name, CancellationToken cancellationToken)
    {
        var body = Json(json => json.WriteString("name", name));
        using var document = await SendJsonAsync(HttpMethod.Patch, $"{ReposPath}/releases/assets/{assetId}", body, cancellationToken).ConfigureAwait(false);
        return ParseAsset(document.RootElement);
    }

    /// <summary>以資產 API 下載（draft 的資產沒有公開下載網址）。轉址到簽章網址時不帶 Token。</summary>
    public async Task<byte[]?> DownloadAssetAsync(long assetId, CancellationToken cancellationToken)
    {
        var path = $"releases/assets/{assetId}";
        for (var attempt = 0; ; attempt++)
        {
            string reason;
            try
            {
                using var request = Request(HttpMethod.Get, new Uri(ApiBase, $"{ReposPath}/{path}"));
                request.Headers.Accept.Clear();
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
                using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (IsRedirect(response.StatusCode) && response.Headers.Location is { } location)
                {
                    // 處理器沒有自動轉址時：另發一個不帶 Authorization 的請求
                    using var redirected = await _http.GetAsync(location.IsAbsoluteUri ? location : new Uri(ApiBase, location), cancellationToken).ConfigureAwait(false);
                    if (redirected.IsSuccessStatusCode)
                    {
                        return await redirected.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                    }

                    reason = $"HTTP {(int)redirected.StatusCode}";
                }
                else if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    reason = $"HTTP {(int)response.StatusCode}";
                    if (!IsTransient(response.StatusCode))
                    {
                        throw Failure("GET", path, reason);
                    }
                }
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                reason = "逾時";
            }
            catch (HttpRequestException)
            {
                reason = "連線失敗";
            }

            if (attempt >= RetryingHttp.Delays.Count)
            {
                throw Failure("GET", path, $"{reason}（已重試 {RetryingHttp.Delays.Count} 次）");
            }

            await Task.Delay(RetryingHttp.Delays[attempt], _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<JsonDocument?> GetJsonAsync(string relative, CancellationToken cancellationToken)
    {
        var path = relative.Split('?')[0][ReposPath.Length..].TrimStart('/');
        for (var attempt = 0; ; attempt++)
        {
            string reason;
            try
            {
                using var request = Request(HttpMethod.Get, new Uri(ApiBase, relative));
                using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (response.IsSuccessStatusCode)
                {
                    return await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
                }

                reason = $"HTTP {(int)response.StatusCode}";
                if (!IsTransient(response.StatusCode))
                {
                    throw Failure("GET", path, reason);
                }
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                reason = "逾時";
            }
            catch (HttpRequestException)
            {
                reason = "連線失敗";
            }

            if (attempt >= RetryingHttp.Delays.Count)
            {
                throw Failure("GET", path, $"{reason}（已重試 {RetryingHttp.Delays.Count} 次）");
            }

            await Task.Delay(RetryingHttp.Delays[attempt], _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<JsonDocument> SendJsonAsync(HttpMethod method, string relative, byte[] body, CancellationToken cancellationToken)
    {
        var path = relative[ReposPath.Length..].TrimStart('/');
        using var request = Request(method, new Uri(ApiBase, relative));
        request.Content = new ByteArrayContent(body);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var response = await SendAsync(request, method.Method, path, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, method.Method, path).ConfigureAwait(false);
        return await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task SendNoContentAsync(HttpMethod method, Uri uri, string path, CancellationToken cancellationToken)
    {
        using var request = Request(method, uri);
        using var response = await SendAsync(request, method.Method, path, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, method.Method, path).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string method, string path, CancellationToken cancellationToken)
    {
        try
        {
            return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Failure(method, path, "逾時");
        }
        catch (HttpRequestException)
        {
            throw Failure(method, path, "連線失敗");
        }
    }

    private static Task EnsureSuccessAsync(HttpResponseMessage response, string method, string path) =>
        response.IsSuccessStatusCode ? Task.CompletedTask : throw Failure(method, path, $"HTTP {(int)response.StatusCode}");

    private HttpRequestMessage Request(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", ApiVersion);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("skillhub-registry", "1"));
        return request;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            throw new RegistryStoreException("GitHub API 回應不是合法的 JSON");
        }
    }

    private static byte[] Json(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            write(json);
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static GitHubRelease ParseRelease(JsonElement element) =>
        new(
            element.GetProperty("id").GetInt64(),
            element.TryGetProperty("tag_name", out var tag) ? tag.GetString() ?? "" : "",
            element.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True,
            element.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True,
            element.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array
                ? assets.EnumerateArray().Select(ParseAsset).ToList()
                : []);

    private static GitHubAsset ParseAsset(JsonElement element) =>
        new(
            element.GetProperty("id").GetInt64(),
            element.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
            element.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0,
            element.TryGetProperty("updated_at", out var updated) ? updated.GetString() ?? "" : "");

    private static bool IsTransient(HttpStatusCode status) => (int)status >= 500 || status == HttpStatusCode.TooManyRequests;

    private static bool IsRedirect(HttpStatusCode status) => (int)status is >= 300 and < 400;

    private static RegistryStoreException Failure(string method, string path, string reason) =>
        new($"GitHub API {method} {path} 失敗：{reason}");
}
