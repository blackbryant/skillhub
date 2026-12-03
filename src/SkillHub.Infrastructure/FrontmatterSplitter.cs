namespace SkillHub.Infrastructure;

/// <summary>切割結果。<see cref="IsValid"/> 為 false 代表缺少描述資訊區塊或沒有結尾（SH-E103）。</summary>
public sealed record SplitResult(bool IsValid, int StartLine, int EndLine, string Yaml, string Body, int BodyStartLine)
{
    public static SplitResult Invalid { get; } = new(false, 1, 0, "", "", 0);
}

/// <summary>research R3：第 1 行必須是 <c>---</c>，往下第一個 <c>---</c> 是結尾。LF 與 CRLF 行號相同。</summary>
public static class FrontmatterSplitter
{
    private const string Delimiter = "---";

    public static SplitResult Split(string text)
    {
        var lines = text.Split('\n');

        if (!IsDelimiter(lines[0]))
        {
            return SplitResult.Invalid;
        }

        for (var i = 1; i < lines.Length; i++)
        {
            if (!IsDelimiter(lines[i]))
            {
                continue;
            }

            var yaml = string.Join('\n', lines[1..i].Select(TrimCarriageReturn));
            var body = string.Join('\n', lines[(i + 1)..].Select(TrimCarriageReturn));
            var endLine = i + 1;
            return new SplitResult(true, 1, endLine, yaml, body, endLine + 1);
        }

        return SplitResult.Invalid;
    }

    private static bool IsDelimiter(string line) => line.TrimEnd() == Delimiter;

    private static string TrimCarriageReturn(string line) => line.EndsWith('\r') ? line[..^1] : line;
}
