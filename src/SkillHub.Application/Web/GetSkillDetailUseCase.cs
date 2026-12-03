namespace SkillHub.Application.Web;

/// <summary>
/// 詳細頁：重新掃描目錄，只接受與目錄中某一筆完全相同（序數比較）的相對路徑。
/// 不從使用者輸入組檔案路徑，所以 ..、絕對路徑、編碼過的分隔符號都自然找不到（006 research R4、FR-008）。
/// </summary>
public sealed class GetSkillDetailUseCase(BrowseCatalogUseCase browse)
{
    public async Task<SkillDetail?> ExecuteAsync(string skillsRoot, string? relativePath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return null;
        }

        var catalog = await browse.ExecuteAsync(skillsRoot, cancellationToken).ConfigureAwait(false);
        var entry = catalog.Entries.FirstOrDefault(e => string.Equals(e.RelativePath, relativePath, StringComparison.Ordinal));
        return entry is null
            ? null
            : new SkillDetail(entry, entry.Read.Document?.Body, entry.Read.SourceText, entry.Read.SourceStatus);
    }
}
