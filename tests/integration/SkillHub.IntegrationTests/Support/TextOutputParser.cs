namespace SkillHub.IntegrationTests.Support;

public sealed record ParsedIssue(string Severity, string Code, string Field, int Line);

/// <summary>解析文字輸出中每一行 ERROR／WARN 的「代碼、欄位、行號」。</summary>
public static class TextOutputParser
{
    public static List<ParsedIssue> Parse(string stdout)
    {
        var issues = new List<ParsedIssue>();
        foreach (var raw in stdout.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            string severity;
            if (line.StartsWith("ERROR ", StringComparison.Ordinal))
            {
                severity = "error";
            }
            else if (line.StartsWith("WARN ", StringComparison.Ordinal))
            {
                severity = "warning";
            }
            else
            {
                continue;
            }

            // <LABEL> <code> <field> (第 N 行): ... 或 <LABEL> <code> <field>: ...
            var rest = line[(line.IndexOf(' ') + 1)..];
            var code = rest[..rest.IndexOf(' ')];
            var head = rest[(code.Length + 1)..];
            head = head[..head.IndexOf(": ", StringComparison.Ordinal)];
            var lineNo = 0;
            var paren = head.LastIndexOf(" (第 ", StringComparison.Ordinal);
            if (paren >= 0)
            {
                lineNo = int.Parse(head[(paren + 4)..head.IndexOf(" 行)", StringComparison.Ordinal)]);
                head = head[..paren];
            }

            issues.Add(new ParsedIssue(severity, code, head, lineNo));
        }

        return issues;
    }
}
