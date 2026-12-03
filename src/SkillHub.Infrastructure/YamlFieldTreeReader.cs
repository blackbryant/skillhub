using System.Text.RegularExpressions;
using SkillHub.Domain.Model;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace SkillHub.Infrastructure;

public sealed record YamlReadError(int Line, string Message);

public sealed record YamlReadResult(FieldNode? Root, YamlReadError? Error);

/// <summary>
/// 用 YamlDotNet 的 RepresentationModel 解析描述資訊，轉成 <see cref="FieldNode"/>（research R2）。
/// 節點行號＝YAML 行號＋開頭 <c>---</c> 所在行號。
/// </summary>
public static class YamlFieldTreeReader
{
    private static readonly Regex TopLevelAtValue = new(
        @"^(?<key>[A-Za-z0-9_-]+):(?<space>[ \t]+)(?<value>@.*)$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex CommentStart = new(@"[ \t]#",RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static YamlReadResult Read(string yaml, int frontmatterStartLine)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(QuoteTopLevelAtValues(yaml)));
        }
        catch (YamlException ex)
        {
            var message = ex.InnerException is ArgumentException ? "同一個鍵出現兩次" : ex.Message;
            return new YamlReadResult(null, new YamlReadError(ToFileLine(ex.Start.Line, frontmatterStartLine), message));
        }

        if (stream.Documents.Count == 0)
        {
            return new YamlReadResult(FieldNode.ForMapping([], frontmatterStartLine), null);
        }

        var root = stream.Documents[0].RootNode;
        if (root is YamlScalarNode { Style: YamlDotNet.Core.ScalarStyle.Plain } scalar && IsNull(scalar))
        {
            return new YamlReadResult(FieldNode.ForMapping([], frontmatterStartLine), null);
        }

        if (root is not YamlMappingNode)
        {
            return new YamlReadResult(null, new YamlReadError(ToFileLine(root.Start.Line, frontmatterStartLine), "描述資訊必須是「鍵: 值」的對應表"));
        }

        return new YamlReadResult(Convert(root, frontmatterStartLine), null);
    }

    /// <summary>
    /// research R15：頂層 <c>key: @...</c> 沒加引號時，在同一行改成單引號字串（行號不變）。
    /// 先去掉行尾空白與「空白＋#」開始的註解，註解保留在引號外（QA analyze F3）。
    /// </summary>
    internal static string QuoteTopLevelAtValues(string yaml)
    {
        var lines = yaml.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var match = TopLevelAtValue.Match(lines[i]);
            if (!match.Success)
            {
                continue;
            }

            var value = match.Groups["value"].Value;
            var comment = "";
            var commentMatch = CommentStart.Match(value);
            if (commentMatch.Success)
            {
                comment = value[commentMatch.Index..];
                value = value[..commentMatch.Index];
            }

            value = value.TrimEnd();
            lines[i] = $"{match.Groups["key"].Value}:{match.Groups["space"].Value}'{value.Replace("'", "''")}'{comment}";
        }

        return string.Join('\n', lines);
    }

    private static int ToFileLine(long yamlLine, int frontmatterStartLine) => (int)yamlLine + frontmatterStartLine;

    private static FieldNode Convert(YamlNode node, int offset)
    {
        var line = ToFileLine(node.Start.Line, offset);
        return node switch
        {
            YamlScalarNode scalar => FieldNode.ForScalar(IsNull(scalar) ? null : scalar.Value, line),
            YamlSequenceNode sequence => FieldNode.ForSequence(sequence.Children.Select(c => Convert(c, offset)).ToList(), line),
            YamlMappingNode mapping => FieldNode.ForMapping(
                mapping.Children
                    .Select(pair => new FieldEntry(KeyText(pair.Key), ToFileLine(pair.Key.Start.Line, offset), Convert(pair.Value, offset)))
                    .ToList(),
                line),
            _ => FieldNode.ForScalar(null, line),
        };
    }

    private static string KeyText(YamlNode key) => key is YamlScalarNode scalar ? scalar.Value ?? "" : key.ToString();

    private static bool IsNull(YamlScalarNode scalar) =>
        scalar.Style == YamlDotNet.Core.ScalarStyle.Plain &&
        scalar.Value is null or "" or "~" or "null" or "Null" or "NULL";
}
