using System.Text;

namespace SkillHub.Domain.Registry;

/// <summary>FR-008：Skill 資料夾內的檔案必須是 UTF-8 文字（research R10）。</summary>
public static class TextEncodingRules
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// 是 UTF-8 文字就回傳解碼後的文字（去掉 BOM）；含 <c>0x00</c> 或不是合法 UTF-8（含 UTF-16 BOM）時回傳 null。
    /// 0 byte 檔案是合法的空文字。
    /// </summary>
    public static string? TryDecode(byte[] content)
    {
        if (Array.IndexOf(content, (byte)0) >= 0)
        {
            return null;
        }

        var offset = content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF ? 3 : 0;
        try
        {
            return StrictUtf8.GetString(content, offset, content.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    public static bool IsUtf8Text(byte[] content) => TryDecode(content) is not null;

    /// <summary>逐行切開（<c>\n</c>），去掉行尾 <c>\r</c>；行號從 1 起。</summary>
    public static IReadOnlyList<string> SplitLines(string text)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].EndsWith('\r'))
            {
                lines[i] = lines[i][..^1];
            }
        }

        return lines;
    }
}
