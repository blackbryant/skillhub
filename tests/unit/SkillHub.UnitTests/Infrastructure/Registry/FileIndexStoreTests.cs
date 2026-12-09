using System.Security.Cryptography;
using SkillHub.Application.Registry.Ports;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.UnitTests.Infrastructure.Registry;

// T068：不存在時讀回 (null, null)；版本標記＝sha256；標記不符 → Conflict；AcquireAsync 逾時丟出可辨識的例外
public sealed class FileIndexStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "skillhub-index-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_index_reads_as_null()
    {
        var snapshot = await new FileIndexStore(_directory).ReadAsync(CancellationToken.None);
        Assert.Null(snapshot.Content);
        Assert.Null(snapshot.VersionToken);
    }

    [Fact]
    public async Task Token_is_sha256_of_content()
    {
        var store = new FileIndexStore(_directory);
        Assert.Equal(IndexWriteOutcome.Written, await store.WriteAsync([1, 2, 3], null, CancellationToken.None));
        var snapshot = await store.ReadAsync(CancellationToken.None);
        Assert.Equal([1, 2, 3], snapshot.Content);
        Assert.Equal(Convert.ToHexString(SHA256.HashData([1, 2, 3])).ToLowerInvariant(), snapshot.VersionToken);
    }

    [Fact]
    public async Task Stale_token_is_conflict_and_does_not_write()
    {
        var store = new FileIndexStore(_directory);
        await store.WriteAsync([1], null, CancellationToken.None);
        Assert.Equal(IndexWriteOutcome.Conflict, await store.WriteAsync([2], null, CancellationToken.None));
        Assert.Equal(IndexWriteOutcome.Conflict, await store.WriteAsync([2], "0000", CancellationToken.None));
        Assert.Equal([1], (await store.ReadAsync(CancellationToken.None)).Content);
    }

    [Fact]
    public async Task No_temporary_files_are_left()
    {
        var store = new FileIndexStore(_directory);
        await store.WriteAsync([1], null, CancellationToken.None);
        Assert.Equal(["index.json"], Directory.GetFiles(_directory).Select(Path.GetFileName).Where(n => n != "index.lock"));
    }

    [Fact]
    public async Task Lock_is_exclusive_and_times_out()
    {
        var store = new FileIndexStore(_directory);
        await using (await store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None))
        {
            var ex = await Assert.ThrowsAsync<IndexLockTimeoutException>(() => new FileIndexStore(_directory).AcquireAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None));
            Assert.Equal(TimeSpan.FromMilliseconds(100), ex.Timeout);
        }

        await using (await store.AcquireAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None))
        {
        }
    }

    [Fact]
    public async Task Waiter_gets_lock_after_release()
    {
        var store = new FileIndexStore(_directory);
        var held = await store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None);
        var waiter = store.AcquireAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
        await Task.Delay(100);
        Assert.False(waiter.IsCompleted);
        await held.DisposeAsync();
        await using var second = await waiter;
    }
}
