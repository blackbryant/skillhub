using System.Text;
using System.Text.Json;

namespace SkillHub.Domain.Registry.Dependencies;

/// <summary>保留行號的 JSON 節點（System.Text.Json 的 JsonDocument 沒有行號）。只供相依宣告檔使用。</summary>
internal sealed class JsonLineNode
{
    public JsonValueKind Kind { get; init; }

    public string? Text { get; init; }

    public int Line { get; init; }

    public List<(string Name, int Line, JsonLineNode Value)> Properties { get; } = [];

    public List<JsonLineNode> Items { get; } = [];

    public JsonLineNode? this[string name] => Properties.FirstOrDefault(p => p.Name == name).Value;
}

internal static class JsonLineTree
{
    /// <summary>解析失敗時回傳 null 與錯誤行號。</summary>
    public static JsonLineNode? Parse(string text, out int errorLine)
    {
        errorLine = 0;
        var bytes = Encoding.UTF8.GetBytes(text);
        var lineStarts = new List<long> { 0 };
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                lineStarts.Add(i + 1);
            }
        }

        int LineOf(long offset)
        {
            var index = lineStarts.BinarySearch(offset);
            return (index >= 0 ? index : ~index - 1) + 1;
        }

        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        try
        {
            if (!reader.Read())
            {
                return null;
            }

            return ReadValue(ref reader, LineOf);
        }
        catch (JsonException ex)
        {
            errorLine = (int)(ex.LineNumber ?? 0) + 1;
            return null;
        }
    }

    private static JsonLineNode ReadValue(ref Utf8JsonReader reader, Func<long, int> lineOf)
    {
        var line = lineOf(reader.TokenStartIndex);
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
            {
                var node = new JsonLineNode { Kind = JsonValueKind.Object, Line = line };
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    var name = reader.GetString()!;
                    var nameLine = lineOf(reader.TokenStartIndex);
                    reader.Read();
                    node.Properties.Add((name, nameLine, ReadValue(ref reader, lineOf)));
                }

                return node;
            }

            case JsonTokenType.StartArray:
            {
                var node = new JsonLineNode { Kind = JsonValueKind.Array, Line = line };
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    node.Items.Add(ReadValue(ref reader, lineOf));
                }

                return node;
            }

            case JsonTokenType.String:
                return new JsonLineNode { Kind = JsonValueKind.String, Text = reader.GetString(), Line = line };
            case JsonTokenType.Number:
                return new JsonLineNode { Kind = JsonValueKind.Number, Text = Encoding.UTF8.GetString(reader.ValueSpan), Line = line };
            case JsonTokenType.True:
                return new JsonLineNode { Kind = JsonValueKind.True, Line = line };
            case JsonTokenType.False:
                return new JsonLineNode { Kind = JsonValueKind.False, Line = line };
            default:
                return new JsonLineNode { Kind = JsonValueKind.Null, Line = line };
        }
    }
}
