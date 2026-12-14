using System.IO.Compression;
using System.Text;
using System.Text.Json;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Infrastructure.Installer;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Infrastructure.Installer;

// 004 T017：寫入鎖
public sealed class FileWriteLockTests : IDisposable
{
    private readonly string _gitDir = Path.Combine(Path.GetTempPath(), "skillhub-lock-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_gitDir))
        {
            Directory.Delete(_gitDir, recursive: true);
        }
    }

    [Fact]
    public async Task Second_holder_times_out_without_real_waiting()
    {
        var time = new InstantTimeProvider();
        var first = await new FileWriteLock(time).TryAcquireAsync(_gitDir, CancellationToken.None);
        Assert.NotNull(first);

        var second = await new FileWriteLock(time).TryAcquireAsync(_gitDir, CancellationToken.None);

        Assert.Null(second);
        Assert.Equal(FileWriteLock.PollInterval, time.Delays.Distinct().Single());
        Assert.InRange(time.Delays.Count, 50, 51); // 10 秒 ÷ 200 ms
        first.Dispose();
    }

    [Fact]
    public async Task Lock_is_available_after_release_and_leaves_no_file()
    {
        var time = new InstantTimeProvider();
        var first = await new FileWriteLock(time).TryAcquireAsync(_gitDir, CancellationToken.None);
        first!.Dispose();

        var second = await new FileWriteLock(time).TryAcquireAsync(_gitDir, CancellationToken.None);

        Assert.NotNull(second);
        second.Dispose();
        Assert.False(File.Exists(Path.Combine(_gitDir, "skillhub", "write.lock")));
    }
}

// 004 T018：快取與稽核
public sealed class UserStoreTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "skillhub-home-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    private static readonly byte[] ValidIndex = Encoding.UTF8.GetBytes("""{ "schemaVersion": "1.0", "asOf": "2026-12-04", "staleAfterDays": 180, "skills": [] }""");

    private static AuditEntry Entry(string result = "installed", string? code = null) => new(
        new DateTimeOffset(2026, 12, 9, 20, 15, 0, TimeSpan.FromHours(8)),
        "install",
        "C:\\work\\repo",
        "pr-check",
        "claude",
        "native",
        null,
        "1.2.0",
        RegistrySource.Official.IndexUrl.AbsoluteUri,
        new string('a', 64),
        result,
        code,
        false,
        "skillhub/1.0.0");

    [Fact]
    public void Cache_directory_uses_name_and_url_hash()
    {
        var store = new UserStore(_home);

        Assert.Equal(Path.Combine(_home, "cache", RegistrySource.Official.CacheKey), store.CacheDirectory(RegistrySource.Official));
        Assert.Matches("^official-[0-9a-f]{12}$", RegistrySource.Official.CacheKey);
        Assert.NotEqual(RegistrySource.Official.CacheKey, (RegistrySource.Official with { IndexUrl = new Uri("https://github.com/a/b/releases/download/x/index.json") }).CacheKey);
    }

    [Fact]
    public async Task Index_cache_round_trips()
    {
        var store = new UserStore(_home);
        var at = new DateTimeOffset(2026, 12, 9, 20, 15, 0, TimeSpan.FromHours(8));

        await store.SaveAsync(RegistrySource.Official, ValidIndex, at, CancellationToken.None);
        var cached = await store.LoadAsync(RegistrySource.Official, CancellationToken.None);

        Assert.Equal(ValidIndex, cached!.Content);
        Assert.Equal(at, cached.FetchedAt);
    }

    [Fact]
    public async Task Invalid_index_never_replaces_the_cache()
    {
        var store = new UserStore(_home);
        await store.SaveAsync(RegistrySource.Official, ValidIndex, DateTimeOffset.UnixEpoch, CancellationToken.None);

        await store.SaveAsync(RegistrySource.Official, Encoding.UTF8.GetBytes("{ broken"), DateTimeOffset.UnixEpoch, CancellationToken.None);

        Assert.Equal(ValidIndex, (await store.LoadAsync(RegistrySource.Official, CancellationToken.None))!.Content);
    }

    [Fact]
    public async Task Tampered_index_cache_is_ignored()
    {
        var store = new UserStore(_home);
        await store.SaveAsync(RegistrySource.Official, ValidIndex, DateTimeOffset.UnixEpoch, CancellationToken.None);
        File.WriteAllText(Path.Combine(store.CacheDirectory(RegistrySource.Official), "index.json"), "{}");

        Assert.Null(await store.LoadAsync(RegistrySource.Official, CancellationToken.None));
    }

    [Fact]
    public async Task Package_cache_only_stores_matching_hash()
    {
        var store = new UserStore(_home);
        var content = new byte[] { 1, 2, 3 };
        var sha = Sha256Hex.Of(content);

        await store.SaveAsync(RegistrySource.Official, new string('0', 64), content, CancellationToken.None);
        await store.SaveAsync(RegistrySource.Official, sha, content, CancellationToken.None);

        Assert.Null(await store.LoadAsync(RegistrySource.Official, new string('0', 64), CancellationToken.None));
        Assert.Equal(content, await store.LoadAsync(RegistrySource.Official, sha, CancellationToken.None));
        Assert.Null(await store.LoadAsync(RegistrySource.Official, "../../escape", CancellationToken.None));
        await store.DeleteAsync(RegistrySource.Official, sha, CancellationToken.None);
        Assert.Null(await store.LoadAsync(RegistrySource.Official, sha, CancellationToken.None));
    }

    [Fact]
    public async Task Audit_lines_have_contract_fields_in_order()
    {
        var store = new UserStore(_home);

        Assert.True(await store.AppendAsync([Entry(), Entry("failed", "SH-E002")], CancellationToken.None));

        var lines = File.ReadAllLines(Path.Combine(_home, "audit", "audit-2026-12.jsonl"));
        Assert.Equal(2, lines.Length);
        var first = JsonDocument.Parse(lines[0]).RootElement;
        Assert.Equal(
            ["time", "command", "repo", "skill", "cli", "mode", "fromVersion", "toVersion", "registry", "packageSha256", "result", "code", "force", "tool"],
            first.EnumerateObject().Select(p => p.Name));
        Assert.Equal("2026-12-09T20:15:00+08:00", first.GetProperty("time").GetString());
        Assert.Equal("C:/work/repo", first.GetProperty("repo").GetString());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("fromVersion").ValueKind);
        Assert.Equal("SH-E002", JsonDocument.Parse(lines[1]).RootElement.GetProperty("code").GetString());
        Assert.DoesNotContain("token", lines[0], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("authorization", lines[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unwritable_audit_returns_false_without_throwing()
    {
        Directory.CreateDirectory(_home);
        File.WriteAllText(Path.Combine(_home, "audit"), "不是資料夾");

        Assert.False(await new UserStore(_home).AppendAsync([Entry()], CancellationToken.None));
    }
}

// 004 T012：ZipPackageReader 以實際讀到的位元組計算上限
public class ZipPackageReaderTests
{
    private static byte[] Zip(Action<ZipArchive> build)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            build(zip);
        }

        return buffer.ToArray();
    }

    private static void Add(ZipArchive zip, string name, byte[] content, int unixMode = 0)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        if (unixMode != 0)
        {
            entry.ExternalAttributes = unixMode << 16;
        }

        using var s = entry.Open();
        s.Write(content);
    }

    [Fact]
    public void Reads_files_directories_and_link_kinds()
    {
        var zip = Zip(z =>
        {
            Add(z, ".claude/skills/a/SKILL.md", [1]);
            z.CreateEntry(".claude/skills/a/dir/");
            Add(z, ".claude/skills/a/link", [2], 0xA1FF);
            Add(z, ".claude/skills/a/fifo", [3], 0x1000);
        });

        var (archive, error) = new ZipPackageReader().Read(zip);

        Assert.Null(error);
        Assert.Equal(
            [PackageEntryKind.File, PackageEntryKind.Directory, PackageEntryKind.SymbolicLink, PackageEntryKind.Other],
            archive!.Entries.Select(e => e.Kind));
        Assert.Equal([".claude/skills/a/SKILL.md"], archive.Files.Keys);
    }

    [Fact]
    public void Single_file_over_8_mib_is_rejected_by_actual_bytes()
    {
        // 高度可壓縮：zip 本身很小，解壓後超過上限
        var zip = Zip(z => Add(z, "big.bin", new byte[PackageEntryRules.MaxFileSize + 1]));

        var (_, error) = new ZipPackageReader().Read(zip);

        Assert.Contains("8 MiB", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Total_over_32_mib_is_rejected()
    {
        var zip = Zip(z =>
        {
            for (var i = 0; i < 5; i++)
            {
                Add(z, $"f{i}.bin", new byte[7L * 1024 * 1024]);
            }
        });

        Assert.Contains("32 MiB", new ZipPackageReader().Read(zip).Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Lying_header_size_never_yields_more_than_the_limit()
    {
        var zip = Zip(z => Add(z, "big.bin", new byte[PackageEntryRules.MaxFileSize + 10]));
        // 把中央目錄與本機標頭的「解壓後大小」改成 1：不論拒絕或截斷，讀出的內容都不會超過上限（不相信標頭，也不會被撐爆）
        PatchUncompressedSizes(zip, 1);

        var (archive, error) = new ZipPackageReader().Read(zip);

        Assert.True(error is not null || archive!.Files.Values.All(f => f.Length <= PackageEntryRules.MaxFileSize));
    }

    [Fact]
    public void Too_many_entries_are_rejected()
    {
        var zip = Zip(z =>
        {
            for (var i = 0; i <= PackageEntryRules.MaxEntries; i++)
            {
                z.CreateEntry($"e{i}/");
            }
        });

        Assert.Contains("1000", new ZipPackageReader().Read(zip).Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Garbage_is_not_a_zip() => Assert.Contains("zip", new ZipPackageReader().Read([1, 2, 3, 4]).Error, StringComparison.Ordinal);

    private static void PatchUncompressedSizes(byte[] zip, uint size)
    {
        for (var i = 0; i + 30 < zip.Length; i++)
        {
            if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 0x03 && zip[i + 3] == 0x04)
            {
                BitConverter.TryWriteBytes(zip.AsSpan(i + 22, 4), size);
            }
            else if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 0x01 && zip[i + 3] == 0x02)
            {
                BitConverter.TryWriteBytes(zip.AsSpan(i + 24, 4), size);
            }
        }
    }
}
