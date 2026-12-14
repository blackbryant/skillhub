using SkillHub.Domain.Installer;

namespace SkillHub.Application.Installer.Ports;

/// <summary>repo 根目錄與實際的 Git 資料夾（worktree 時由 <c>.git</c> 檔案的 <c>gitdir:</c> 指出）。</summary>
public sealed record RepoLocation(string Root, string GitDir);

/// <summary>找 repo 根目錄（contracts/cli-installer.md §2 步驟 2）。</summary>
public interface IRepoLocator
{
    RepoLocation? Locate(string startDirectory);
}

/// <summary>
/// 專案與交易資料夾的檔案操作（完整路徑）。只有安裝器需要的最小集合；沒有任何執行程式的能力。
/// </summary>
public interface IProjectFileSystem
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>檔案不存在時回傳 null。</summary>
    Task<byte[]?> ReadAllBytesAsync(string path, CancellationToken cancellationToken);

    /// <summary>建立或覆寫檔案（父資料夾必須存在），寫入後落盤。</summary>
    Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken);

    void MoveFile(string source, string destination, bool overwrite);

    void DeleteFile(string path);

    /// <summary>建立資料夾（含不存在的上層）。</summary>
    void CreateDirectory(string path);

    /// <summary>刪除空資料夾。</summary>
    void DeleteEmptyDirectory(string path);

    /// <summary>刪除整個資料夾（只用在 <c>.git/skillhub/tx-*</c>）。</summary>
    void DeleteDirectoryTree(string path);

    /// <summary>資料夾中的項目名稱（檔案與子資料夾）。</summary>
    IReadOnlyList<string> ListEntries(string path);

    /// <summary>符合樣式的子資料夾完整路徑。</summary>
    IReadOnlyList<string> GetDirectories(string path, string searchPattern);

    /// <summary>存在且是符號連結或 junction（reparse point）。</summary>
    bool IsLink(string path);
}

/// <summary>寫入鎖（research R9）。拿不到時回傳 null（SH-E018）。</summary>
public interface IWriteLock
{
    Task<IDisposable?> TryAcquireAsync(string gitDir, CancellationToken cancellationToken);
}

public enum RegistryFetchStatus
{
    Ok,
    NotFound,
    NotAllowed,
    TooLarge,
    Failed,
}

/// <summary>HTTP 取得的結果。<see cref="Reason"/> 只含主機名稱與狀態，不含含簽章的網址或 Token。</summary>
public sealed record RegistryFetch(RegistryFetchStatus Status, byte[]? Content, string? Reason)
{
    public static RegistryFetch Ok(byte[] content) => new(RegistryFetchStatus.Ok, content, null);
}

/// <summary>Registry 的 HTTP 存取（research R5）：逐次轉址檢查、重試、逾時、大小上限。</summary>
public interface IRegistryClient
{
    Task<RegistryFetch> GetIndexAsync(RegistrySource source, CancellationToken cancellationToken);

    Task<RegistryFetch> GetPackageAsync(RegistrySource source, Uri url, long expectedSize, CancellationToken cancellationToken);
}

/// <summary>
/// <c>auth: github</c> 的 Token 來源（research R6）。Token 只存在記憶體，不寫入日誌、錯誤訊息、稽核或快取。
/// 沒有 Token 時回傳 null（公開 Registry 照常可用）。
/// </summary>
public interface IGitHubTokenSource
{
    Task<string?> GetTokenAsync(CancellationToken cancellationToken);
}

public sealed record CachedIndex(byte[] Content, DateTimeOffset FetchedAt);

/// <summary>index 快取（contracts/config-and-network.md §5）。</summary>
public interface IIndexCache
{
    Task<CachedIndex?> LoadAsync(RegistrySource source, CancellationToken cancellationToken);

    /// <summary>只在新 index 通過檢查後呼叫（FR-008：損毀的 index 不覆寫有效快取）。</summary>
    Task SaveAsync(RegistrySource source, byte[] content, DateTimeOffset fetchedAt, CancellationToken cancellationToken);
}

/// <summary>套件快取，以 sha256 為檔名；讀出時由呼叫端重新驗證。</summary>
public interface IPackageCache
{
    Task<byte[]?> LoadAsync(RegistrySource source, string sha256, CancellationToken cancellationToken);

    Task SaveAsync(RegistrySource source, string sha256, byte[] content, CancellationToken cancellationToken);

    Task DeleteAsync(RegistrySource source, string sha256, CancellationToken cancellationToken);
}

/// <summary>稽核紀錄的一筆（contracts/config-and-network.md §6）。</summary>
public sealed record AuditEntry(
    DateTimeOffset Time,
    string Command,
    string? Repo,
    string? Skill,
    string? Cli,
    string? Mode,
    string? FromVersion,
    string? ToVersion,
    string? Registry,
    string? PackageSha256,
    string Result,
    string? Code,
    bool Force,
    string Tool);

public interface IAuditLog
{
    /// <summary>寫入失敗回傳 false（SH-W006），不擲出例外。</summary>
    Task<bool> AppendAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken);
}

/// <summary>一層設定檔：顯示用路徑與內容（不存在為 null）。</summary>
public sealed record ConfigFile(string DisplayPath, byte[]? Content);

public sealed record ConfigFiles(ConfigFile Org, ConfigFile User, ConfigFile? Project);

/// <summary>三層設定檔（contracts/config-and-network.md §1）。<paramref name="repoRoot"/> 為 null 時沒有專案層。</summary>
public interface IConfigSource
{
    Task<ConfigFiles> ReadAsync(string? repoRoot, CancellationToken cancellationToken);
}

/// <summary>解開的套件：項目清單與檔案內容（以實際讀到的位元組計算上限，research R7）。</summary>
public sealed record PackageArchive(IReadOnlyList<PackageEntry> Entries, IReadOnlyDictionary<string, byte[]> Files);

public interface IPackageArchiveReader
{
    /// <summary>不合法或超過上限時回傳 Error（SH-E003 的原因）。</summary>
    (PackageArchive? Archive, string? Error) Read(byte[] zip);
}
