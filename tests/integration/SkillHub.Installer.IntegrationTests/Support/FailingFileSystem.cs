using SkillHub.Application.Installer.Ports;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// 包裝實體檔案系統：把暫存檔移到專案位置（不在 <c>.git</c> 之下）的第 <paramref name="failAt"/> 次操作改成擲出
/// <see cref="UnauthorizedAccessException"/>，模擬「沒有寫入權限」（US2-AS6）。之後的操作（復原）照常。
/// </summary>
public sealed class FailingFileSystem(IProjectFileSystem inner, string repoRoot, int failAt) : IProjectFileSystem
{
    private int _projectMoves;

    public bool Failed { get; private set; }

    private bool IsProjectPath(string path)
    {
        var relative = Path.GetRelativePath(repoRoot, path).Replace('\\', '/');
        return !relative.StartsWith("..", StringComparison.Ordinal) && relative != ".git" && !relative.StartsWith(".git/", StringComparison.Ordinal);
    }

    public void MoveFile(string source, string destination, bool overwrite)
    {
        if (!Failed && IsProjectPath(destination) && ++_projectMoves == failAt)
        {
            Failed = true;
            throw new UnauthorizedAccessException("模擬沒有寫入權限");
        }

        inner.MoveFile(source, destination, overwrite);
    }

    public bool FileExists(string path) => inner.FileExists(path);

    public bool DirectoryExists(string path) => inner.DirectoryExists(path);

    public Task<byte[]?> ReadAllBytesAsync(string path, CancellationToken cancellationToken) => inner.ReadAllBytesAsync(path, cancellationToken);

    public Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken) => inner.WriteAllBytesAsync(path, content, cancellationToken);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public void DeleteEmptyDirectory(string path) => inner.DeleteEmptyDirectory(path);

    public void DeleteDirectoryTree(string path) => inner.DeleteDirectoryTree(path);

    public IReadOnlyList<string> ListEntries(string path) => inner.ListEntries(path);

    public IReadOnlyList<string> GetDirectories(string path, string searchPattern) => inner.GetDirectories(path, searchPattern);

    public bool IsLink(string path) => inner.IsLink(path);
}
