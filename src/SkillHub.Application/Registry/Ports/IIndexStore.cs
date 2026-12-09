namespace SkillHub.Application.Registry.Ports;

/// <summary>讀到的 index.json 與版本標記；不存在時兩者皆為 null。</summary>
public sealed record IndexSnapshot(byte[]? Content, string? VersionToken)
{
    public static IndexSnapshot Missing { get; } = new(null, null);
}

public enum IndexWriteOutcome
{
    Written,

    /// <summary>寫入前再讀一次版本標記，與預期不同（別人先寫了），這次沒有寫入。</summary>
    Conflict,
}

/// <summary>
/// index.json 的存放處（data-model IndexStore、research R6、R18）。
/// <see cref="AcquireAsync"/>：本機檔案版以獨占 FileStream 實作；GitHub 版由 workflow concurrency group 負責，回傳不做事的鎖。
/// </summary>
public interface IIndexStore
{
    Task<IndexSnapshot> ReadAsync(CancellationToken cancellationToken);

    /// <param name="expectedToken">讀取時的版本標記（index 不存在時為 null）。</param>
    Task<IndexWriteOutcome> WriteAsync(byte[] content, string? expectedToken, CancellationToken cancellationToken);

    /// <summary>取得寫入鎖；逾時丟出 <see cref="IndexLockTimeoutException"/>。</summary>
    Task<IAsyncDisposable> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

public sealed class IndexLockTimeoutException(TimeSpan timeout) : Exception($"等待 index.json 寫入鎖超過 {timeout.TotalMinutes:0.##} 分鐘")
{
    public TimeSpan Timeout { get; } = timeout;
}
