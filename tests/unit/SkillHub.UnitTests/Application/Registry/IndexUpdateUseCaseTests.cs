using System.Text;
using SkillHub.Application.Registry;
using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Index;
using SkillHub.UnitTests.TestSupport;
using static SkillHub.UnitTests.TestSupport.IndexSamples;

namespace SkillHub.UnitTests.Application.Registry;

// T069：內容沒變不寫入；Conflict 從讀來源重試、第 3 次仍衝突 → SH-E327；鎖逾時 → SH-E327；不變條件失敗 → SH-E328 且不寫入
public class IndexUpdateUseCaseTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 4);

    private readonly MemoryReleaseStore _releases = new MemoryReleaseStore().WithPublished(Record("pr-check", "1.2.0")).WithPublished(Record("pr-check", "1.3.0"));
    private readonly MemoryIndexStore _index = new();
    private byte[]? _deprecations;

    private IndexUpdateUseCase UseCase() =>
        new(_releases, _index, _ => Task.FromResult(_deprecations), TimeProvider.System);

    private Task<IndexUpdateResult> Run() => UseCase().RunAsync(AsOf, TimeSpan.FromMinutes(10), CancellationToken.None);

    [Fact]
    public async Task Writes_index_built_from_published_records()
    {
        var result = await Run();
        Assert.Equal(IndexUpdateStatus.Written, result.Status);
        Assert.Equal(1, _index.Writes);
        var text = Encoding.UTF8.GetString(_index.Content!);
        Assert.Contains("\"1.2.0\"", text, StringComparison.Ordinal);
        Assert.Contains("\"1.3.0\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Draft_releases_are_not_in_index()
    {
        _releases.Releases["pr-check@1.3.0"].Draft = true;
        await Run();
        Assert.DoesNotContain("\"1.3.0\"", Encoding.UTF8.GetString(_index.Content!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unchanged_content_is_not_written_again()
    {
        await Run();
        var second = await Run();
        Assert.Equal(IndexUpdateStatus.Unchanged, second.Status);
        Assert.Equal(1, _index.Writes);
    }

    [Fact]
    public async Task Empty_registry_writes_empty_skills()
    {
        _releases.Releases.Clear();
        var result = await Run();
        Assert.Equal(IndexUpdateStatus.Written, result.Status);
        Assert.Contains("\"skills\": []", Encoding.UTF8.GetString(_index.Content!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Conflict_is_retried_and_succeeds()
    {
        _index.ConflictsToInject = 2;
        var result = await Run();
        Assert.Equal(IndexUpdateStatus.Written, result.Status);
        Assert.Equal(1, _index.Writes);
    }

    [Fact]
    public async Task Third_conflict_fails_with_E327()
    {
        _index.ConflictsToInject = 3;
        var result = await Run();
        Assert.Equal(IndexUpdateStatus.Failed, result.Status);
        Assert.Equal(ErrorCodes.IndexWriteConflict, Assert.Single(result.Errors).Code);
        Assert.Equal(0, _index.Writes);
    }

    [Fact]
    public async Task Lock_timeout_fails_with_E327()
    {
        _index.LockTimesOut = true;
        var result = await Run();
        Assert.Equal(ErrorCodes.IndexWriteConflict, Assert.Single(result.Errors).Code);
        Assert.Null(_index.Content);
    }

    [Fact]
    public async Task Invalid_record_fails_with_E328_and_writes_nothing()
    {
        _releases.Releases["pr-check@1.3.0"].Assets[ReleaseRecord.FileName] = Encoding.UTF8.GetBytes("{\"schemaVersion\":\"1.0\"}");
        var result = await Run();
        Assert.Equal(ErrorCodes.IndexInvalid, Assert.Single(result.Errors).Code);
        Assert.Null(_index.Content);
    }

    [Fact]
    public async Task Invariant_violation_fails_with_E328_and_writes_nothing()
    {
        // 套件網址不是 GitHub Release（來源資料損毀的保護網）
        var bad = new MemoryReleaseStoreWithUrl("https://evil.example/");
        bad.WithPublished(Record("pr-check", "1.2.0"));
        var result = await new IndexUpdateUseCase(bad, _index, _ => Task.FromResult<byte[]?>(null), TimeProvider.System)
            .RunAsync(AsOf, TimeSpan.FromMinutes(1), CancellationToken.None);
        Assert.Equal(ErrorCodes.IndexInvalid, Assert.Single(result.Errors).Code);
        Assert.Null(_index.Content);
    }

    [Fact]
    public async Task Malformed_deprecations_fail_with_E328()
    {
        _deprecations = Encoding.UTF8.GetBytes("{");
        var result = await Run();
        Assert.Equal(ErrorCodes.IndexInvalid, Assert.Single(result.Errors).Code);
        Assert.Null(_index.Content);
    }

    [Fact]
    public async Task Deprecations_are_applied()
    {
        _deprecations = DeprecationLedger.Serialize([Deprecated("pr-check", "1.3.0", reason: "請改用 1.3.1")]);
        var result = await Run();
        Assert.True(result.Index!.Skills[0].Versions[1].Deprecated);
        Assert.Contains("請改用 1.3.1", Encoding.UTF8.GetString(_index.Content!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Store_write_failure_is_E327()
    {
        _index.FailWrite = true;
        var result = await Run();
        Assert.Equal(ErrorCodes.IndexWriteConflict, Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task AsOf_defaults_to_utc_today()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(-8)));
        var result = await new IndexUpdateUseCase(_releases, _index, _ => Task.FromResult<byte[]?>(null), time)
            .RunAsync(null, TimeSpan.FromMinutes(1), CancellationToken.None);
        Assert.Equal(new DateOnly(2027, 1, 1), result.Index!.AsOf);
    }

    private sealed class MemoryReleaseStoreWithUrl(string urlBase) : SkillHub.Application.Registry.Ports.IReleaseStore
    {
        private readonly MemoryReleaseStore _inner = new();

        public string PackageUrlBase => urlBase;

        public MemoryReleaseStoreWithUrl WithPublished(ReleaseRecord record)
        {
            _inner.WithPublished(record);
            return this;
        }

        public Task<SkillHub.Application.Registry.Ports.StoredRelease?> GetAsync(string tag, CancellationToken cancellationToken) => _inner.GetAsync(tag, cancellationToken);

        public Task<IReadOnlyList<byte[]>> ReadPublishedRecordsAsync(CancellationToken cancellationToken) => _inner.ReadPublishedRecordsAsync(cancellationToken);

        public Task CreateOrResetDraftAsync(string tag, string commit, bool prerelease, CancellationToken cancellationToken) => _inner.CreateOrResetDraftAsync(tag, commit, prerelease, cancellationToken);

        public Task UploadAsync(string tag, string assetName, byte[] content, CancellationToken cancellationToken) => _inner.UploadAsync(tag, assetName, content, cancellationToken);

        public Task<byte[]?> DownloadAsync(string tag, string assetName, CancellationToken cancellationToken) => _inner.DownloadAsync(tag, assetName, cancellationToken);

        public Task PublishAsync(string tag, CancellationToken cancellationToken) => _inner.PublishAsync(tag, cancellationToken);

        public Task RevertToDraftAsync(string tag, CancellationToken cancellationToken) => _inner.RevertToDraftAsync(tag, cancellationToken);

        public Task DeleteDraftAsync(string tag, CancellationToken cancellationToken) => _inner.DeleteDraftAsync(tag, cancellationToken);
    }
}
