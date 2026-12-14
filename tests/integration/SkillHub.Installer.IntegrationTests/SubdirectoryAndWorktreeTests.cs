using SkillHub.Domain.Model;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>T037：在 repo 子資料夾執行 → 寫到根目錄；在 worktree 中執行 → 交易與鎖在實際的 git-dir。非 Git repo → SH-E014。</summary>
public sealed class SubdirectoryAndWorktreeTests : IDisposable
{
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly TestRegistry _registry = new();
    private readonly InstallerHost _host;

    public SubdirectoryAndWorktreeTests()
    {
        _host = new InstallerHost(_registry.Http);
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
    }

    public void Dispose()
    {
        _host.Dispose();
        _repo.Dispose();
    }

    [Fact]
    public async Task Running_in_a_subdirectory_writes_to_the_repo_root()
    {
        var sub = _repo.Full("src/deep/folder");
        Directory.CreateDirectory(sub);

        var run = await _host.RunAsync(sub, "install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.True(_repo.Exists(".claude/skills/pr-check/SKILL.md"));
        Assert.True(_repo.Exists("skillhub.lock.json"));
        Assert.False(Directory.Exists(Path.Combine(sub, ".claude")));
    }

    [Fact]
    public async Task Running_in_a_worktree_uses_the_real_git_dir()
    {
        var worktree = _repo.CreateWorktree();
        var gitDir = TempGitRepo.Git(worktree, "rev-parse", "--absolute-git-dir").Trim();

        var run = await _host.RunAsync(worktree, "install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.True(File.Exists(Path.Combine(worktree, ".claude", "skills", "pr-check", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(worktree, ".git")), "worktree 的 .git 是檔案");
        Assert.True(Directory.Exists(Path.Combine(gitDir, "skillhub")), "寫入鎖與交易在實際的 git-dir");
        RepoSnapshot.AssertNoTransactions(gitDir);
        Assert.False(_repo.Exists(".claude"), "主 repo 不受影響");
    }

    [Fact]
    public async Task Outside_a_git_repo_fails_with_e014_and_writes_nothing()
    {
        using var notRepo = new TempGitRepo(init: false);

        var run = await _host.RunAsync(notRepo.Root, "install", "pr-check", "--target", "claude", "--format", "json");

        Assert.Equal(8, run.ExitCode);
        MiniJsonSchema.InstallerResult.AssertValid(run.Stdout);
        Assert.Equal("SH-E014", run.Json.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Empty(Directory.EnumerateFileSystemEntries(notRepo.Root));
        Assert.Empty(_registry.Http.Requests);
        var audit = _host.AuditLines();
        Assert.Single(audit);
        Assert.Contains("\"repo\":null", audit[0], StringComparison.Ordinal);
        Assert.Contains("\"registry\":null", audit[0], StringComparison.Ordinal);
    }
}
