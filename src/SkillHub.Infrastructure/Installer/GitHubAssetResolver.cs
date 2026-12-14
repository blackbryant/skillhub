using System.Text.Json;
using System.Text.RegularExpressions;

namespace SkillHub.Infrastructure.Installer;

/// <summary>GitHub Release 下載網址的組成（<see cref="Tag"/> 保留網址中的跳脫形式，例如 <c>pr-check%401.2.0</c>）。</summary>
public sealed record GitHubReleaseAsset(string Owner, string Repo, string Tag, string FileName)
{
    public Uri ReleaseApiUrl => new($"https://{GitHubAssetResolver.ApiHost}/repos/{Owner}/{Repo}/releases/tags/{Tag}");

    public Uri AssetApiUrl(long id) => new($"https://{GitHubAssetResolver.ApiHost}/repos/{Owner}/{Repo}/releases/assets/{id.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
}

/// <summary>
/// research R6 步驟 2：私人 repo 的 <c>releases/download</c> 網址不接受 Token，<c>auth: github</c> 時改走 API：
/// <c>GET /repos/&lt;o&gt;/&lt;r&gt;/releases/tags/&lt;tag&gt;</c> 取得資產 id → <c>GET …/releases/assets/&lt;id&gt;</c>（<c>application/octet-stream</c>）。
/// </summary>
public static partial class GitHubAssetResolver
{
    public const string ApiHost = "api.github.com";
    public const string GitHubHost = "github.com";

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex NamePattern();

    /// <summary>只接受 <c>https://github.com/&lt;o&gt;/&lt;r&gt;/releases/download/&lt;tag&gt;/&lt;file&gt;</c>（預設連接埠、沒有查詢字串與使用者資訊）。</summary>
    public static bool TryParse(Uri url, out GitHubReleaseAsset asset)
    {
        asset = null!;
        if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0
            || !string.Equals(url.Host, GitHubHost, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var segments = url.AbsolutePath.Split('/');
        // "", owner, repo, "releases", "download", tag, file
        if (segments.Length != 7 || segments[0].Length != 0 || segments[3] != "releases" || segments[4] != "download"
            || !NamePattern().IsMatch(segments[1]) || !NamePattern().IsMatch(segments[2]) || segments[5].Length == 0 || segments[6].Length == 0)
        {
            return false;
        }

        var file = Uri.UnescapeDataString(segments[6]);
        if (file.Contains('/', StringComparison.Ordinal) || Uri.UnescapeDataString(segments[5]).Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        asset = new GitHubReleaseAsset(segments[1], segments[2], segments[5], file);
        return true;
    }

    /// <summary>從 release JSON 找名稱完全相同的資產 id；格式不符或找不到回傳 null。</summary>
    public static long? FindAssetId(byte[] releaseJson, string fileName)
    {
        try
        {
            using var document = JsonDocument.Parse(releaseJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("assets", out var assets)
                || assets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind == JsonValueKind.Object
                    && asset.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() == fileName
                    && asset.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value) && value > 0)
                {
                    return value;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
