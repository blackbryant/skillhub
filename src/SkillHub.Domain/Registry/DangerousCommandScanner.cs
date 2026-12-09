namespace SkillHub.Domain.Registry;

/// <summary>
/// 一行命中的危險指令。<see cref="LineText"/> 只在記憶體中比對例外，**不寫進** Gate Report 的訊息（data-model CommandHit）。
/// </summary>
public sealed record CommandHit(string File, int LineNumber, string LineText, IReadOnlyList<string> RuleIds);

/// <summary>逐行比對危險指令（research R8）。規則逾時會丟出 <see cref="System.Text.RegularExpressions.RegexMatchTimeoutException"/>，呼叫端回報 SH-E313。</summary>
public static class DangerousCommandScanner
{
    public const string ExceptionsFileName = "skillhub-exceptions.yml";

    /// <param name="file">相對 repo 根目錄、<c>/</c> 分隔。</param>
    public static IReadOnlyList<CommandHit> Scan(DangerousCommandPolicy policy, string file, string text)
    {
        var hits = new List<CommandHit>();
        var lines = TextEncodingRules.SplitLines(text);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Length == 0)
            {
                continue;
            }

            List<string>? rules = null;
            foreach (var rule in policy.Rules)
            {
                if (rule.Pattern.IsMatch(line))
                {
                    (rules ??= []).Add(rule.Id);
                }
            }

            if (rules is not null)
            {
                hits.Add(new CommandHit(file, i + 1, line, rules));
            }
        }

        return hits;
    }

    /// <summary>例外清單本身不掃描（它的內容就是被登記的指令）。</summary>
    public static bool IsExceptionsFile(string file) =>
        string.Equals(file[(file.LastIndexOf('/') + 1)..], ExceptionsFileName, StringComparison.Ordinal);
}
