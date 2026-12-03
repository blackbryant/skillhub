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
