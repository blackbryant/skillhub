namespace SkillHub.Application.Installer;

public enum FileChangeKind
{
    CreateDirectory,
    WriteFile,
    DeleteFile,
    RemoveDirectory,
}

/// <summary>
/// 交易中的一個變更（data-model §6）。<see cref="Path"/> 相對 repo 根目錄、<c>/</c> 分隔。
/// <c>WriteFile</c> 同時涵蓋新增與替換（既有檔案先移到備份）；AGENTS.md 與 lock 檔也是 <c>WriteFile</c>／<c>DeleteFile</c>，排在最後。
/// </summary>
public sealed record FileChange(FileChangeKind Kind, string Path, byte[]? Content = null)
{
    public static FileChange Write(string path, byte[] content) => new(FileChangeKind.WriteFile, path, content);

    public static FileChange Delete(string path) => new(FileChangeKind.DeleteFile, path);

    public static FileChange MakeDirectory(string path) => new(FileChangeKind.CreateDirectory, path);

    public static FileChange RemoveDirectory(string path) => new(FileChangeKind.RemoveDirectory, path);
}
