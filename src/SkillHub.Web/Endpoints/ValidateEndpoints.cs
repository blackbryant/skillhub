using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using SkillHub.Application.Web;
using SkillHub.Domain;
using SkillHub.Web.Dto;

namespace SkillHub.Web.Endpoints;

internal static class ValidateEndpoints
{
    /// <summary>與 Kestrel 的 MaxRequestBodySize 相同（research R10）。TestServer 不套用 Kestrel 上限，所以這裡自己再限制一次。</summary>
    public const int MaxBodyBytes = 2 * 1024 * 1024;

    private const string PastedFileName = "SKILL.md";
    private const string UploadMessage = "只接受副檔名為 .md 的單一文字檔";

    public static void MapValidate(this IEndpointRouteBuilder app)
    {
        // US3：貼上的文字。檢查順序：JSON（SH-E204）→ 大小（SH-E202）→ 空字元（SH-E203）→ 驗證
        app.MapPost("/api/validate", async (HttpRequest request, ValidateContentUseCase useCase, CancellationToken cancellationToken) =>
        {
            if (!request.HasJsonContentType())
            {
                return ApiErrors.BadRequest("請求格式不正確");
            }

            var body = await ReadLimitedAsync(request.Body, cancellationToken).ConfigureAwait(false);
            if (body is null)
            {
                return ApiErrors.TooLarge();
            }

            var content = ReadContent(body);
            return content is null
                ? ApiErrors.BadRequest("請求格式不正確")
                : ToResult(useCase.Execute(Encoding.UTF8.GetBytes(content), PastedFileName));
        });

        // US3 情境 3：上傳的檔案。檢查順序：剛好一個 .md（SH-E203）→ 大小（SH-E202）→ 空位元組（SH-E203）→ 驗證
        app.MapPost("/api/validate/upload", async (HttpRequest request, ValidateContentUseCase useCase, CancellationToken cancellationToken) =>
        {
            if (!request.HasFormContentType)
            {
                return ApiErrors.BadRequest("請求格式不正確");
            }

            // 超過上限時拋出 InvalidDataException（"length limit"），由 ApiExceptionMiddleware 轉成 413 SH-E202
            var form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = MaxBodyBytes }, cancellationToken).ConfigureAwait(false);
            if (form.Files.Count != 1 || form.Files[0].Name != "file")
            {
                return ApiErrors.UnsupportedUpload(UploadMessage);
            }

            var file = form.Files[0];
            var fileName = FileNameOnly(file.FileName);
            if (!fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                return ApiErrors.UnsupportedUpload(UploadMessage);
            }

            if (file.Length > ValidateContentUseCase.MaxContentBytes)
            {
                return ApiErrors.TooLarge();
            }

            using var buffer = new MemoryStream((int)file.Length);
            await using (var stream = file.OpenReadStream())
            {
                await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            }

            return ToResult(useCase.Execute(buffer.ToArray(), fileName));
        });
    }

    private static IResult ToResult(OnlineValidationOutcome outcome) => outcome switch
    {
        { Rejection: ErrorCodes.ContentTooLarge } => ApiErrors.TooLarge(),
        { Rejection: not null } => ApiErrors.UnsupportedUpload(UploadMessage),
        _ => Results.Json(outcome.Validation!.ToDto()),
    };

    /// <summary>讀到上限為止；超過上限回傳 null。</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream body, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <summary>`{ "content": "..." }`；格式不對回傳 null。</summary>
    private static string? ReadContent(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("content", out var content)
                && content.ValueKind == JsonValueKind.String
                    ? content.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>瀏覽器或用戶端可能送出含路徑的檔名；只留最後一段（兩種分隔符號都處理，與作業系統無關）。</summary>
    private static string FileNameOnly(string fileName)
    {
        var cut = fileName.LastIndexOfAny(['/', '\\']);
        return cut >= 0 ? fileName[(cut + 1)..] : fileName;
    }
}
