using System.Text.Json;
using SkillHub.Application.Registry.Ports;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// 讀目前的 index.json（檔案或 https 網址），只取 <c>skills[].name</c> 與 <c>versions[].version</c>（research R11）。
/// 檔案不存在或 404＝尚無發佈；其他錯誤（含格式錯誤）→ Unavailable（SH-E312）。
/// </summary>
public sealed class PublishedVersionsReader(string location, RetryingHttp? http) : IPublishedVersionsSource
{
    public async Task<PublishedVersionsResult> ReadAsync(CancellationToken cancellationToken)
    {
        byte[] content;
        if (Uri.TryCreate(location, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            if (http is null)
            {
                return new PublishedVersionsResult.Unavailable("沒有可用的 HTTP 連線");
            }

            switch (await http.GetAsync(uri, cancellationToken).ConfigureAwait(false))
            {
                case HttpFetchResult.Ok ok: content = ok.Content; break;
                case HttpFetchResult.NotFound: return PublishedVersionsResult.Available.None;
                case HttpFetchResult.Failed failed: return new PublishedVersionsResult.Unavailable(failed.Reason);
                default: return new PublishedVersionsResult.Unavailable("未知的回應");
            }
        }
        else
        {
            if (!File.Exists(location))
            {
                return PublishedVersionsResult.Available.None;
            }

            try
            {
                content = await File.ReadAllBytesAsync(location, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new PublishedVersionsResult.Unavailable("index.json 無法讀取");
            }
        }

        return Parse(content);
    }

    public static PublishedVersionsResult Parse(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            if (!document.RootElement.TryGetProperty("skills", out var skills) || skills.ValueKind != JsonValueKind.Array)
            {
                return new PublishedVersionsResult.Unavailable("index.json 格式錯誤");
            }

            var result = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
            foreach (var skill in skills.EnumerateArray())
            {
                var name = PackageRegistryClient.Text(skill, "name");
                if (name is null || !skill.TryGetProperty("versions", out var versions) || versions.ValueKind != JsonValueKind.Array)
                {
                    return new PublishedVersionsResult.Unavailable("index.json 格式錯誤");
                }

                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (var version in versions.EnumerateArray())
                {
                    if (PackageRegistryClient.Text(version, "version") is { } v)
                    {
                        set.Add(v);
                    }
                }

                result[name] = set;
            }

            return new PublishedVersionsResult.Available(result);
        }
        catch (JsonException)
        {
            return new PublishedVersionsResult.Unavailable("index.json 不是合法的 JSON");
        }
    }
}
