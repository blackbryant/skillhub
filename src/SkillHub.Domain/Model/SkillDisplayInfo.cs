namespace SkillHub.Domain.Model;

/// <summary>目錄與詳細頁顯示用的欄位；讀不到就是 null。只供顯示，不影響驗證結果（006 data-model）。</summary>
public sealed record SkillDisplayInfo(
    string? Name,
    int? NameLine,
    string? Version,
    string? Description,
    string? Owner,
    IReadOnlyList<CliTarget> Targets)
{
    public static SkillDisplayInfo Empty { get; } = new(null, null, null, null, null, []);
}
