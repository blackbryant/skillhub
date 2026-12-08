using System.Text.RegularExpressions;
using SkillHub.Domain.Model;

namespace SkillHub.Domain.Conversion;

public enum CliSyntaxRuleKind
{
    /// <summary>指令內容的每一行以 <see cref="CliSyntaxRule.Pattern"/> 比對。</summary>
    BodyPattern,

    /// <summary>描述資訊最上層的鍵（<see cref="CliSyntaxRule.Key"/>）。</summary>
    FrontmatterKey,

    /// <summary>描述資訊 <c>arguments</c> 宣告的具名參數 <c>$名稱</c>。</summary>
    DeclaredArgument,
}

/// <summary>contracts/cli-syntax.md 的一列。<see cref="Code"/> 為 SH-E212（拒絕）或 SH-W21x（警告）。</summary>
public sealed record CliSyntaxRule(CliTarget Cli, string Id, CliSyntaxRuleKind Kind, string Code, string Syntax, Regex? Pattern = null, string? Key = null);

/// <summary>contracts/cli-syntax.md 的資料表（research R5）。警告改拒絕只需改這裡的碼。</summary>
public static class CliSyntaxRules
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    public static IReadOnlyList<CliSyntaxRule> All { get; } =
    [
        new(CliTarget.Claude, "C1", CliSyntaxRuleKind.BodyPattern, ErrorCodes.ConversionAutoExecSyntax, "!`",
            new Regex("!`", RegexOptions.CultureInvariant, Timeout)),
        new(CliTarget.Claude, "C2", CliSyntaxRuleKind.BodyPattern, ErrorCodes.ConversionAutoExecSyntax, "```!",
            new Regex(@"^[ \t]*(`{3,}|~{3,})[ \t]*!", RegexOptions.CultureInvariant, Timeout)),
        new(CliTarget.Claude, "C3", CliSyntaxRuleKind.FrontmatterKey, ErrorCodes.ConversionAutoExecSyntax, "hooks", Key: "hooks"),
        new(CliTarget.Claude, "C4", CliSyntaxRuleKind.BodyPattern, ErrorCodes.ConversionClaudeSubstitution, "$ARGUMENTS",
            new Regex(@"\$ARGUMENTS(\[\d+\])?", RegexOptions.CultureInvariant, Timeout)),
        new(CliTarget.Claude, "C5", CliSyntaxRuleKind.BodyPattern, ErrorCodes.ConversionClaudeSubstitution, "$N",
            new Regex(@"(?<!\\)\$\d+", RegexOptions.CultureInvariant, Timeout)),
        new(CliTarget.Claude, "C6", CliSyntaxRuleKind.DeclaredArgument, ErrorCodes.ConversionClaudeSubstitution, "$名稱", Key: "arguments"),
        new(CliTarget.Claude, "C7", CliSyntaxRuleKind.BodyPattern, ErrorCodes.ConversionClaudeSubstitution, "${CLAUDE_",
            new Regex(@"\$\{CLAUDE_[A-Za-z0-9_]*\}?", RegexOptions.CultureInvariant, Timeout)),
        new(CliTarget.Claude, "C8", CliSyntaxRuleKind.FrontmatterKey, ErrorCodes.ConversionClaudeAllowedTools, "allowed-tools", Key: "allowed-tools"),
    ];
}

/// <summary>
/// contracts/cli-syntax.md：依本次目標 CLI 掃描指令內容與描述資訊最上層的鍵。
/// 拒絕類（SH-E212）每條規則一則；替換類（C4–C7）合併成一則 SH-W210。同一行只列一次。
/// </summary>
public static class CliSyntaxScanner
{
    public static (IReadOnlyList<ValidationIssue> Errors, IReadOnlyList<ValidationIssue> Warnings) Scan(SkillSnapshot skill, CliTarget target)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var cli = target.ToValue();
        var lines = skill.Body.Split('\n');
        var errors = new List<ValidationIssue>();
        var warnings = new List<ValidationIssue>();
        var substitutions = new List<(int Line, int Column, string Text)>();

        foreach (var rule in CliSyntaxRules.All.Where(r => r.Cli == target))
        {
            switch (rule.Kind)
            {
                case CliSyntaxRuleKind.FrontmatterKey:
                    if (skill.TopLevelKey(rule.Key!) is { } entry)
                    {
                        (rule.Code == ErrorCodes.ConversionAutoExecSyntax ? errors : warnings).Add(KeyIssue(rule, cli, entry.KeyLine));
                    }

                    break;
                case CliSyntaxRuleKind.BodyPattern when rule.Code == ErrorCodes.ConversionAutoExecSyntax:
                    var hits = Matches(lines, skill.Document.BodyStartLine, rule.Pattern!).Select(h => h.Line).Distinct().Order().ToList();
                    if (hits.Count > 0)
                    {
                        errors.Add(new ValidationIssue(
                            rule.Code,
                            ErrorCodes.BodyField,
                            hits[0],
                            $"{cli}：指令內容{LineList(hits)}有 Claude Code 會自動執行指令的語法「{rule.Syntax}」",
                            "移除這個語法；需要執行的步驟請寫成文字說明，由使用者自行執行"));
                    }

                    break;
                case CliSyntaxRuleKind.BodyPattern:
                    substitutions.AddRange(Matches(lines, skill.Document.BodyStartLine, rule.Pattern!));
                    break;
                case CliSyntaxRuleKind.DeclaredArgument:
                    foreach (var name in DeclaredArguments(skill.TopLevelKey(rule.Key!)))
                    {
                        var pattern = new Regex(@"(?<!\\)\$" + Regex.Escape(name) + "(?![A-Za-z0-9_])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                        substitutions.AddRange(Matches(lines, skill.Document.BodyStartLine, pattern));
                    }

                    break;
            }
        }

        if (substitutions.Count > 0)
        {
            var ordered = substitutions.OrderBy(h => h.Line).ThenBy(h => h.Column).ToList();
            var hitLines = ordered.Select(h => h.Line).Distinct().ToList();
            var syntax = ordered.Select(h => SyntaxName(h.Text)).Distinct(StringComparer.Ordinal);
            warnings.Add(new ValidationIssue(
                ErrorCodes.ConversionClaudeSubstitution,
                ErrorCodes.BodyField,
                hitLines[0],
                $"{cli}：{LineList(hitLines)}的 {string.Join("、", syntax)} 會被 Claude Code 替換",
                "確認這些文字在 Claude Code 中被替換是預期的；要保留字面文字時在 $ 前加反斜線（例如 \\$1）"));
        }

        return (ValidationIssue.Sort(errors), ValidationIssue.Sort(warnings));
    }

    private static List<(int Line, int Column, string Text)> Matches(string[] lines, int startLine, Regex pattern)
    {
        var found = new List<(int Line, int Column, string Text)>();
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (Match match in pattern.Matches(lines[i]))
            {
                found.Add((startLine + i, match.Index, match.Value));
            }
        }

        return found;
    }

    private static ValidationIssue KeyIssue(CliSyntaxRule rule, string cli, int line) =>
        rule.Code == ErrorCodes.ConversionAutoExecSyntax
            ? new ValidationIssue(rule.Code, rule.Key!, line,
                $"{cli}：描述資訊的 {rule.Key} 會讓 Claude Code 在 Skill 啟用期間自動執行指令",
                $"移除 {rule.Key}；需要執行的步驟請寫成文字說明，由使用者自行執行")
            : new ValidationIssue(rule.Code, rule.Key!, line,
                $"{cli}：{rule.Key} 列出的工具在 Skill 啟用後不會再詢問使用者",
                $"確認列出的工具可以不經詢問使用；不需要時移除 {rule.Key}");

    /// <summary><c>$ARGUMENTS[0]</c> 顯示為 <c>$ARGUMENTS</c>；<c>${CLAUDE_X}</c> 原樣；其他原樣。</summary>
    private static string SyntaxName(string text) =>
        text.StartsWith("$ARGUMENTS", StringComparison.Ordinal) ? "$ARGUMENTS" : text;

    /// <summary>描述資訊 <c>arguments</c>：YAML 清單，或以空白／逗號分隔的字串。</summary>
    private static IEnumerable<string> DeclaredArguments(FieldEntry? entry)
    {
        if (entry is null)
        {
            return [];
        }

        var values = entry.Value.Kind switch
        {
            FieldKind.Sequence => entry.Value.Items.Where(i => i.Kind == FieldKind.Scalar).Select(i => i.Scalar),
            FieldKind.Scalar => entry.Value.Scalar?.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries) ?? [],
            _ => [],
        };
        return values.Where(v => !string.IsNullOrEmpty(v) && Regex.IsMatch(v!, "^[A-Za-z_][A-Za-z0-9_]*$")).Select(v => v!).Distinct(StringComparer.Ordinal);
    }

    private static string LineList(IReadOnlyList<int> lines) => $"第 {string.Join("、", lines)} 行";
}

/// <summary>research R3：說明或指令內容中有 SkillHub 區塊標記格式的文字 → SH-E213（只在目標含 codex 時呼叫）。</summary>
public static class SkillHubMarkerScanner
{
    private static readonly Regex Marker = new(@"<!--\s*/?\s*skillhub:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static ValidationIssue? Scan(SkillSnapshot skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var hits = new List<(int Line, string Field)>();
        if (skill.TopLevelKey("description") is { } description && Marker.IsMatch(skill.Metadata.Description))
        {
            hits.Add((description.Value.Line, "description"));
        }

        var lines = skill.Body.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (Marker.IsMatch(lines[i]))
            {
                hits.Add((skill.Document.BodyStartLine + i, ErrorCodes.BodyField));
            }
        }

        if (hits.Count == 0)
        {
            return null;
        }

        return new ValidationIssue(
            ErrorCodes.ConversionMarkerConflict,
            hits[0].Field,
            hits[0].Line,
            $"第 {string.Join("、", hits.Select(h => h.Line))} 行有 SkillHub 區塊標記「<!-- skillhub:」，會讓 AGENTS.md 區塊切錯",
            "移除或改寫這段文字");
    }
}
