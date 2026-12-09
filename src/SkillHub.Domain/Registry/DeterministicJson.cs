using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SkillHub.Domain.Registry;

/// <summary>
/// research R16：Registry 的 JSON 檔（index.json、release-record.json）一律 UTF-8 無 BOM、LF、2 格縮排、結尾一個換行，
/// 中文原樣輸出，屬性順序由呼叫端固定。時間一律 UTC、到秒、<c>Z</c> 結尾。
/// </summary>
public static class DeterministicJson
{
    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>以 <paramref name="write"/> 寫出一份 JSON，回傳正規化後的位元組。</summary>
    public static byte[] Write(Action<Utf8JsonWriter> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, Options))
        {
            write(json);
        }

        // Utf8JsonWriter 的縮排換行是 Environment.NewLine；字串值中的換行已被跳脫成 \n，所以直接替換不會改到內容
        var text = Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        return new UTF8Encoding(false).GetBytes(text);
    }

    /// <summary>UTC、到秒：<c>yyyy-MM-ddTHH:mm:ssZ</c>。</summary>
    public static string Utc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>解析 <see cref="Utc"/> 的格式；其他格式（含時區位移、毫秒）回傳 null。</summary>
    public static DateTimeOffset? ParseUtc(string? text) =>
        text is not null && DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value)
            ? value
            : null;

    /// <summary>捨去到秒（release-record 的 <c>publishedAt</c>）。</summary>
    public static DateTimeOffset TruncateToSeconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }
}
