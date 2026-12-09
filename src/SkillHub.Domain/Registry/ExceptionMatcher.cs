using SkillHub.Domain.Model;

namespace SkillHub.Domain.Registry;

public sealed record ExceptionMatchResult(IReadOnlyList<GateIssue> Issues, IReadOnlyList<UsedException> Used);

/// <summary>
/// 命中與例外清單比對（research R8）：命中行（去掉行尾 <c>\r</c>）與登記的 <c>line</c> 序數完全相同、檔案也相同才算登記。
/// 一筆登記涵蓋該行所有規則與同檔內容相同的所有行。
/// </summary>
public static class ExceptionMatcher
{
    /// <param name="skillDirectory">Skill 資料夾相對 repo 根目錄的路徑。</param>
    /// <param name="list">例外清單；null＝沒有清單或清單無效（所有命中都是 SH-E302）。</param>
    public static ExceptionMatchResult Match(
        IReadOnlyList<CommandHit> hits,
        ExceptionList? list,
        string skillDirectory,
        string exceptionsFile,
        IReadOnlyDictionary<string, DangerousCommandRule> rules)
    {
        var issues = new List<GateIssue>();
        var used = new List<UsedException>();
        var matchedEntries = new HashSet<ExceptionEntry>();
        var prefix = skillDirectory.TrimEnd('/') + "/";

        foreach (var hit in hits)
        {
            var entry = list?.Entries.FirstOrDefault(e =>
                string.Equals(prefix + e.File, hit.File, StringComparison.Ordinal)
                && string.Equals(e.Line, hit.LineText, StringComparison.Ordinal));

            if (entry is not null)
            {
                matchedEntries.Add(entry);
                used.Add(new UsedException(entry.File, entry.Line, hit.LineNumber, hit.RuleIds, entry.Reason));
                issues.Add(new GateIssue(
                    ErrorCodes.ExceptionUsed, hit.File, hit.LineNumber,
                    $"使用例外：{entry.File} 第 {hit.LineNumber} 行，理由「{entry.Reason}」。須安全負責人核准",
                    "確認這個例外已經過安全負責人核准")
                { Rule = string.Join(",", hit.RuleIds) });
                continue;
            }

            foreach (var ruleId in hit.RuleIds)
            {
                var description = rules.TryGetValue(ruleId, out var rule) ? rule.Description : ruleId;
                issues.Add(new GateIssue(
                    ErrorCodes.DangerousCommand, hit.File, hit.LineNumber,
                    $"危險指令「{description}」（規則 {ruleId}）未登記在例外清單",
                    $"移除這個指令；確實需要時，把整行原文登記到 {DangerousCommandScanner.ExceptionsFileName} 並寫明理由，例外需安全負責人核准")
                { Rule = ruleId });
            }
        }

        if (list is not null)
        {
            foreach (var entry in list.Entries.Where(e => !matchedEntries.Contains(e)))
            {
                issues.Add(new GateIssue(
                    ErrorCodes.StaleException, exceptionsFile, entry.SourceLine,
                    $"例外清單有過期項目：{entry.File}（第 {entry.SourceLine} 行登記的內容沒有對應到任何命中）",
                    "刪除這筆登記，或確認登記的整行內容與檔案完全相同"));
            }
        }

        return new ExceptionMatchResult(issues, used.OrderBy(u => u.File, StringComparer.Ordinal).ThenBy(u => u.LineNumber).ToList());
    }
}
