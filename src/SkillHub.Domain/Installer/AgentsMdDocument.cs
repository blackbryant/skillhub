using System.Text;

namespace SkillHub.Domain.Installer;

/// <summary>AGENTS.md 中某個 Skill 區塊的位置（字元位移，含結束標記行的換行）。</summary>
public sealed record AgentsMdBlock(int Start, int End, int StartLine, int EndLine, string Text)
{
    /// <summary>LF 正規化後的區塊文字的 sha256（research R11；CRLF 與 LF 檔案相同）。</summary>
    public string Sha256 => AgentsMdDocument.BlockHash(Text);
}

/// <summary>找區塊的結果：<see cref="Error"/> 不為 null 時為 SH-E016 的原因（含行號）。</summary>
public sealed record AgentsMdBlockLookup(AgentsMdBlock? Block, string? Error);

/// <summary>新增、替換、移除後的內容。</summary>
public sealed record AgentsMdEdit(byte[] Content, bool SeparatorAdded, bool IsBlank);

/// <summary>
/// research R11：只動該 Skill 的標記區塊，區塊外的位元組原樣保留（含 BOM 與換行格式）。
/// 標記行去掉行尾空白後必須完全等於 <c>&lt;!-- skillhub:&lt;name&gt; --&gt;</c>／<c>&lt;!-- /skillhub:&lt;name&gt; --&gt;</c>。
/// </summary>
public sealed class AgentsMdDocument
{
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private AgentsMdDocument(bool exists, bool hasBom, string text)
    {
        Exists = exists;
        HasBom = hasBom;
        Text = text;
        NewLine = DetectNewLine(text);
    }

    public bool Exists { get; }

    public bool HasBom { get; }

    /// <summary>BOM 之後的文字。</summary>
    public string Text { get; }

    /// <summary>檔案中第一個換行是 CRLF → <c>\r\n</c>；否則（含空檔、新檔）<c>\n</c>。</summary>
    public string NewLine { get; }

    /// <summary>解析 AGENTS.md；<paramref name="content"/> 為 null 表示檔案不存在。不是 UTF-8 → 回傳 null 與原因。</summary>
    public static (AgentsMdDocument? Document, string? Error) Parse(byte[]? content)
    {
        if (content is null)
        {
            return (new AgentsMdDocument(false, false, ""), null);
        }

        var hasBom = content.AsSpan().StartsWith(Bom);
        var body = hasBom ? content[3..] : content;
        try
        {
            return (new AgentsMdDocument(true, hasBom, StrictUtf8.GetString(body)), null);
        }
        catch (DecoderFallbackException)
        {
            return (null, "AGENTS.md 不是 UTF-8");
        }
    }

    public static string StartMarker(string name) => $"<!-- skillhub:{name} -->";

    public static string EndMarker(string name) => $"<!-- /skillhub:{name} -->";

    /// <summary>LF 正規化後計算 sha256；結尾沒有換行時補一個 <c>\n</c>。</summary>
    public static string BlockHash(string blockText)
    {
        var lf = blockText.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!lf.EndsWith('\n'))
        {
            lf += "\n";
        }

        return Sha256Hex.Of(Encoding.UTF8.GetBytes(lf));
    }

    /// <summary>找這個 Skill 的區塊。沒有任何標記 → Block 與 Error 都是 null。</summary>
    public AgentsMdBlockLookup Find(string name)
    {
        var start = StartMarker(name);
        var end = EndMarker(name);
        var starts = new List<Line>();
        var ends = new List<Line>();
        foreach (var line in Lines())
        {
            var content = line.Content.TrimEnd();
            if (content == start)
            {
                starts.Add(line);
            }
            else if (content == end)
            {
                ends.Add(line);
            }
        }

        if (starts.Count == 0 && ends.Count == 0)
        {
            return new AgentsMdBlockLookup(null, null);
        }

        if (starts.Count > 1 || ends.Count > 1)
        {
            var lines = string.Join("、", starts.Concat(ends).Select(l => l.Number).Order());
            return new AgentsMdBlockLookup(null, $"AGENTS.md 中 {name} 的區塊出現多次（第 {lines} 行）");
        }

        if (starts.Count == 0)
        {
            return new AgentsMdBlockLookup(null, $"AGENTS.md 中 {name} 的區塊不完整：第 {ends[0].Number} 行有結束標記，找不到開始標記");
        }

        if (ends.Count == 0)
        {
            return new AgentsMdBlockLookup(null, $"AGENTS.md 中 {name} 的區塊不完整：第 {starts[0].Number} 行有開始標記，找不到結束標記");
        }

        if (ends[0].Number < starts[0].Number)
        {
            return new AgentsMdBlockLookup(null, $"AGENTS.md 中 {name} 的區塊標記順序相反（第 {ends[0].Number} 行、第 {starts[0].Number} 行）");
        }

        var s = starts[0];
        var e = ends[0];
        return new AgentsMdBlockLookup(new AgentsMdBlock(s.Start, e.End, s.Number, e.Number, Text[s.Start..e.End]), null);
    }

    /// <summary>
    /// 附加區塊（呼叫端已確認沒有既有區塊）。結尾沒有換行時補一個；最後一行不是空行時再加一個空行（<c>separatorAdded</c>）。
    /// </summary>
    public AgentsMdEdit Add(string blockText)
    {
        var block = ToFileNewLine(blockText);
        var sb = new StringBuilder(Text);
        var separator = false;
        if (Text.Length > 0)
        {
            if (!EndsWithNewLine(Text))
            {
                sb.Append(NewLine);
            }

            var current = sb.ToString();
            if (!LastLineIsBlank(current))
            {
                sb.Append(NewLine);
                separator = true;
            }
        }

        sb.Append(block);
        return Build(sb.ToString(), separator);
    }

    /// <summary>以新的區塊取代既有區塊（只換開始到結束標記之間，含標記）。</summary>
    public AgentsMdEdit Replace(AgentsMdBlock existing, string blockText, bool separatorAdded)
    {
        var block = ToFileNewLine(blockText);
        var text = Text[..existing.Start] + block + Text[existing.End..];
        return Build(text, separatorAdded);
    }

    /// <summary>移除區塊；<paramref name="separatorAdded"/> 且區塊前一行是空行時一併移除那一行。</summary>
    public AgentsMdEdit Remove(AgentsMdBlock existing, bool separatorAdded)
    {
        var start = existing.Start;
        if (separatorAdded && start > 0)
        {
            // 區塊前一行（空行）的長度：CRLF 2、LF 1；前一行不是空行時不動
            var before = Text[..start];
            var width = before.EndsWith("\r\n", StringComparison.Ordinal) ? 2 : before.EndsWith('\n') ? 1 : 0;
            if (width > 0)
            {
                var rest = before[..^width];
                if (rest.Length == 0 || rest.EndsWith('\n'))
                {
                    start -= width;
                }
            }
        }

        var text = Text[..start] + Text[existing.End..];
        return Build(text, false);
    }

    private AgentsMdEdit Build(string text, bool separatorAdded)
    {
        var body = Encoding.UTF8.GetBytes(text);
        var content = HasBom ? [.. Bom, .. body] : body;
        return new AgentsMdEdit(content, separatorAdded, string.IsNullOrWhiteSpace(text));
    }

    private string ToFileNewLine(string blockText)
    {
        var lf = blockText.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!lf.EndsWith('\n'))
        {
            lf += "\n";
        }

        return NewLine == "\n" ? lf : lf.Replace("\n", NewLine, StringComparison.Ordinal);
    }

    private static bool EndsWithNewLine(string text) => text.EndsWith('\n');

    /// <summary>文字以換行結尾時，最後一行（換行之前的那一行）是否為空白行。</summary>
    private static bool LastLineIsBlank(string text)
    {
        var withoutFinal = text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text[..^1];
        if (withoutFinal.Length == 0)
        {
            return true;
        }

        var lastBreak = withoutFinal.LastIndexOf('\n');
        var lastLine = lastBreak < 0 ? withoutFinal : withoutFinal[(lastBreak + 1)..];
        return string.IsNullOrWhiteSpace(lastLine);
    }

    private static string DetectNewLine(string text)
    {
        var i = text.IndexOf('\n');
        return i > 0 && text[i - 1] == '\r' ? "\r\n" : "\n";
    }

    private IEnumerable<Line> Lines()
    {
        var number = 1;
        var position = 0;
        while (position < Text.Length)
        {
            var newline = Text.IndexOf('\n', position);
            var end = newline < 0 ? Text.Length : newline + 1;
            var content = Text[position..(newline < 0 ? Text.Length : newline)].TrimEnd('\r');
            yield return new Line(number, position, end, content);
            number++;
            position = end;
        }
    }

    private sealed record Line(int Number, int Start, int End, string Content);
}
