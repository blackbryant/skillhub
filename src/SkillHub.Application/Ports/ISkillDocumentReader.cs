using SkillHub.Domain.Model;

namespace SkillHub.Application.Ports;

/// <summary>
/// 讀檔、切割描述資訊、解析 YAML。YAML 合法時一定回傳 <see cref="SkillDocument"/>（即使指令內容空白）；
/// 只有 SH-E101–SH-E104 時回傳錯誤清單（SH-E104 且指令內容空白時另加 SH-E105）。
/// </summary>
public interface ISkillDocumentReader
{
    Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken);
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

    public static DocumentReadResult Ok(SkillDocument document) => new(document, []);

    public static DocumentReadResult Failed(IReadOnlyList<ValidationIssue> issues) => new(null, issues);
}
