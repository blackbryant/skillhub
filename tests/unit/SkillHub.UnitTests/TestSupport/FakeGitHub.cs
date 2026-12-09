using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>
/// 記憶體中的 GitHub Releases REST API（只實作 GitHubApiClient 用到的端點）。
/// 資產下載回 302 轉址到 <c>https://objects.example/</c>（模擬簽章網址），轉址目標不接受 Authorization 標頭。
/// </summary>
public sealed class FakeGitHub : HttpMessageHandler
{
    public const string Repo = "example-org/skillhub";
    public const string Token = "skillhub-test-token-not-real";

    private long _nextId = 100;
    private int _clock;

    public sealed class Release
    {
        public long Id { get; init; }

        public string Tag { get; set; } = "";

        public bool Draft { get; set; }

        public bool Prerelease { get; set; }

        public List<Asset> Assets { get; } = [];
    }

    public sealed class Asset
    {
        public long Id { get; init; }

        public string Name { get; set; } = "";

        public byte[] Content { get; init; } = [];

        public string UpdatedAt { get; set; } = "";
    }

    public List<Release> Releases { get; } = [];

    public List<string> Log { get; } = [];

    /// <summary>回傳 true 的請求直接回 500（模擬中斷）。</summary>
    public Func<HttpRequestMessage, bool>? Fail { get; set; }

    /// <summary>每次請求前呼叫（例如在上傳與再讀之間模擬別人寫入）。</summary>
    public Action<HttpRequestMessage>? Before { get; set; }

    public bool SawTokenOutsideApi { get; private set; }

    public Release Add(string tag, bool draft = false, bool prerelease = false)
    {
        var release = new Release { Id = _nextId++, Tag = tag, Draft = draft, Prerelease = prerelease };
        Releases.Add(release);
        return release;
    }

    public Asset AddAsset(Release release, string name, byte[] content)
    {
        var asset = new Asset { Id = _nextId++, Name = name, Content = content, UpdatedAt = Stamp() };
        release.Assets.Add(asset);
        return asset;
    }

    public Release? Find(string tag) => Releases.FirstOrDefault(r => r.Tag == tag);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var method = request.Method.Method;
        Log.Add($"{method} {uri.Host}{uri.AbsolutePath}");
        Before?.Invoke(request);
        if (uri.Host == "objects.example")
        {
            SawTokenOutsideApi |= request.Headers.Authorization is not null;
            var asset = AllAssets().FirstOrDefault(a => a.Id == long.Parse(uri.AbsolutePath.Trim('/'), CultureInfo.InvariantCulture));
            return asset is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(asset.Content) };
        }

        if (request.Headers.Authorization?.Parameter != Token || !request.Headers.Contains("X-GitHub-Api-Version"))
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        if (Fail?.Invoke(request) == true)
        {
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }

        var path = uri.AbsolutePath;
        var prefix = $"/repos/{Repo}/releases";
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var rest = path[prefix.Length..].Trim('/');
        var segments = rest.Length == 0 ? [] : rest.Split('/');
        var body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);

        switch (method, segments.Length)
        {
            case ("GET", 0):
                var page = int.Parse(query["page"] ?? "1", CultureInfo.InvariantCulture);
                var size = int.Parse(query["per_page"] ?? "30", CultureInfo.InvariantCulture);
                return Json(Releases.Skip((page - 1) * size).Take(size).Select(Render).ToList());
            case ("POST", 0) when uri.Host == "uploads.github.com":
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            case ("POST", 0):
                {
                    using var json = JsonDocument.Parse(body!);
                    var tag = json.RootElement.GetProperty("tag_name").GetString()!;
                    if (Releases.Any(r => r.Tag == tag))
                    {
                        return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
                    }

                    var release = Add(tag, json.RootElement.GetProperty("draft").GetBoolean(), json.RootElement.GetProperty("prerelease").GetBoolean());
                    Assert.Equal("false", json.RootElement.GetProperty("make_latest").GetString());
                    return Json(Render(release), HttpStatusCode.Created);
                }

            case ("GET", 2) when segments[0] == "tags":
                {
                    var release = Releases.FirstOrDefault(r => r.Tag == Uri.UnescapeDataString(segments[1]) && !r.Draft);
                    return release is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : Json(Render(release));
                }

            case ("GET", 2) when segments[0] == "assets":
                {
                    var asset = AllAssets().FirstOrDefault(a => a.Id == long.Parse(segments[1], CultureInfo.InvariantCulture));
                    if (asset is null)
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                    }

                    var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                    redirect.Headers.Location = new Uri($"https://objects.example/{asset.Id}");
                    return redirect;
                }

            case ("DELETE", 2) when segments[0] == "assets":
                {
                    var id = long.Parse(segments[1], CultureInfo.InvariantCulture);
                    var owner = Releases.FirstOrDefault(r => r.Assets.Any(a => a.Id == id));
                    if (owner is null)
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                    }

                    owner.Assets.RemoveAll(a => a.Id == id);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

            case ("PATCH", 2) when segments[0] == "assets":
                {
                    var asset = AllAssets().FirstOrDefault(a => a.Id == long.Parse(segments[1], CultureInfo.InvariantCulture));
                    if (asset is null)
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                    }

                    using var json = JsonDocument.Parse(body!);
                    var name = json.RootElement.GetProperty("name").GetString()!;
                    var owner = Releases.First(r => r.Assets.Contains(asset));
                    if (owner.Assets.Any(a => a.Name == name && a != asset))
                    {
                        return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
                    }

                    asset.Name = name;
                    asset.UpdatedAt = Stamp();
                    return Json(RenderAsset(asset));
                }

            case ("PATCH", 1):
                {
                    var release = Releases.FirstOrDefault(r => r.Id == long.Parse(segments[0], CultureInfo.InvariantCulture));
                    if (release is null)
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                    }

                    using var json = JsonDocument.Parse(body!);
                    if (json.RootElement.TryGetProperty("draft", out var draft))
                    {
                        release.Draft = draft.GetBoolean();
                    }

                    if (json.RootElement.TryGetProperty("prerelease", out var pre))
                    {
                        release.Prerelease = pre.GetBoolean();
                    }

                    return Json(Render(release));
                }

            case ("DELETE", 1):
                {
                    var removed = Releases.RemoveAll(r => r.Id == long.Parse(segments[0], CultureInfo.InvariantCulture));
                    return new HttpResponseMessage(removed == 0 ? HttpStatusCode.NotFound : HttpStatusCode.NoContent);
                }

            case ("POST", 2) when segments[1] == "assets" && uri.Host == "uploads.github.com":
                {
                    var release = Releases.FirstOrDefault(r => r.Id == long.Parse(segments[0], CultureInfo.InvariantCulture));
                    var name = query["name"]!;
                    if (release is null)
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                    }

                    if (release.Assets.Any(a => a.Name == name))
                    {
                        return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
                    }

                    return Json(RenderAsset(AddAsset(release, name, body ?? [])), HttpStatusCode.Created);
                }

            default:
                return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private IEnumerable<Asset> AllAssets() => Releases.SelectMany(r => r.Assets);

    private string Stamp() => new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc).AddSeconds(++_clock).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static object Render(Release release) => new Dictionary<string, object>
    {
        ["id"] = release.Id,
        ["tag_name"] = release.Tag,
        ["draft"] = release.Draft,
        ["prerelease"] = release.Prerelease,
        ["assets"] = release.Assets.Select(RenderAsset).ToList(),
    };

    private static object RenderAsset(Asset asset) => new Dictionary<string, object>
    {
        ["id"] = asset.Id,
        ["name"] = asset.Name,
        ["size"] = asset.Content.Length,
        ["updated_at"] = asset.UpdatedAt,
        ["browser_download_url"] = $"https://github.com/{Repo}/releases/download/x/{asset.Name}",
    };

    private static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
}
