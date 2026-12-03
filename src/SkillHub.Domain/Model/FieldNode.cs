namespace SkillHub.Domain.Model;

public enum FieldKind
{
    Scalar,
    Sequence,
    Mapping,
}

/// <summary>mapping 中的一組鍵值，保留鍵所在的檔案行號。</summary>
public sealed record FieldEntry(string Key, int KeyLine, FieldNode Value);

/// <summary>
/// 不依賴 YAML 函式庫的描述資訊節點樹。<see cref="Line"/> 是檔案中的 1-based 行號。
/// </summary>
public sealed class FieldNode
{
    private FieldNode(FieldKind kind, string? scalar, IReadOnlyList<FieldNode> items, IReadOnlyList<FieldEntry> entries, int line)
    {
        Kind = kind;
        Scalar = scalar;
        Items = items;
        Entries = entries;
        Line = line;
    }

    public FieldKind Kind { get; }

    /// <summary>純量值；YAML 的 null（空值、~、null）為 <c>null</c>。</summary>
    public string? Scalar { get; }

    public IReadOnlyList<FieldNode> Items { get; }

    public IReadOnlyList<FieldEntry> Entries { get; }

    public int Line { get; }

    public static FieldNode ForScalar(string? value, int line) => new(FieldKind.Scalar, value, [], [], line);

    public static FieldNode ForSequence(IReadOnlyList<FieldNode> items, int line) => new(FieldKind.Sequence, null, items, [], line);

    public static FieldNode ForMapping(IReadOnlyList<FieldEntry> entries, int line) => new(FieldKind.Mapping, null, [], entries, line);
}
