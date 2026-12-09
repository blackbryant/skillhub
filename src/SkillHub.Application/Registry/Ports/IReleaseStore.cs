namespace SkillHub.Application.Registry.Ports;

/// <summary>一個 Release 的狀態（data-model RegistryRelease）。</summary>
public sealed record StoredRelease(string Tag, bool IsDraft, IReadOnlyList<string> AssetNames);

/// <summary>
/// Skill Release 的存放處（research R4、R18）：GitHub Releases 或本機資料夾（<c>--dry-run --store</c>）。
/// draft Release 是發佈的暫存區；公開後即為「已發佈」（FR-014）。實作失敗時丟出 <see cref="RegistryStoreException"/>。
/// </summary>
public interface IReleaseStore
{
    /// <summary>套件下載網址的前綴（以 <c>/</c> 結尾），例如 <c>https://github.com/owner/repo/releases/download/</c>。</summary>
    string PackageUrlBase { get; }

    /// <summary>依 tag 取得 Release（含 draft）；不存在時為 null。</summary>
    Task<StoredRelease?> GetAsync(string tag, CancellationToken cancellationToken);

    /// <summary>所有<b>公開</b>的 Skill Release（tag 符合 <c>name@version</c>）的 <c>release-record.json</c> 內容。</summary>
    Task<IReadOnlyList<byte[]>> ReadPublishedRecordsAsync(CancellationToken cancellationToken);

    /// <summary>建立 draft Release；已有 draft 時清空它的資產（覆寫，US2-AS5）。</summary>
    Task CreateOrResetDraftAsync(string tag, string commit, bool prerelease, CancellationToken cancellationToken);

    Task UploadAsync(string tag, string assetName, byte[] content, CancellationToken cancellationToken);

    /// <summary>下載資產（含 draft）；不存在時為 null。</summary>
    Task<byte[]?> DownloadAsync(string tag, string assetName, CancellationToken cancellationToken);

    /// <summary>draft → 公開。</summary>
    Task PublishAsync(string tag, CancellationToken cancellationToken);

    /// <summary>公開 → draft（補償，research R4）。</summary>
    Task RevertToDraftAsync(string tag, CancellationToken cancellationToken);

    /// <summary>刪除 draft Release 與它的資產。</summary>
    Task DeleteDraftAsync(string tag, CancellationToken cancellationToken);
}

/// <summary>Release 或 index 存放處的操作失敗（訊息不含 Token、不含簽章網址）。</summary>
public sealed class RegistryStoreException(string message, Exception? inner = null) : Exception(message, inner);
