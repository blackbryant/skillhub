using System.Globalization;
using System.Text;

namespace SkillHub.Domain.Conversion;

/// <summary>contracts/output-formats.md §3a：YAML 雙引號字串。</summary>
public static class YamlScalar
{
    /// <summary>
    /// <c>\</c> → <c>\\</c>、<c>"</c> → <c>\"</c>；控制字元（C0、DEL、C1）與 YAML 1.1 視為換行的 U+2028／U+2029 → <c>\uXXXX</c>；其他字元（中文、emoji）原樣。
    /// </summary>
    public static string DoubleQuoted(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var builder = new StringBuilder(value.Length + 2).Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    builder.Append(@"\\");
                    break;
                case '"':
                    builder.Append(@"\""");
                    break;
                default:
                    if (c < 0x20 || (c >= 0x7F && c <= 0x9F) || c == (char)0x2028 || c == (char)0x2029)
                    {
                        builder.Append(@"\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.Append('"').ToString();
    }
}
