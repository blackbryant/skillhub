using System.Security.Cryptography;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry.Index;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// index.json 放在公開 Release <c>registry-index</c>（contracts/index.md）。版本標記＝資產 id＋<c>updated_at</c>。
/// <see cref="WriteAsync"/> 依 research R18 步驟 1–5。寫入鎖由 workflow concurrency group 負責，<see cref="AcquireAsync"/> 不做事。
/// </summary>
public sealed class GitHubIndexStore(GitHubApiClient api, string targetBranch = "main") : IIndexStore
{
    public const string NextFileName = "index.next.json";

    public async Task<IndexSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        var release = await api.GetPublishedReleaseAsync(RegistryIndex.ReleaseTag, cancellationToken).ConfigureAwait(false);
        if (release?.Asset(RegistryIndex.FileName) is not { } asset)
        {
            return IndexSnapshot.Missing;
        }

        var content = await api.DownloadAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        return content is null ? IndexSnapshot.Missing : new IndexSnapshot(content, Token(asset));
    }

    public async Task<IndexWriteOutcome> WriteAsync(byte[] content, string? expectedToken, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        // 1. registry-index Release；不存在就建立（公開、非預發布、不設為 latest）
        var release = await api.GetPublishedReleaseAsync(RegistryIndex.ReleaseTag, cancellationToken).ConfigureAwait(false)
            ?? await api.CreateReleaseAsync(RegistryIndex.ReleaseTag, targetBranch, draft: false, prerelease: false, cancellationToken).ConfigureAwait(false);

        // 2. 清除上一次中斷留下的 index.next.json
        if (release.Asset(NextFileName) is { } leftover)
        {
            await api.DeleteAssetAsync(leftover.Id, cancellationToken).ConfigureAwait(false);
        }

        // 3. 上傳 → 下載比對
        var next = await api.UploadAssetAsync(release.Id, NextFileName, content, cancellationToken).ConfigureAwait(false);
        var uploaded = await api.DownloadAssetAsync(next.Id, cancellationToken).ConfigureAwait(false);
        if (uploaded is null || !SHA256.HashData(uploaded).AsSpan().SequenceEqual(SHA256.HashData(content)))
        {
            await api.DeleteAssetAsync(next.Id, cancellationToken).ConfigureAwait(false);
            throw new RegistryStoreException($"{NextFileName} 上傳後 sha256 不一致");
        }

        // 4. 再讀一次版本標記
        var current = await api.GetPublishedReleaseAsync(RegistryIndex.ReleaseTag, cancellationToken).ConfigureAwait(false);
        var currentIndex = current?.Asset(RegistryIndex.FileName);
        var currentToken = currentIndex is null ? null : Token(currentIndex);
        if (!string.Equals(currentToken, expectedToken, StringComparison.Ordinal))
        {
            await api.DeleteAssetAsync(next.Id, cancellationToken).ConfigureAwait(false);
            return IndexWriteOutcome.Conflict;
        }

        // 5. 刪除舊 index.json → 改名
        if (currentIndex is not null)
        {
            await api.DeleteAssetAsync(currentIndex.Id, cancellationToken).ConfigureAwait(false);
        }

        await api.RenameAssetAsync(next.Id, RegistryIndex.FileName, cancellationToken).ConfigureAwait(false);
        return IndexWriteOutcome.Written;
    }

    public Task<IAsyncDisposable> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.FromResult<IAsyncDisposable>(NoLock.Instance);

    public static string Token(GitHubAsset asset) => $"{asset.Id}:{asset.UpdatedAt}";

    private sealed class NoLock : IAsyncDisposable
    {
        public static readonly NoLock Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
