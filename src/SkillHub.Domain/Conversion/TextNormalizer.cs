namespace SkillHub.Domain.Conversion;

/// <summary>research R7：去掉開頭 BOM，<c>\r\n</c> 與單獨的 <c>\r</c> 轉成 <c>\n</c>；其他字元不變。</summary>
public static class TextNormalizer
{
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        return text.Contains('\r', StringComparison.Ordinal)
            ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
            : text;
    }
}
