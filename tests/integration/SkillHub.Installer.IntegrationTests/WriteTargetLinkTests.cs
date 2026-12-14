using SkillHub.Domain.Model;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>
/// T045：寫入位置經過符號連結或 junction（指向 repo 外）→ SH-E003，repo 外沒有新檔案（research R7）。
/// 無法建立連結的環境略過並標示（<see cref="DirectoryLinkFactAttribute"/>）。
/// </summary>
public sealed class WriteTargetLinkTests : IDisposable
{
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly string _outside = TempGitRepo.NewTempDirectory("skillhub-outside-");
    private readonly TestRegistry _registry = new();
    private readonly InstallerHost _host;

    public WriteTargetLinkTests()
    {
        _host = new InstallerHost(_registry.Http);
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
    }

    public void Dispose()
    {
        _host.Dispose();
        _repo.Dispose();
        TempGitRepo.DeleteDirectory(_outside);
    }

    private async Task AssertRejectedThroughLink(string linkPath, string target, params string[] args)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_repo.Full(linkPath))!);
        DirectoryLink.Create(_repo.Full(linkPath), _outside);
        var before = RepoSnapshot.Take(_repo.Root);

        var run = await _host.RunAsync(_repo.Root, [.. args, "--target", target, "--format", "json"]);

        Assert.Equal(3, run.ExitCode);
        Assert.Contains("SH-E003", run.ErrorCodes);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_outside));
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
        Assert.False(_repo.Exists("skillhub.lock.json"));
        RepoSnapshot.AssertNoTransactions(_repo.GitDir);
    }

    [DirectoryLinkFact]
    public Task Claude_skills_folder_linked_outside_the_repo_is_rejected() =>
        AssertRejectedThroughLink(".claude/skills", "claude", "install", "pr-check");

    [DirectoryLinkFact]
    public Task Claude_folder_itself_linked_outside_the_repo_is_rejected() =>
        AssertRejectedThroughLink(".claude", "claude", "install", "pr-check");

    [DirectoryLinkFact]
    public Task Agents_skill_folder_linked_outside_the_repo_is_rejected() =>
        AssertRejectedThroughLink(".agents/skills/pr-check", "codex", "install", "pr-check");
}
