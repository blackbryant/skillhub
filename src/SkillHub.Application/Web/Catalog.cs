using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Web;

/// <summary>目錄中的一筆。<see cref="RelativePath"/> 是唯一識別碼（006 research R4）。</summary>
public sealed record CatalogEntry(string RelativePath, SkillDisplayInfo Display, SkillValidationResult Result, DocumentReadResult Read)
{
    public bool HasDuplicateName => Result.Warnings.Any(w => w.Code == ErrorCodes.DuplicateName);
}

public sealed record Catalog(string SkillsRoot, bool SkillsRootExists, IReadOnlyList<CatalogEntry> Entries);

/// <summary>詳細頁（006 data-model）。<see cref="Body"/> 只有描述資訊可解析時才有值。</summary>
public sealed record SkillDetail(CatalogEntry Entry, string? Body, string? SourceText, SourceStatus SourceStatus);

/// <summary>線上驗證的結果（006 data-model）。<see cref="Content"/> 是可用 UTF-8 解碼的原文，否則 null。</summary>
public sealed record OnlineValidation(string FileName, SkillValidationResult Result, string? Content);

/// <summary><see cref="Rejection"/> 有值（SH-E202／SH-E203）時不驗證，<see cref="Validation"/> 為 null。</summary>
public sealed record OnlineValidationOutcome(OnlineValidation? Validation, string? Rejection);
