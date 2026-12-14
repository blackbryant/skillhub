using SkillHub.Infrastructure.Installer;

namespace SkillHub.UnitTests.Infrastructure.Installer;

// 004 T008：子資料夾往上找到根目錄；.git 為檔案（worktree，gitdir: 相對與絕對）；找不到 → null（SH-E014）
public sealed class RepoLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-locator-" + Guid.NewGuid().ToString("N"));

    public RepoLocatorTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Finds_root_from_a_subdirectory()
    {
        var repo = Path.Combine(_root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        var sub = Path.Combine(repo, "a", "b");
        Directory.CreateDirectory(sub);

        var location = new RepoLocator().Locate(sub);

        Assert.NotNull(location);
        Assert.Equal(Path.GetFullPath(repo), location.Root);
        Assert.Equal(Path.Combine(Path.GetFullPath(repo), ".git"), location.GitDir);
    }

    [Fact]
    public void Git_file_with_relative_gitdir()
    {
        var main = Path.Combine(_root, "main", ".git", "worktrees", "wt");
        Directory.CreateDirectory(main);
        var worktree = Path.Combine(_root, "wt");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: ../main/.git/worktrees/wt\n");

        var location = new RepoLocator().Locate(worktree);

        Assert.NotNull(location);
        Assert.Equal(Path.GetFullPath(worktree), location.Root);
        Assert.Equal(Path.GetFullPath(main), location.GitDir);
    }

    [Fact]
    public void Git_file_with_absolute_gitdir()
    {
        var gitDir = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(gitDir);
        var worktree = Path.Combine(_root, "wt2");
        Directory.CreateDirectory(Path.Combine(worktree, "sub"));
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {gitDir}");

        var location = new RepoLocator().Locate(Path.Combine(worktree, "sub"));

        Assert.Equal(Path.GetFullPath(gitDir), location!.GitDir);
    }

    [Theory]
    [InlineData("not a git file")]
    [InlineData("gitdir: ")]
    [InlineData("gitdir: ./missing")]
    public void Bad_git_file_is_not_a_repo(string content)
    {
        var worktree = Path.Combine(_root, "bad");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), content);

        Assert.Null(new RepoLocator().Locate(worktree));
    }

    [Fact]
    public void Missing_repo_returns_null()
    {
        // 在磁碟根目錄找不到 .git 的情況以不存在 .git 的暫存樹模擬：只檢查起點之下沒有 .git 時不會誤判
        var lonely = Path.Combine(_root, "lonely");
        Directory.CreateDirectory(lonely);
        var result = new RepoLocator().Locate(lonely);

        Assert.True(result is null || !result.Root.StartsWith(_root, StringComparison.OrdinalIgnoreCase));
    }
}
