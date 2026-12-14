using System.Text;
using SkillHub.Application.Installer;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Installer;

// 004 T016：每個步驟各注入一次失敗 → 完全復原且 tx-* 被刪除；殘留日誌 → 下次先復原（SH-W012）
public class TransactionRunnerTests
{
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    private static InMemoryProjectFileSystem Seeded()
    {
        var fs = new InMemoryProjectFileSystem();
        fs.Put("AGENTS.md", "# 原本\n");
        fs.Put("skillhub.lock.json", "{ \"old\": true }\n");
        fs.Put(".agents/skills/shared/SKILL.md", "共用檔\n");
        fs.Put(".claude/skills/gone/SKILL.md", "要刪除的檔\n");
        return fs;
    }

    private static List<FileChange> Changes() =>
    [
        FileChange.MakeDirectory(".claude/skills/pr-check"),
        FileChange.MakeDirectory(".claude/skills/pr-check/scripts"),
        FileChange.Write(".claude/skills/pr-check/SKILL.md", B("新 SKILL\n")),
        FileChange.Write(".claude/skills/pr-check/scripts/check.ps1", B("Write-Host 1\n")),
        FileChange.Write(".agents/skills/shared/SKILL.md", B("覆寫共用檔\n")),
        FileChange.Write("AGENTS.md", B("# 改過\n")),
        FileChange.Delete(".claude/skills/gone/SKILL.md"),
        FileChange.RemoveDirectory(".claude/skills/gone"),
        FileChange.Write("skillhub.lock.json", B("{ \"new\": true }\n")),
    ];

    [Fact]
    public async Task Applies_all_changes_and_cleans_up()
    {
        var fs = Seeded();

        var result = await new TransactionRunner(fs).ApplyAsync(fs.Repo, Changes(), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("新 SKILL\n", fs.Text(".claude/skills/pr-check/SKILL.md"));
        Assert.Equal("# 改過\n", fs.Text("AGENTS.md"));
        Assert.Null(fs.Text(".claude/skills/gone/SKILL.md"));
        Assert.False(fs.DirectoryExists(fs.Full(".claude/skills/gone")));
        Assert.Empty(fs.GetDirectories(fs.Root + "/.git/skillhub", "tx-*"));
    }

    [Fact]
    public async Task Failure_at_every_mutation_rolls_back_completely()
    {
        // 先數出成功時的寫入類操作次數
        var probe = Seeded();
        var before = probe.Snapshot();
        await new TransactionRunner(probe).ApplyAsync(probe.Repo, Changes(), CancellationToken.None);
        var total = probe.MutationCount;
        Assert.True(total > Changes().Count);

        for (var n = 1; n <= total; n++)
        {
            var fs = Seeded();
            var baseline = fs.MutationCount;
            fs.FailOnMutation = baseline + n;

            var result = await new TransactionRunner(fs).ApplyAsync(fs.Repo, Changes(), CancellationToken.None);

            if (result.Succeeded)
            {
                // 失敗注入在提交點之後（刪除日誌／交易資料夾）：變更已完成，不能半套
                Assert.Equal("新 SKILL\n", fs.Text(".claude/skills/pr-check/SKILL.md"));
                continue;
            }

            Assert.True(before == fs.Snapshot(), $"第 {n} 次寫入失敗後沒有完全復原：\n{fs.Snapshot()}");
            Assert.Empty(fs.GetDirectories(fs.Root + "/.git/skillhub", "tx-*"));
            Assert.Equal("共用檔\n", fs.Text(".agents/skills/shared/SKILL.md"));
            Assert.Equal("{ \"old\": true }\n", fs.Text("skillhub.lock.json"));
        }
    }

    [Fact]
    public async Task Failure_reports_the_relative_path()
    {
        var fs = Seeded();
        // 目標資料夾不存在 → DirectoryNotFoundException（IOException）
        List<FileChange> changes = [FileChange.Write("missing/dir/file.md", B("x"))];

        var result = await new TransactionRunner(fs).ApplyAsync(fs.Repo, changes, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("missing/dir/file.md", result.FailedPath);
        Assert.NotNull(result.Reason);
    }

    [Fact]
    public async Task Leftover_journal_is_recovered_on_next_run()
    {
        // 程序在套用中途被中止：日誌已寫好、部分步驟已套用，runner 沒有機會復原
        var fs = Seeded();
        var before = fs.Snapshot();
        var tx = fs.Root + "/.git/skillhub/tx-crash";
        fs.PutBytes(".git/skillhub/tx-crash/backup/2", fs.Files[fs.Full("AGENTS.md")]);
        fs.CreateDirectory(tx + "/new");
        fs.CreateDirectory(fs.Full(".claude/skills/pr-check"));
        fs.Put(".claude/skills/pr-check/SKILL.md", "新 SKILL\n");
        fs.Put("AGENTS.md", "# 改了一半\n");
        fs.Put(".git/skillhub/tx-crash/journal.json", $$"""
            { "version": 1, "steps": [
              { "kind": "mkdir", "path": ".claude/skills/pr-check", "staged": null, "backup": null },
              { "kind": "write", "path": ".claude/skills/pr-check/SKILL.md", "staged": "{{tx}}/new/1", "backup": null },
              { "kind": "write", "path": "AGENTS.md", "staged": "{{tx}}/new/2", "backup": "{{tx}}/backup/2" },
              { "kind": "delete", "path": ".claude/skills/gone/SKILL.md", "staged": null, "backup": "{{tx}}/backup/3" }
            ] }
            """);
        Assert.NotEqual(before, fs.Snapshot());

        var recovered = await new TransactionRunner(fs).RecoverAsync(fs.Repo, CancellationToken.None);

        Assert.Equal(1, recovered);
        Assert.Equal(before, fs.Snapshot());
        Assert.Empty(fs.GetDirectories(fs.Root + "/.git/skillhub", "tx-*"));
        Assert.Equal(0, await new TransactionRunner(fs).RecoverAsync(fs.Repo, CancellationToken.None));
    }

    [Fact]
    public async Task Recover_without_work_area_returns_zero()
    {
        var fs = new InMemoryProjectFileSystem();

        Assert.Equal(0, await new TransactionRunner(fs).RecoverAsync(fs.Repo, CancellationToken.None));
    }

    [Fact]
    public async Task Tx_folder_without_journal_is_deleted_without_recovery()
    {
        var fs = new InMemoryProjectFileSystem();
        fs.PutBytes(".git/skillhub/tx-orphan/new/0", B("x"));

        Assert.Equal(0, await new TransactionRunner(fs).RecoverAsync(fs.Repo, CancellationToken.None));
        Assert.Empty(fs.GetDirectories(fs.Root + "/.git/skillhub", "tx-*"));
    }

    [Fact]
    public async Task Journal_with_escaping_path_is_ignored()
    {
        var fs = new InMemoryProjectFileSystem();
        fs.Put("outside.txt", "keep");
        fs.Put(".git/skillhub/tx-bad/journal.json", """{ "version": 1, "steps": [ { "kind": "write", "path": "../outside.txt", "staged": null, "backup": null } ] }""");

        Assert.Equal(0, await new TransactionRunner(fs).RecoverAsync(fs.Repo, CancellationToken.None));
        Assert.Equal("keep", fs.Text("outside.txt"));
    }

    [Fact]
    public async Task Cancellation_rolls_back_and_rethrows()
    {
        var fs = Seeded();
        var before = fs.Snapshot();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new TransactionRunner(fs).ApplyAsync(fs.Repo, Changes(), cts.Token));
        Assert.Equal(before, fs.Snapshot());
    }
}
