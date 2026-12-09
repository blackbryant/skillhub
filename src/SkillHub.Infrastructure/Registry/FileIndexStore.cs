using System.Diagnostics;
using System.Security.Cryptography;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry.Index;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// 本機演練與測試用的 index.json 存放處（research R6）：<c>&lt;store&gt;/index.json</c>；
/// 寫入鎖＝以 <see cref="FileShare.None"/> 開啟 <c>&lt;store&gt;/index.lock</c>（跨行程有效）；版本標記＝內容的 sha256；
/// 寫入先寫暫存檔再 <see cref="File.Move(string, string, bool)"/> 覆蓋。
/// </summary>
public sealed class FileIndexStore : IIndexStore
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);

    private readonly string _directory;

    public FileIndexStore(string storeDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(storeDirectory);
        _directory = Path.GetFullPath(storeDirectory);
    }

    public string IndexPath => Path.Combine(_directory, RegistryIndex.FileName);

    private string LockPath => Path.Combine(_directory, "index.lock");

    public async Task<IndexSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(IndexPath))
        {
            return IndexSnapshot.Missing;
        }

        try
        {
            var content = await File.ReadAllBytesAsync(IndexPath, cancellationToken).ConfigureAwait(false);
            return new IndexSnapshot(content, Token(content));
        }
        catch (FileNotFoundException)
        {
            return IndexSnapshot.Missing;
        }
    }

    public async Task<IndexWriteOutcome> WriteAsync(byte[] content, string? expectedToken, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var current = await ReadAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(current.VersionToken, expectedToken, StringComparison.Ordinal))
        {
            return IndexWriteOutcome.Conflict;
        }

        Directory.CreateDirectory(_directory);
        var temp = Path.Combine(_directory, $"index.{Guid.NewGuid():N}.tmp");
        await File.WriteAllBytesAsync(temp, content, cancellationToken).ConfigureAwait(false);
        File.Move(temp, IndexPath, overwrite: true);
        return IndexWriteOutcome.Written;
    }

    public async Task<IAsyncDisposable> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_directory);
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new Lock(new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            }
            catch (IOException) when (stopwatch.Elapsed < timeout)
            {
                await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                throw new IndexLockTimeoutException(timeout);
            }
        }
    }

    public static string Token(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    private sealed class Lock(FileStream stream) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => stream.DisposeAsync();
    }
}
