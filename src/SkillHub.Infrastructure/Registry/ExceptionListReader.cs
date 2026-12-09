using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// <c>skillhub-exceptions.yml</c> 的 YAML 解析（contracts/registry-files.md §1）。只讀節點樹，不反序列化成任意型別。
/// 結構錯誤（不是 mapping、缺 <c>exceptions</c>、不是清單、項目不是 mapping）→ SH-E303；欄位規則由 Domain <see cref="ExceptionList"/> 檢查。
/// </summary>
public sealed class ExceptionListReader : IExceptionListReader
{
    private static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal) { "file", "line", "reason" };

    public ExceptionListReadResult Read(string text, string file)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException ex)
        {
            // 檔案結尾的錯誤，YamlDotNet 回報的行號會超出最後一行
            var lastLine = Math.Max(TextEncodingRules.SplitLines(text.TrimEnd('\n', '\r')).Count, 1);
            return Error(file, (int)Math.Clamp(ex.Start.Line, 1, lastLine), "例外清單不是合法的 YAML");
        }

        if (stream.Documents.Count != 1 || stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            return Error(file, 1, "例外清單必須是含有 exceptions 清單的 YAML 物件");
        }

        if (root.Children.Keys.OfType<YamlScalarNode>().Any(k => k.Value != "exceptions"))
        {
            var unknown = root.Children.Keys.OfType<YamlScalarNode>().First(k => k.Value != "exceptions");
            return Error(file, Line(unknown), $"例外清單有不允許的鍵「{unknown.Value}」");
        }

        if (!root.Children.TryGetValue(new YamlScalarNode("exceptions"), out var list))
        {
            return Error(file, 1, "例外清單缺少 exceptions");
        }

        if (list is YamlScalarNode { Value: null or "" or "~" or "null" })
        {
            return new ExceptionListReadResult([], null);
        }

        if (list is not YamlSequenceNode sequence)
        {
            return Error(file, Line(list), "exceptions 必須是清單");
        }

        var entries = new List<RawExceptionEntry>();
        foreach (var item in sequence.Children)
        {
            if (item is not YamlMappingNode mapping)
            {
                return Error(file, Line(item), $"例外清單第 {Line(item)} 行格式錯誤：每一筆必須有 file、line、reason");
            }

            string? Value(string key)
            {
                if (!mapping.Children.TryGetValue(new YamlScalarNode(key), out var node) || node is not YamlScalarNode scalar)
                {
                    return null;
                }

                // 沒有引號的空值、~、null 是 YAML 的 null（＝缺少）；加了引號的是字串
                var isNull = scalar.Style == ScalarStyle.Plain && (scalar.Value is "" or "~" or "null");
                return isNull ? null : scalar.Value;
            }

            var unknownKeys = mapping.Children.Keys
                .Select(k => (k as YamlScalarNode)?.Value ?? "?")
                .Where(k => !KnownKeys.Contains(k))
                .ToList();
            entries.Add(new RawExceptionEntry(Line(item), Value("file"), Value("line"), Value("reason"), unknownKeys));
        }

        return new ExceptionListReadResult(entries, null);
    }

    private static int Line(YamlNode node) => (int)Math.Max(node.Start.Line, 1);

    private static ExceptionListReadResult Error(string file, int line, string message) =>
        new(null, ExceptionList.Invalid(file, line, message));
}
