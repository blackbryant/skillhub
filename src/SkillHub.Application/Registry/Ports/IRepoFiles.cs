namespace SkillHub.Application.Registry.Ports;

/// <summary>
/// 讀 repo 中的檔案：來源可以是工作目錄（PhysicalRepoFiles）或某個 commit（GitCommitRepoFiles）。
/// 路徑一律相對 repo 根目錄、<c>/</c> 分隔。
/// </summary>
public interface IRepoFiles
{
    /// <summary>資料夾下（遞迴）的所有檔案，序數排序；資料夾不存在時為空。空字串＝repo 根目錄。</summary>
    Task<IReadOnlyList<string>> ListFilesAsync(string directory, CancellationToken cancellationToken);

    /// <summary>檔案位元組；不存在時回傳 null。</summary>
    Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken);
}
