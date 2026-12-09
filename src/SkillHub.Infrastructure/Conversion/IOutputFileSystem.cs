namespace SkillHub.Infrastructure.Conversion;

/// <summary>
/// <see cref="AtomicOutputWriter"/> 使用的檔案系統操作（research R8）。測試以假物件在第 N 次操作時丟例外，驗證每一步失敗都能還原。
/// 只有建立、寫入、移動、刪除與中繼資料查詢；沒有執行或連網的方法（FR-011）。
/// </summary>
public interface IOutputFileSystem
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    bool IsDirectoryEmpty(string path);

    IEnumerable<string> EnumerateDirectories(string path);

    DateTime GetLastWriteTimeUtc(string path);

    void CreateDirectory(string path);

    Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken);

    /// <summary>同一磁碟區內移動（暫存區在輸出資料夾內，不跨磁碟區）。</summary>
    void MoveDirectory(string from, string to);

    void MoveFile(string from, string to);

    /// <summary>遞迴刪除。</summary>
    void DeleteDirectory(string path);

    void DeleteFile(string path);
}

/// <summary>實際磁碟。</summary>
public sealed class PhysicalOutputFileSystem : IOutputFileSystem
{
    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

    public bool IsDirectoryEmpty(string path) => !Directory.EnumerateFileSystemEntries(path).Any();

    public IEnumerable<string> EnumerateDirectories(string path) => Directory.EnumerateDirectories(path).ToList();

    public DateTime GetLastWriteTimeUtc(string path) => Directory.GetLastWriteTimeUtc(path);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken) =>
        File.WriteAllBytesAsync(path, content, cancellationToken);

    public void MoveDirectory(string from, string to) => Directory.Move(from, to);

    public void MoveFile(string from, string to) => File.Move(from, to);

    public void DeleteDirectory(string path) => Directory.Delete(path, recursive: true);

    public void DeleteFile(string path) => File.Delete(path);
}
