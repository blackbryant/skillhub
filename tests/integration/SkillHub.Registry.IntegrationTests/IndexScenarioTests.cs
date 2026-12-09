using System.Text;
using System.Text.Json;
using SkillHub.Domain.Registry;
using SkillHub.Registry.Cli;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T072：3 份種子樣本 record（pr-check 1.2.0、1.3.0）→ index --store 符合 US3-AS1；下架 US3-AS3；stale US3-AS2；重產相同 US3-AS4
public sealed class IndexScenarioTests : IDisposable
{
    private readonly PublishRepo _repo = new();

    public IndexScenarioTests()
    {
        var store = _repo.ReleaseStore;
        StoreSeeder.PublishAsync(store, StoreSeeder.Record("pr-check", "1.2.0", "2026-11-20T02:00:00Z", "提交 PR 前檢查（舊）")).GetAwaiter().GetResult();
        StoreSeeder.PublishAsync(store, StoreSeeder.Record("pr-check", "1.3.0", "2026-12-04T08:15:00Z", "提交 PR 前檢查")).GetAwaiter().GetResult();
        StoreSeeder.PublishAsync(store, StoreSeeder.Record("log-redact", "1.0.0", "2026-10-01T00:00:00Z", owner: "@example-org/dev-team-b")).GetAwaiter().GetResult();
        StoreSeeder.PublishAsync(store, StoreSeeder.Record("gherkin-to-tests", "1.0.0", "2026-06-01T00:00:00Z", owner: "@example-org/qa-team")).GetAwaiter().GetResult();
        StoreSeeder.PublishAsync(store, StoreSeeder.Record("draft-only", "1.0.0", "2026-12-01T00:00:00Z"), makePublic: false).GetAwaiter().GetResult();
    }

    public void Dispose() => _repo.Dispose();

    private static JsonElement Skill(JsonDocument index, string name) =>
        index.RootElement.GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);

    [Fact]
    public async Task Index_lists_public_releases_sorted()
    {
        var result = await _repo.IndexAsync("--as-of", "2026-12-04");
        Assert.True(result.ExitCode == RegistryExitCodes.Success, result.Stdout + result.Stderr);
        Assert.Contains("index.json 已更新", result.Stdout, StringComparison.Ordinal);

        var bytes = _repo.IndexBytes()!;
        Assert.Equal(await StoreSeeder.ExpectedIndexAsync(_repo.ReleaseStore, null, new DateOnly(2026, 12, 4)), bytes);
        using var index = JsonDocument.Parse(bytes);
        Assert.Equal(["gherkin-to-tests", "log-redact", "pr-check"], index.RootElement.GetProperty("skills").EnumerateArray().Select(s => s.GetProperty("name").GetString()));
        var prCheck = Skill(index, "pr-check");
        Assert.Equal("提交 PR 前檢查", prCheck.GetProperty("description").GetString());
        Assert.Equal(["1.2.0", "1.3.0"], prCheck.GetProperty("versions").EnumerateArray().Select(v => v.GetProperty("version").GetString()));
    }

    [Fact]
    public async Task Regenerating_with_same_as_of_is_byte_identical()
    {
        Assert.Equal(0, (await _repo.IndexAsync("--as-of", "2026-12-04")).ExitCode);
        var first = _repo.IndexBytes();
        var second = await _repo.IndexAsync("--as-of", "2026-12-04");
        Assert.Equal(0, second.ExitCode);
        Assert.Contains("index.json 沒有變更", second.Stdout, StringComparison.Ordinal);
        Assert.Equal(first, _repo.IndexBytes());
    }

    [Fact]
    public async Task Stale_flips_after_180_days()
    {
        // gherkin-to-tests 2026-06-01 發佈：180 天＝2026-11-28
        await _repo.IndexAsync("--as-of", "2026-11-28");
        using (var index = JsonDocument.Parse(_repo.IndexBytes()!))
        {
            Assert.False(Skill(index, "gherkin-to-tests").GetProperty("stale").GetBoolean());
        }

        await _repo.IndexAsync("--as-of", "2026-11-29");
        using (var index = JsonDocument.Parse(_repo.IndexBytes()!))
        {
            Assert.True(Skill(index, "gherkin-to-tests").GetProperty("stale").GetBoolean());
            Assert.False(Skill(index, "pr-check").GetProperty("stale").GetBoolean());
        }
    }

    [Fact]
    public async Task Deprecation_on_main_marks_version_and_keeps_zip()
    {
        var deprecations = DeprecationLedger.Serialize([new Deprecation("pr-check", "1.3.0", "腳本會刪除錯誤的暫存資料夾，請改用 1.3.1", DeterministicJson.ParseUtc("2026-12-20T03:00:00Z")!.Value)]);
        _repo.Repo.WriteBytes(DeprecationLedger.FilePath, deprecations);
        _repo.Repo.Commit("deprecate");

        var result = await _repo.IndexAsync("--as-of", "2026-12-21");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(await StoreSeeder.ExpectedIndexAsync(_repo.ReleaseStore, deprecations, new DateOnly(2026, 12, 21)), _repo.IndexBytes());
        using var index = JsonDocument.Parse(_repo.IndexBytes()!);
        var version = Skill(index, "pr-check").GetProperty("versions")[1];
        Assert.True(version.GetProperty("deprecated").GetBoolean());
        Assert.Equal("腳本會刪除錯誤的暫存資料夾，請改用 1.3.1", version.GetProperty("deprecation").GetProperty("reason").GetString());
        Assert.Equal("提交 PR 前檢查（舊）", Skill(index, "pr-check").GetProperty("description").GetString());
        Assert.True(File.Exists(Path.Combine(_repo.ReleaseDirectory("pr-check@1.3.0"), "pr-check-1.3.0-claude.zip")));
    }

    [Fact]
    public async Task Empty_store_writes_empty_skills()
    {
        using var empty = new PublishRepo();
        var result = await empty.IndexAsync("--as-of", "2026-12-04");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("{\n  \"schemaVersion\": \"1.0\",\n  \"asOf\": \"2026-12-04\",\n  \"staleAfterDays\": 180,\n  \"skills\": []\n}\n", Encoding.UTF8.GetString(empty.IndexBytes()!));
    }

    [Fact]
    public async Task Corrupt_record_is_E328_exit_31_and_index_unchanged()
    {
        await _repo.IndexAsync("--as-of", "2026-12-04");
        var before = _repo.IndexBytes();
        File.WriteAllText(Path.Combine(_repo.ReleaseDirectory("log-redact@1.0.0"), ReleaseRecord.FileName), "{}");

        var result = await _repo.IndexAsync("--as-of", "2026-12-05");
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains("SH-E328", result.Stdout, StringComparison.Ordinal);
        Assert.Equal(before, _repo.IndexBytes());
    }
}
