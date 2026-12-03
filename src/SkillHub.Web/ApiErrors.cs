using SkillHub.Domain;

namespace SkillHub.Web;

/// <summary>非 2xx 回應的統一格式（research R12、contracts/error-codes.md）。</summary>
internal static class ApiErrors
{
    public static IResult Result(string code, int status, string message, string suggestion) =>
        Results.Json(new { error = new { code, message, suggestion } }, statusCode: status);

    public static IResult NotFoundSkill() =>
        Result(ErrorCodes.SkillNotFound, StatusCodes.Status404NotFound, "找不到這個 Skill", "回到目錄重新選擇");

    public static IResult TooLarge() =>
        Result(ErrorCodes.ContentTooLarge, StatusCodes.Status413PayloadTooLarge,
            "內容超過 1 MB（1,048,576 bytes）上限", "縮短內容，或在本機用 skillhub validate 驗證");

    public static IResult UnsupportedUpload(string message) =>
        Result(ErrorCodes.UnsupportedUpload, StatusCodes.Status400BadRequest, message, "改上傳 SKILL.md");

    public static IResult BadRequest(string message) =>
        Result(ErrorCodes.BadRequest, StatusCodes.Status400BadRequest, message, "重新整理頁面後再試一次");

    public static IResult UnknownApi() =>
        Result(ErrorCodes.BadRequest, StatusCodes.Status404NotFound, "請求格式不正確：沒有這個 API 路徑", "重新整理頁面後再試一次");

    public static IResult Internal() =>
        Result(ErrorCodes.WebInternalError, StatusCodes.Status500InternalServerError,
            "伺服器發生非預期的錯誤", "重新整理頁面；若持續發生，查看啟動 SkillHub 的終端機訊息");
}

/// <summary>把例外轉成錯誤 JSON；回應不含例外細節，細節只寫在 stderr 日誌（research R19）。</summary>
internal sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            IResult result;
            if (IsBodyTooLarge(ex))
            {
                logger.LogInformation("請求本體超過上限：{Method} {Path}", context.Request.Method, context.Request.Path);
                result = ApiErrors.TooLarge();
            }
            else
            {
                logger.LogError(ex, "處理 {Method} {Path} 時發生非預期錯誤", context.Request.Method, context.Request.Path);
                result = ApiErrors.Internal();
            }

            context.Response.Clear();
            await result.ExecuteAsync(context).ConfigureAwait(false);
        }
    }

    /// <summary>Kestrel 的 MaxRequestBodySize（413）與 multipart 長度上限（QA analyze F2）。</summary>
    private static bool IsBodyTooLarge(Exception ex) =>
        ex is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }
        || (ex is InvalidDataException && ex.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase));
}
