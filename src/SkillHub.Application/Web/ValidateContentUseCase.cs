using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Rules;

namespace SkillHub.Application.Web;

/// <summary>
/// 線上驗證：大小 → 空位元組 → 讀取 → 以 <see cref="ScriptCheckMode.SyntaxOnly"/> 套用同一套 F01 規則（006 data-model、FR-006、FR-007）。
/// </summary>
public sealed class ValidateContentUseCase(ISkillDocumentReader reader)
{
    /// <summary>1 MiB（UTF-8 位元組）。</summary>
    public const int MaxContentBytes = 1_048_576;

    public OnlineValidationOutcome Execute(byte[] content, string fileName)
    {
        if (content.Length > MaxContentBytes)
        {
            return new OnlineValidationOutcome(null, ErrorCodes.ContentTooLarge);
        }

        // research R7：UTF-16／UTF-32 本來就含 0x00，交給讀取器判成 SH-E102；其他含 0x00 的是二進位檔
        if (!HasWideBom(content) && Array.IndexOf(content, (byte)0) >= 0)
        {
            return new OnlineValidationOutcome(null, ErrorCodes.UnsupportedUpload);
        }

        var read = reader.Read(content);
        var result = SkillValidator.Evaluate(fileName, string.Empty, read, null, ScriptCheckMode.SyntaxOnly);
        return new OnlineValidationOutcome(new OnlineValidation(fileName, result, read.SourceText), null);
    }

    private static bool HasWideBom(byte[] b) =>
        (b.Length >= 2 && ((b[0] == 0xFF && b[1] == 0xFE) || (b[0] == 0xFE && b[1] == 0xFF)))
        || (b.Length >= 4 && b[0] == 0x00 && b[1] == 0x00 && b[2] == 0xFE && b[3] == 0xFF);
}
