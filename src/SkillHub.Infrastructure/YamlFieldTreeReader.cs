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
    public static YamlReadResult Read(string yaml, int frontmatterStartLine)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException ex)
        {
            return new YamlReadResult(null, new YamlReadError(ToFileLine(ex.Start.Line, frontmatterStartLine), ex.Message));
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
