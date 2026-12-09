using SkillHub.Infrastructure.Registry;

namespace SkillHub.UnitTests.Infrastructure.Registry;

// T019：工作目錄檔案來源——排除 .git、序數排序、不讀 repo 以外的路徑
public sealed class PhysicalRepoFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-repofiles-" + Guid.NewGuid().ToString("N"));

    public PhysicalRepoFilesTests()
    {
        Write("skills/a/SKILL.md", "x");
        Write("skills/a/scripts/run.ps1", "y");
        Write("skills/a/.git/config", "ignored");
        Write("README.md", "r");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string relative, string content)
    {
        var full = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    [Fact]
    public async Task Lists_files_recursively_without_git_folders()
    {
        var files = new PhysicalRepoFiles(_root);

        Assert.Equal(["skills/a/SKILL.md", "skills/a/scripts/run.ps1"], await files.ListFilesAsync("skills", CancellationToken.None));
        Assert.Equal(3, (await files.ListFilesAsync("", CancellationToken.None)).Count);
        Assert.Empty(await files.ListFilesAsync("missing", CancellationToken.None));
    }

    [Fact]
    public async Task Reads_bytes_or_null_and_refuses_paths_outside_root()
    {
        var files = new PhysicalRepoFiles(_root);

        Assert.Equal("y"u8.ToArray(), await files.ReadFileAsync("skills/a/scripts/run.ps1", CancellationToken.None));
        Assert.Null(await files.ReadFileAsync("skills/a/missing.txt", CancellationToken.None));
        Assert.Null(await files.ReadFileAsync("../outside.txt", CancellationToken.None));
        Assert.Null(await files.ReadFileAsync(Path.Combine(_root, "README.md"), CancellationToken.None));
        Assert.Empty(await files.ListFilesAsync("..", CancellationToken.None));
    }
}
