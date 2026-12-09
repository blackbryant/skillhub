using System.Text.Json;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.Infrastructure.Registry;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T071（FR-020，QA 提醒 3）：同一個 FileIndexStore／FileReleaseStore 上的並行寫入。每個情境的最終 index.json 包含所有已完成的變更且通過不變條件
public sealed class ConcurrentIndexWriteTests : IDisposable
{
    private static readonly DateOnly AsOf = new(2026, 12, 4);

    private readonly PublishRepo _repo = new("pr-check", "log-redact", "gherkin-to-tests");

    public void Dispose() => _repo.Dispose();

    private static string[] Versions(byte[] index, string name)
    {
        using var json = JsonDocument.Parse(index);
        return json.RootElement.GetProperty("skills").EnumerateArray()
            .Where(s => s.GetProperty("name").GetString() == name)
            .SelectMany(s => s.GetProperty("versions").EnumerateArray().Select(v => v.GetProperty("version").GetString()!))
            .ToArray();
    }

    /// <summary>草稿已上傳的寫入者：公開 Release，再於鎖內更新 index（等同 publish 步驟 8）。</summary>
    private async Task<IndexUpdateResult> PublishAndIndexAsync(ReleaseRecord record, TimeSpan? lockTimeout = null)
    {
        var releases = _repo.ReleaseStore;
        await StoreSeeder.PublishAsync(releases, record, makePublic: false);
        var store = _repo.IndexStore;
        await using var gate = await store.AcquireAsync(lockTimeout ?? TimeSpan.FromMinutes(1), CancellationToken.None);
        await releases.PublishAsync(record.Tag, CancellationToken.None);
        return await StoreSeeder.Updater(releases, store).UpdateHoldingLockAsync(AsOf, CancellationToken.None);
    }

    [Fact]
    public async Task Two_skills_published_at_the_same_time_both_end_up_in_index()
    {
        _repo.Tag("pr-check@1.0.0").Tag("log-redact@1.0.0");
        var results = await Task.WhenAll(_repo.PublishAsync("pr-check@1.0.0"), _repo.PublishAsync("log-redact@1.0.0"));

        Assert.All(results, r => Assert.True(r.ExitCode == 0, r.Stdout + r.Stderr));
        var index = _repo.IndexBytes()!;
        Assert.Equal(["1.0.0"], Versions(index, "pr-check"));
        Assert.Equal(["1.0.0"], Versions(index, "log-redact"));
    }

    [Fact]
    public async Task Publish_and_stale_recompute_at_the_same_time()
    {
        _repo.Tag("pr-check@1.0.0");
        await Task.WhenAll(_repo.PublishAsync("pr-check@1.0.0"), _repo.IndexAsync());
        Assert.Equal(["1.0.0"], Versions(_repo.IndexBytes()!, "pr-check"));
    }

    [Fact]
    public async Task Publish_and_deprecation_at_the_same_time()
    {
        _repo.Tag("pr-check@1.0.0");
        Assert.Equal(0, (await _repo.PublishAsync("pr-check@1.0.0")).ExitCode);

        _repo.Repo.WriteBytes(DeprecationLedger.FilePath, DeprecationLedger.Serialize([new Deprecation("pr-check", "1.0.0", "請改用新版", DeterministicJson.ParseUtc("2026-12-20T03:00:00Z")!.Value)]));
        _repo.Repo.Commit("deprecate");
        _repo.Tag("log-redact@1.0.0");
        var results = await Task.WhenAll(_repo.PublishAsync("log-redact@1.0.0"), _repo.IndexAsync());
        Assert.All(results, r => Assert.True(r.ExitCode == 0, r.Stdout + r.Stderr));

        // 最後一次寫入（不論哪一個）都從 main 讀到下架紀錄、從 store 讀到兩個 Release
        var index = _repo.IndexBytes()!;
        Assert.Equal(["1.0.0"], Versions(index, "log-redact"));
        using var json = JsonDocument.Parse(index);
        var prCheck = json.RootElement.GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "pr-check");
        Assert.True(prCheck.GetProperty("allDeprecated").GetBoolean());
    }

    [Fact]
    public async Task Ten_writers_in_parallel_lose_nothing()
    {
        var records = Enumerable.Range(0, 10).Select(i => StoreSeeder.Record($"skill-{i}", "1.0.0", "2026-12-01T00:00:00Z")).ToList();
        var results = await Task.WhenAll(records.Select(r => Task.Run(() => PublishAndIndexAsync(r))));

        Assert.All(results, r => Assert.NotEqual(IndexUpdateStatus.Failed, r.Status));
        Assert.Equal(await StoreSeeder.ExpectedIndexAsync(_repo.ReleaseStore, null, AsOf), _repo.IndexBytes());
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(["1.0.0"], Versions(_repo.IndexBytes()!, $"skill-{i}"));
        }
    }

    [Fact]
    public async Task Lock_timeout_is_E327_index_unchanged_and_rerun_succeeds()
    {
        await PublishAndIndexAsync(StoreSeeder.Record("first", "1.0.0", "2026-12-01T00:00:00Z"));
        var before = _repo.IndexBytes();

        var holder = await _repo.IndexStore.AcquireAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        var late = StoreSeeder.Record("late", "1.0.0", "2026-12-02T00:00:00Z");
        await StoreSeeder.PublishAsync(_repo.ReleaseStore, late);
        var timedOut = await StoreSeeder.Updater(_repo.ReleaseStore, _repo.IndexStore).RunAsync(AsOf, TimeSpan.FromMilliseconds(200), CancellationToken.None);

        Assert.Equal(ErrorCodes.IndexWriteConflict, Assert.Single(timedOut.Errors).Code);
        Assert.Equal(before, _repo.IndexBytes());
        await holder.DisposeAsync();

        var rerun = await StoreSeeder.Updater(_repo.ReleaseStore, _repo.IndexStore).RunAsync(AsOf, TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(IndexUpdateStatus.Written, rerun.Status);
        Assert.Equal(["1.0.0"], Versions(_repo.IndexBytes()!, "late"));
    }

    [Fact]
    public async Task Content_replaced_between_read_and_write_is_retried()
    {
        await PublishAndIndexAsync(StoreSeeder.Record("first", "1.0.0", "2026-12-01T00:00:00Z"));
        await StoreSeeder.PublishAsync(_repo.ReleaseStore, StoreSeeder.Record("second", "1.0.0", "2026-12-02T00:00:00Z"));

        var interfering = new InterferingStore(_repo.IndexStore, times: 1);
        var result = await StoreSeeder.Updater(_repo.ReleaseStore, interfering).RunAsync(AsOf, TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Equal(IndexUpdateStatus.Written, result.Status);
        Assert.Equal(2, interfering.Writes);
        Assert.Equal(await StoreSeeder.ExpectedIndexAsync(_repo.ReleaseStore, null, AsOf), _repo.IndexBytes());
    }

    [Fact]
    public async Task Three_consecutive_replacements_fail_with_E327()
    {
        await PublishAndIndexAsync(StoreSeeder.Record("first", "1.0.0", "2026-12-01T00:00:00Z"));
        await StoreSeeder.PublishAsync(_repo.ReleaseStore, StoreSeeder.Record("second", "1.0.0", "2026-12-02T00:00:00Z"));

        var result = await StoreSeeder.Updater(_repo.ReleaseStore, new InterferingStore(_repo.IndexStore, times: 3)).RunAsync(AsOf, TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(ErrorCodes.IndexWriteConflict, Assert.Single(result.Errors).Code);
    }

    /// <summary>寫入前先由「別人」改掉 index.json（前 <paramref name="times"/> 次）。</summary>
    private sealed class InterferingStore(FileIndexStore inner, int times) : IIndexStore
    {
        private int _remaining = times;

        public int Writes { get; private set; }

        public Task<IndexSnapshot> ReadAsync(CancellationToken cancellationToken) => inner.ReadAsync(cancellationToken);

        public async Task<IndexWriteOutcome> WriteAsync(byte[] content, string? expectedToken, CancellationToken cancellationToken)
        {
            Writes++;
            if (_remaining-- > 0)
            {
                var current = await inner.ReadAsync(cancellationToken);
                await inner.WriteAsync([.. current.Content ?? [], (byte)' '], current.VersionToken, cancellationToken);
            }

            return await inner.WriteAsync(content, expectedToken, cancellationToken);
        }

        public Task<IAsyncDisposable> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken) => inner.AcquireAsync(timeout, cancellationToken);
    }
}
