using SkillHub.Application.Ports;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Application;

/// <summary>讀檔 → 唯一的格式規則。CLI、網頁目錄、詳細頁、線上驗證都經過這裡（FR-006、research R3）。</summary>
public sealed class SkillValidator(ISkillDocumentReader reader, ISkillFileSystem fileSystem)
{
    public async Task<(SkillValidationResult Result, DocumentReadResult Read)> ValidateAsync(SkillSource source, CancellationToken cancellationToken)
    {
        var read = await reader.ReadAsync(source, cancellationToken).ConfigureAwait(false);
        return (Evaluate(source.Path, source.SkillDirectory, read, fileSystem, ScriptCheckMode.FileSystem), read);
    }

    /// <summary>讀檔失敗（SH-E101–E104）時直接回傳讀檔錯誤；否則套用 <see cref="SkillFormatRules"/>。</summary>
    public static SkillValidationResult Evaluate(string path, string skillDirectory, DocumentReadResult read, ISkillFileSystem? fileSystem, ScriptCheckMode mode) =>
        read.Document is null
            ? new SkillValidationResult(path, null, read.Issues)
            : SkillFormatRules.Validate(path, skillDirectory, read.Document, fileSystem, mode);
}
