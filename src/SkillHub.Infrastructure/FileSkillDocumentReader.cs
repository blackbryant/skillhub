using System.Text;
using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Infrastructure;

/// <summary>
/// 讀檔 → 編碼判定（research R4）→ 切割（R3）→ 解析 YAML（R2）。
/// 只有 SH-E101–SH-E104 會中止；YAML 合法時一定回傳文件，指令內容由 SkillFormatRules 檢查（QA analyze F2）。
/// </summary>
public sealed class FileSkillDocumentReader : ISkillDocumentReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(source.Path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ErrorCodes.FileUnreadable, ErrorCodes.FileField, 0, "檔案不存在或無法讀取", "確認路徑正確，且有讀取權限")
                with { SourceStatus = SourceStatus.Unreadable };
        }

        return Read(bytes);
    }

    public DocumentReadResult Read(byte[] content)
    {
        if (content.Length == 0)
        {
            return Fail(ErrorCodes.FileUnreadable, ErrorCodes.FileField, 0, "檔案是空的（0 byte）", "在檔案中寫入描述資訊區塊與指令內容")
                with { SourceText = "", SourceStatus = SourceStatus.Empty };
        }

        if (HasUtf16Or32Bom(content))
        {
            return NotUtf8("檔案是 UTF-16 或 UTF-32 編碼，不是 UTF-8");
        }

        string text;
        try
        {
            var offset = HasUtf8Bom(content) ? 3 : 0;
            text = StrictUtf8.GetString(content, offset, content.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            return NotUtf8("檔案不是 UTF-8 編碼");
        }

        return FromText(text) with { SourceText = text, SourceStatus = SourceStatus.Ok };
    }

    /// <summary>從已解碼的文字切割並解析（單元測試也用這個入口）。</summary>
    internal static DocumentReadResult FromText(string text)
    {
        var split = FrontmatterSplitter.Split(text);
        if (!split.IsValid)
        {
            return Fail(ErrorCodes.FrontmatterMissing, ErrorCodes.FileField, 1,
                "檔案開頭缺少描述資訊區塊，或區塊沒有用 --- 結尾",
                "檔案第 1 行寫 ---，描述資訊結束後再寫一行 ---");
        }

        var yaml = YamlFieldTreeReader.Read(split.Yaml, split.StartLine);
        if (yaml.Error is { } error)
        {
            var issues = new List<ValidationIssue>
            {
                new(ErrorCodes.FrontmatterSyntax, ErrorCodes.FrontmatterField, error.Line,
                    $"描述資訊第 {error.Line} 行無法解析：{error.Message}",
                    "檢查縮排、冒號和引號；同一個鍵只能出現一次"),
            };
            if (BodyRules.Check(split.Body, split.BodyStartLine) is { } bodyIssue)
            {
                issues.Add(bodyIssue);
            }

            return DocumentReadResult.Failed(issues);
        }

        return DocumentReadResult.Ok(new SkillDocument(split.StartLine, split.EndLine, yaml.Root!, split.Body, split.BodyStartLine));
    }

    private static DocumentReadResult NotUtf8(string message) =>
        Fail(ErrorCodes.NotUtf8, ErrorCodes.FileField, 1, message, "請用 UTF-8 重新儲存（可有或沒有 BOM）")
            with { SourceStatus = SourceStatus.NotUtf8 };

    private static DocumentReadResult Fail(string code, string field, int line, string message, string suggestion) =>
        DocumentReadResult.Failed([new ValidationIssue(code, field, line, message, suggestion)]);

    private static bool HasUtf8Bom(byte[] b) => b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;

    private static bool HasUtf16Or32Bom(byte[] b) =>
        (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) ||
        (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) ||
        (b.Length >= 4 && b[0] == 0x00 && b[1] == 0x00 && b[2] == 0xFE && b[3] == 0xFF);
}
