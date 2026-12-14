using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;

namespace SkillHub.Application.Installer;

public enum IndexSource
{
    Network,
    Cache,
}

public sealed record IndexFetchResult(RegistryCatalog? Catalog, IndexSource Source, DateTimeOffset? CachedAt, InstallerIssue? Error, IReadOnlyList<InstallerIssue> Warnings);

public sealed record PackageFetchResult(byte[]? Content, InstallerIssue? Error, IReadOnlyList<InstallerIssue> Warnings);

/// <summary>
/// contracts/cli-installer.md install 步驟 6、9：取得 index（網路 → 失敗改用快取 SH-W004）與套件（快取優先，驗證 sha256 與大小；快取損毀重新下載一次 SH-W009）。
/// 套件網址必須以該 Registry 的 <c>packageUrlPrefix</c> 開頭（FR-007a）。
/// </summary>
public sealed class RegistryAccess(IRegistryClient client, IIndexCache indexCache, IPackageCache packageCache, TimeProvider time)
{
    public async Task<IndexFetchResult> GetIndexAsync(RegistrySource source, CancellationToken cancellationToken)
    {
        var fetch = await client.GetIndexAsync(source, cancellationToken).ConfigureAwait(false);
        switch (fetch.Status)
        {
            case RegistryFetchStatus.Ok:
                var read = RegistryIndexReader.Read(fetch.Content!);
                if (read.Catalog is null)
                {
                    return Fail(IndexInvalid(source, read.Error!));
                }

                await indexCache.SaveAsync(source, fetch.Content!, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                return new IndexFetchResult(read.Catalog, IndexSource.Network, null, null, []);
            case RegistryFetchStatus.NotAllowed:
                return Fail(NotAllowed(source, fetch.Reason));
            case RegistryFetchStatus.TooLarge:
                return Fail(IndexInvalid(source, "index.json 超過 16 MiB"));
            default:
                var cached = await indexCache.LoadAsync(source, cancellationToken).ConfigureAwait(false);
                if (cached is null)
                {
                    return Fail(new InstallerIssue(ErrorCodes.InstallNetworkFailed, $"無法連線 Registry「{source.Name}」：{fetch.Reason ?? "失敗"}"));
                }

                var fromCache = RegistryIndexReader.Read(cached.Content);
                if (fromCache.Catalog is null)
                {
                    return Fail(IndexInvalid(source, "快取的 " + fromCache.Error));
                }

                var when = cached.FetchedAt.ToLocalTime().ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
                var warning = new InstallerIssue(ErrorCodes.InstallUsingCachedIndex, $"無法連線 Registry「{source.Name}」，使用 {when} 的快取", null);
                return new IndexFetchResult(fromCache.Catalog, IndexSource.Cache, cached.FetchedAt, null, [warning]);
        }
    }

    /// <param name="fileName">顯示用的套件檔名（<c>&lt;name&gt;-&lt;version&gt;-&lt;cli&gt;.zip</c>）。</param>
    public async Task<PackageFetchResult> GetPackageAsync(RegistrySource source, CatalogPackage package, string fileName, CancellationToken cancellationToken)
    {
        var url = UnderPrefix(package.Url, source.PackageUrlPrefix);
        if (url is null)
        {
            var host = Uri.TryCreate(package.Url, UriKind.Absolute, out var u) ? u.Host : "（無法解析）";
            return new PackageFetchResult(null, new InstallerIssue(ErrorCodes.InstallSourceNotAllowed, $"來源不被允許：{fileName} 的下載位置（{host}）不在 Registry「{source.Name}」的套件位置之下"), []);
        }

        if (package.Size > PackageEntryRules.MaxPackageSize)
        {
            return new PackageFetchResult(null, Integrity($"{fileName} 超過套件大小上限 32 MiB"), []);
        }

        var warnings = new List<InstallerIssue>();
        var cacheCorrupt = false;
        var cached = await packageCache.LoadAsync(source, package.Sha256, cancellationToken).ConfigureAwait(false);
        if (cached is not null)
        {
            if (Matches(cached, package))
            {
                return new PackageFetchResult(cached, null, warnings);
            }

            cacheCorrupt = true;
            await packageCache.DeleteAsync(source, package.Sha256, cancellationToken).ConfigureAwait(false);
        }

        var fetch = await client.GetPackageAsync(source, url, package.Size, cancellationToken).ConfigureAwait(false);
        switch (fetch.Status)
        {
            case RegistryFetchStatus.Ok:
                break;
            case RegistryFetchStatus.NotAllowed:
                return new PackageFetchResult(null, NotAllowed(source, fetch.Reason), warnings);
            case RegistryFetchStatus.NotFound:
                return new PackageFetchResult(null, Integrity($"index 記錄的套件 {fileName} 不存在"), warnings);
            case RegistryFetchStatus.TooLarge:
                return new PackageFetchResult(null, Integrity($"{fileName} 完整性驗證失敗：下載超過記錄的大小"), warnings);
            default:
                return cacheCorrupt
                    ? new PackageFetchResult(null, Integrity($"快取的 {fileName} 已損毀（sha256 不符），且無法重新下載"), warnings)
                    : new PackageFetchResult(null, new InstallerIssue(ErrorCodes.InstallNetworkFailed, $"無法下載 {fileName}：{fetch.Reason ?? "失敗"}"), warnings);
        }

        var content = fetch.Content!;
        if (content.LongLength != package.Size)
        {
            return new PackageFetchResult(null, Integrity($"{fileName} 完整性驗證失敗：大小不符"), warnings);
        }

        if (Sha256Hex.Of(content) != package.Sha256)
        {
            return new PackageFetchResult(null, Integrity($"{fileName} 完整性驗證失敗：sha256 不符"), warnings);
        }

        if (cacheCorrupt)
        {
            warnings.Add(new InstallerIssue(ErrorCodes.InstallCachedPackageCorrupt, $"快取的 {fileName} 已損毀，已重新下載", null));
        }

        await packageCache.SaveAsync(source, package.Sha256, content, cancellationToken).ConfigureAwait(false);
        return new PackageFetchResult(content, null, warnings);
    }

    /// <summary>
    /// FR-007a（QA R1）：先正規化再比對前綴——<c>..</c>、<c>%2e%2e</c> 等點段在字串上看起來位於前綴之下，正規化後卻可能是同一主機的其他路徑。
    /// 不接受使用者資訊與片段；解碼後任一路徑段為 <c>.</c> 或 <c>..</c>（含 <c>%2f</c> 編碼的斜線）也拒絕。回傳實際要請求的網址。
    /// </summary>
    internal static Uri? UnderPrefix(string packageUrl, string prefix)
    {
        if (!Uri.TryCreate(packageUrl, UriKind.Absolute, out var url) || url.UserInfo.Length > 0 || url.Fragment.Length > 0)
        {
            return null;
        }

        if (!url.AbsoluteUri.StartsWith(prefix, StringComparison.Ordinal) || url.AbsoluteUri.Length == prefix.Length)
        {
            return null;
        }

        var segments = Uri.UnescapeDataString(url.AbsolutePath).Split('/', '\\');
        return segments.Any(s => s is "." or "..") ? null : url;
    }

    private static bool Matches(byte[] content, CatalogPackage package) =>
        content.LongLength == package.Size && Sha256Hex.Of(content) == package.Sha256;

    private static IndexFetchResult Fail(InstallerIssue error) => new(null, IndexSource.Network, null, error, []);

    private static InstallerIssue IndexInvalid(RegistrySource source, string reason) =>
        new(ErrorCodes.InstallIndexInvalid, $"Registry「{source.Name}」的 index.json 無效：{reason}");

    private static InstallerIssue NotAllowed(RegistrySource source, string? reason) =>
        new(ErrorCodes.InstallSourceNotAllowed, $"來源不被允許：{reason ?? "未知主機"}（Registry「{source.Name}」）");

    private static InstallerIssue Integrity(string message) => new(ErrorCodes.InstallIntegrityFailed, message);
}
