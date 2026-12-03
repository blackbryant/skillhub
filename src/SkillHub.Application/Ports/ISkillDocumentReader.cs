using SkillHub.Domain.Model;

namespace SkillHub.Application.Ports;

/// <summary>
/// 讀檔、切割描述資訊、解析 YAML。YAML 合法時一定回傳 <see cref="SkillDocument"/>（即使指令內容空白）；
/// 只有 SH-E101–SH-E104 時回傳錯誤清單（SH-E104 且指令內容空白時另加 SH-E105）。
/// </summary>
public interface ISkillDocumentReader
{
    Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken);

    /// <summary>記憶體內的版本：006 線上驗證使用，判定規則與 <see cref="ReadAsync"/> 完全相同（research R3）。</summary>
    DocumentReadResult Read(byte[] content);
}

/// <summary>原始內容能不能顯示（006 詳細頁，data-model）。</summary>
public enum SourceStatus
{
    Ok,
    Empty,
    NotUtf8,
    Unreadable,
}

public sealed record DocumentReadResult
{
    private DocumentReadResult(SkillDocument? document, IReadOnlyList<ValidationIssue> issues)
    {
        Document = document;
        Issues = issues;
    }

    public SkillDocument? Document { get; }

    public IReadOnlyList<ValidationIssue> Issues { get; }

    /// <summary>能以 UTF-8 解碼時的原文（已去掉 BOM）；0 byte 時為空字串；不是 UTF-8 或無法讀取時為 null。</summary>
    public string? SourceText { get; init; }

    public SourceStatus SourceStatus { get; init; } = SourceStatus.Ok;

    public static DocumentReadResult Ok(SkillDocument document) => new(document, []);

    public static DocumentReadResult Failed(IReadOnlyList<ValidationIssue> issues) => new(null, issues);
}
