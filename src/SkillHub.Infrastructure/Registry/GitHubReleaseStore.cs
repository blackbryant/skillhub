using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// GitHub Releases 版的 <see cref="IReleaseStore"/>（research R4、R18）。draft 不會出現在 tags 端點，所以依 tag 找 Release 一律列出全部後比對。
/// </summary>
public sealed class GitHubReleaseStore(GitHubApiClient api) : IReleaseStore
{
    public string PackageUrlBase => $"https://github.com/{api.Repository}/releases/download/";

    public async Task<StoredRelease?> GetAsync(string tag, CancellationToken cancellationToken)
    {
        var release = await api.FindReleaseAsync(tag, cancellationToken).ConfigureAwait(false);
        return release is null ? null : new StoredRelease(tag, release.Draft, release.Assets.Select(a => a.Name).Order(StringComparer.Ordinal).ToList());
    }

    public async Task<IReadOnlyList<byte[]>> ReadPublishedRecordsAsync(CancellationToken cancellationToken)
    {
        var records = new List<byte[]>();
        var published = (await api.ListReleasesAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => !r.Draft && SkillTag.TryParse(r.TagName) is not null)
            .OrderBy(r => r.TagName, StringComparer.Ordinal);
        foreach (var release in published)
        {
            var asset = release.Asset(ReleaseRecord.FileName)
                ?? throw new RegistryStoreException($"公開 Release {release.TagName} 缺少 {ReleaseRecord.FileName}");
            records.Add(await api.DownloadAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false)
                ?? throw new RegistryStoreException($"無法下載 {release.TagName} 的 {ReleaseRecord.FileName}"));
        }

        return records;
    }

    public async Task CreateOrResetDraftAsync(string tag, string commit, bool prerelease, CancellationToken cancellationToken)
    {
        var existing = await api.FindReleaseAsync(tag, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            await api.CreateReleaseAsync(tag, commit, draft: true, prerelease, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!existing.Draft)
        {
            throw new RegistryStoreException($"{tag} 已是公開 Release");
        }

        // 覆寫既有 draft（US2-AS5）：清空資產、更新 prerelease
        foreach (var asset in existing.Assets)
        {
            await api.DeleteAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        }

        if (existing.Prerelease != prerelease)
        {
            await api.UpdateReleaseAsync(existing.Id, draft: true, prerelease, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task UploadAsync(string tag, string assetName, byte[] content, CancellationToken cancellationToken)
    {
        var release = await RequireAsync(tag, cancellationToken).ConfigureAwait(false);
        await api.UploadAssetAsync(release.Id, assetName, content, cancellationToken).ConfigureAwait(false);
    }

    public async Task<byte[]?> DownloadAsync(string tag, string assetName, CancellationToken cancellationToken)
    {
        var release = await api.FindReleaseAsync(tag, cancellationToken).ConfigureAwait(false);
        return release?.Asset(assetName) is { } asset ? await api.DownloadAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task PublishAsync(string tag, CancellationToken cancellationToken)
    {
        var release = await RequireAsync(tag, cancellationToken).ConfigureAwait(false);
        await api.UpdateReleaseAsync(release.Id, draft: false, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task RevertToDraftAsync(string tag, CancellationToken cancellationToken)
    {
        var release = await RequireAsync(tag, cancellationToken).ConfigureAwait(false);
        await api.UpdateReleaseAsync(release.Id, draft: true, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteDraftAsync(string tag, CancellationToken cancellationToken)
    {
        var release = await api.FindReleaseAsync(tag, cancellationToken).ConfigureAwait(false);
        if (release is null)
        {
            return;
        }

        if (!release.Draft)
        {
            throw new RegistryStoreException($"{tag} 是公開 Release，不可刪除");
        }

        await api.DeleteReleaseAsync(release.Id, cancellationToken).ConfigureAwait(false);
    }

    private async Task<GitHubRelease> RequireAsync(string tag, CancellationToken cancellationToken) =>
        await api.FindReleaseAsync(tag, cancellationToken).ConfigureAwait(false)
        ?? throw new RegistryStoreException($"找不到 Release {tag}");
}
