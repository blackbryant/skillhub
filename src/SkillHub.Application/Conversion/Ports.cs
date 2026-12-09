using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Conversion.Ports;

/// <summary>讀附帶腳本的位元組（原樣；符號連結讀目標內容）。讀不到時丟出 <see cref="IOException"/> 或 <see cref="UnauthorizedAccessException"/>。</summary>
public interface IScriptContentReader
{
    Task<byte[]> ReadAsync(SkillSource source, string relativePath, CancellationToken cancellationToken);
}

/// <summary>data-model §4：一份 Skill 的所有單位全有或全無寫入（research R8）。</summary>
public interface IConversionOutputWriter
{
    Task<WriteOutcome> WriteAsync(string outputDirectory, IReadOnlyList<ManagedUnit> units, IReadOnlyList<OutputFile> files, CancellationToken cancellationToken);
}

/// <summary>寫入結果。失敗時已還原舊輸出、清除暫存（SH-E215）。</summary>
public sealed record WriteOutcome(bool Succeeded, string? Reason)
{
    public static WriteOutcome Written { get; } = new(true, null);

    public static WriteOutcome Failed(string reason) => new(false, reason);
}

/// <summary>research R9：輸出資料夾的安全檢查（SH-E214）。不建立任何資料夾。</summary>
public interface IOutputPathGuard
{
    ValidationIssue? Check(string sourcePath, string outputDirectory);
}
