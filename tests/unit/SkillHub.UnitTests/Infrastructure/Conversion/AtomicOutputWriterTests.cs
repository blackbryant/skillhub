using System.Text;
using SkillHub.Domain.Conversion;
using SkillHub.Infrastructure.Conversion;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Infrastructure.Conversion;

// 002 T037：research R8 全有或全無寫入（FR-008、FR-011、US2-AS3、F4）
public class AtomicOutputWriterTests
{
    private static readonly string Out = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "skillhub-virtual-out"));

    private static readonly ManagedUnit[] Units =
    [
        new(".agents/skills/pr-check", ManagedUnitKind.Directory),
        new(".claude/skills/pr-check", ManagedUnitKind.Directory),
        new(".skillhub/agents-md/pr-check.md", ManagedUnitKind.File),
    ];

    private static readonly OutputFile[] Files =
    [
        File(".agents/skills/pr-check/SKILL.md", "agent new"),
        File(".agents/skills/pr-check/scripts/check.ps1", "script new"),
        File(".claude/skills/pr-check/SKILL.md", "claude new"),
        File(".claude/skills/pr-check/scripts/check.ps1", "script new"),
        File(".skillhub/agents-md/pr-check.md", "block new"),
    ];

    private static OutputFile File(string path, string content) => new(path, Encoding.UTF8.GetBytes(content));

    private static InMemoryOutputFileSystem NewFileSystem()
    {
        var fs = new InMemoryOutputFileSystem();
        fs.SeedDirectory(Path.GetDirectoryName(Out)!, fs.Now);
        return fs;
    }

    private static void SeedOldOutput(InMemoryOutputFileSystem fs)
    {
        fs.SeedFile(Path.Combine(Out, ".claude/skills/pr-check/SKILL.md"), "claude old");
        fs.SeedFile(Path.Combine(Out, ".claude/skills/pr-check/old-only.txt"), "removed on success");
        fs.SeedFile(Path.Combine(Out, ".agents/skills/pr-check/SKILL.md"), "agent old");
        fs.SeedFile(Path.Combine(Out, ".skillhub/agents-md/pr-check.md"), "block old");
        fs.SeedFile(Path.Combine(Out, ".claude/skills/other/SKILL.md"), "other skill");
        fs.SeedFile(Path.Combine(Out, "README.md"), "user file");
    }

    private static AtomicOutputWriter Writer(InMemoryOutputFileSystem fs) => new(fs, new FixedTime(fs.Now));

    private static async Task<int> SuccessfulMutationCount(Action<InMemoryOutputFileSystem> seed)
    {
        var fs = NewFileSystem();
        seed(fs);
        var outcome = await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);
        Assert.True(outcome.Succeeded);
        return fs.Mutations;
    }

    [Fact]
    public async Task Writes_every_file_and_leaves_no_staging()
    {
        var fs = NewFileSystem();

        var outcome = await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);

        Assert.True(outcome.Succeeded);
        Assert.Equal(
            Files.Select(f => f.RelativePath + "=" + Convert.ToBase64String(f.Content)).Order(StringComparer.Ordinal),
            fs.Snapshot(Out));
        Assert.False(fs.Exists(Path.Combine(Out, AtomicOutputWriter.StagingDirectoryName)));
    }

    [Fact]
    public async Task Failure_at_any_step_without_old_output_leaves_nothing_not_even_the_output_directory()
    {
        var total = await SuccessfulMutationCount(_ => { });
        Assert.True(total > 10);

        for (var n = 1; n <= total; n++)
        {
            var fs = NewFileSystem();
            fs.FailAt = n;

            var outcome = await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);

            if (outcome.Succeeded)
            {
                // 失敗發生在成功之後的清理步驟：清理是盡力而為，輸出已完整
                Assert.Equal(Files.Length, fs.Snapshot(Out).Count(e => !e.StartsWith(AtomicOutputWriter.StagingDirectoryName, StringComparison.Ordinal)));
                continue;
            }

            Assert.False(fs.Exists(Out), $"第 {n} 步失敗後輸出資料夾仍存在：{string.Join(", ", fs.Snapshot(Out))}");
        }
    }

    [Fact]
    public async Task Failure_at_any_step_with_old_output_restores_every_byte()
    {
        var total = await SuccessfulMutationCount(SeedOldOutput);

        for (var n = 1; n <= total; n++)
        {
            var fs = NewFileSystem();
            SeedOldOutput(fs);
            var before = fs.Snapshot(Out);
            fs.FailAt = n;

            var outcome = await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);

            if (!outcome.Succeeded)
            {
                Assert.Equal(before, fs.Snapshot(Out));
            }
        }
    }

    [Fact]
    public async Task Success_replaces_whole_units_and_keeps_everything_else()
    {
        var fs = NewFileSystem();
        SeedOldOutput(fs);

        await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);

        var after = fs.Snapshot(Out);
        Assert.DoesNotContain(after, e => e.StartsWith(".claude/skills/pr-check/old-only.txt", StringComparison.Ordinal));
        Assert.Contains(after, e => e.StartsWith(".claude/skills/other/SKILL.md=", StringComparison.Ordinal));
        Assert.Contains(after, e => e.StartsWith("README.md=", StringComparison.Ordinal));
        Assert.DoesNotContain(after, e => e.StartsWith(AtomicOutputWriter.StagingDirectoryName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Antigravity_only_leaves_the_codex_block_untouched()
    {
        var fs = NewFileSystem();
        SeedOldOutput(fs);
        var block = fs.Snapshot(Out).Single(e => e.StartsWith(".skillhub/agents-md/pr-check.md=", StringComparison.Ordinal));

        await Writer(fs).WriteAsync(Out, [Units[0]], Files.Take(2).ToList(), CancellationToken.None);

        Assert.Contains(block, fs.Snapshot(Out));
    }

    [Fact]
    public async Task Only_stale_staging_leftovers_are_removed()
    {
        var fs = NewFileSystem();
        var staging = Path.Combine(Out, AtomicOutputWriter.StagingDirectoryName);
        fs.SeedDirectory(Path.Combine(staging, "stale"), fs.Now - TimeSpan.FromHours(2));
        fs.SeedDirectory(Path.Combine(staging, "running"), fs.Now - TimeSpan.FromMinutes(10));

        await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);

        Assert.False(fs.DirectoryExists(Path.Combine(staging, "stale")));
        Assert.True(fs.DirectoryExists(Path.Combine(staging, "running")));
    }

    [Fact]
    public async Task Every_touched_path_is_inside_the_output_directory()
    {
        var fs = NewFileSystem();

        await Writer(fs).WriteAsync(Out, Units, Files, CancellationToken.None);

        var root = InMemoryOutputFileSystem.N(Out);
        Assert.All(fs.TouchedPaths, p => Assert.True(p == root || p.StartsWith(root + "/", StringComparison.Ordinal), p));
    }

    private sealed class FixedTime(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);
    }
}
