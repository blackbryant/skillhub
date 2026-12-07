using SkillHub.Application.Registry;
using SkillHub.Registry.Cli.Adapters;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T011：GitCli 對真的 git 執行（research R2、R11）
public sealed class GitCliTests : IDisposable
{
    private readonly TempGitRepo _repo = new();

    public void Dispose() => _repo.Dispose();

    private GitCli Git => new(_repo.Root);

    [Fact]
    public async Task GetChanges_reports_added_modified_deleted_and_splits_renames()
    {
        _repo.Write("skills/a/SKILL.md", "a1").Write("skills/b/SKILL.md", "b1").Write("skills/c/old.txt", "same content for rename detection\n");
        var baseSha = _repo.Commit("base");
        _repo.Write("skills/a/SKILL.md", "a2").Delete("skills/b/SKILL.md").Write("skills/d/SKILL.md", "d1").Move("skills/c/old.txt", "skills/c/new.txt");
        var headSha = _repo.Commit("head");

        var changes = await Git.GetChangesAsync(baseSha, headSha, CancellationToken.None);

        Assert.Equal(
            ["M skills/a/SKILL.md", "D skills/b/SKILL.md", "A skills/c/new.txt", "D skills/c/old.txt", "A skills/d/SKILL.md"],
            changes.Select(c => $"{c.Status.ToString()[0]} {c.Path}").OrderBy(s => s[2..], StringComparer.Ordinal));
    }

    [Fact]
    public async Task MergeBase_and_IsAncestor()
    {
        _repo.Write("a.txt", "1");
        var root = _repo.Commit("root");
        _repo.Git("checkout", "-q", "-b", "feature");
        _repo.Write("b.txt", "2");
        var feature = _repo.Commit("feature");
        _repo.Git("checkout", "-q", "main");
        _repo.Write("c.txt", "3");
        var main = _repo.Commit("main");

        Assert.Equal(root, await Git.MergeBaseAsync(main, feature, CancellationToken.None));
        Assert.True(await Git.IsAncestorAsync(root, feature, CancellationToken.None));
        Assert.False(await Git.IsAncestorAsync(feature, main, CancellationToken.None));
        Assert.Equal(main, await Git.ResolveCommitAsync("main", CancellationToken.None));
    }

    [Fact]
    public async Task ReadFileAt_returns_bytes_or_null()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0x00, 0x0D, 0x0A, 0xFF };
        _repo.WriteBytes("skills/中文 資料夾/data.bin", bytes);
        var first = _repo.Commit();
        _repo.WriteBytes("skills/中文 資料夾/data.bin", [1]);
        _repo.Commit();

        Assert.Equal(bytes, await Git.ReadFileAtAsync(first, "skills/中文 資料夾/data.bin", CancellationToken.None));
        Assert.Null(await Git.ReadFileAtAsync(first, "skills/missing.txt", CancellationToken.None));
    }

    [Fact]
    public async Task ListFilesAt_lists_files_under_a_directory_recursively()
    {
        _repo.Write("skills/team a/pr-check/SKILL.md", "x").Write("skills/team a/pr-check/scripts/run.ps1", "y").Write("skills/other/SKILL.md", "z").Write("README.md", "r");
        var sha = _repo.Commit();

        var files = await Git.ListFilesAtAsync(sha, "skills/team a", CancellationToken.None);
        var all = await Git.ListFilesAtAsync(sha, "", CancellationToken.None);

        Assert.Equal(["skills/team a/pr-check/SKILL.md", "skills/team a/pr-check/scripts/run.ps1"], files);
        Assert.Equal(4, all.Count);
        Assert.Empty(await Git.ListFilesAtAsync(sha, "nope", CancellationToken.None));
    }

    [Fact]
    public async Task Failures_throw_with_command_name()
    {
        _repo.Write("a.txt", "1");
        _repo.Commit();

        var ex = await Assert.ThrowsAsync<GitCommandException>(() => Git.MergeBaseAsync("no-such-ref", "HEAD", CancellationToken.None));

        Assert.Contains("merge-base", ex.Message, StringComparison.Ordinal);
        Assert.NotEqual(0, ex.ExitCode);
    }

    [Fact]
    public async Task Changes_with_unicode_paths_are_not_quoted()
    {
        var b = _repo.Write("x.txt", "1").Commit();
        var h = _repo.Write("skills/日誌 去識別化/SKILL.md", "1").Commit();

        var changes = await Git.GetChangesAsync(b, h, CancellationToken.None);

        Assert.Equal("skills/日誌 去識別化/SKILL.md", Assert.Single(changes).Path);
        Assert.Equal(RepoChangeStatus.Added, changes[0].Status);
    }
}
