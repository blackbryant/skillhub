namespace SkillHub.Application.Registry.Ports;

/// <summary>
/// 工具需要的 git 查詢（research R2、R11）。實作只在 <c>skillhub-registry</c>（GitCli），
/// 內層不啟動外部程序。路徑一律相對 repo 根目錄、<c>/</c> 分隔。失敗時丟出 <see cref="GitCommandException"/>。
/// </summary>
public interface IGitRepository
{
    /// <summary><c>git diff --name-status --no-renames base head</c>：改名拆成刪除＋新增。</summary>
    Task<IReadOnlyList<RepoChange>> GetChangesAsync(string baseCommit, string headCommit, CancellationToken cancellationToken);

    Task<string> MergeBaseAsync(string a, string b, CancellationToken cancellationToken);

    Task<bool> IsAncestorAsync(string ancestor, string descendant, CancellationToken cancellationToken);

    /// <summary>把 ref 解析成完整 commit SHA。</summary>
    Task<string> ResolveCommitAsync(string reference, CancellationToken cancellationToken);

    /// <summary>某 commit 中檔案的位元組；檔案不存在時回傳 null。</summary>
    Task<byte[]?> ReadFileAtAsync(string commit, string path, CancellationToken cancellationToken);

    /// <summary>某 commit 中資料夾下（遞迴）的所有檔案，序數排序；<paramref name="directory"/> 空字串＝整個 repo。</summary>
    Task<IReadOnlyList<string>> ListFilesAtAsync(string commit, string directory, CancellationToken cancellationToken);
}
