using SkillHub.Application.Registry;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Registry.Cli.Output;

/// <summary>
/// <c>$GITHUB_STEP_SUMMARY</c> 的 Markdown（research R12）：每個 Skill 一張表；採用的例外另列一節並註明「須安全負責人核准」。
/// 表格中的文字跳脫 <c>|</c>、換行與 HTML 角括號，避免 Skill 內容改變版面。
/// </summary>
public static class GateMarkdownWriter
{
    public static string Render(GateReport report)
    {
        var summary = report.Summary;
        var lines = new List<string>
        {
            $"## SkillHub Registry 品質閘門：{(report.Passed ? "通過 ✅" : "失敗 ❌")}",
            "",
            $"Skill {summary.Skills} 個（通過 {summary.PassedSkills}、失敗 {summary.FailedSkills}），錯誤 {summary.Errors}、警告 {summary.Warnings}。",
            "",
        };

        foreach (var skill in report.Skills)
        {
            lines.Add($"### {Escape(skill.Path)}（{Escape(skill.Name ?? "讀不到名稱")}）：{(skill.Passed ? "通過" : "失敗")}");
            lines.Add("");
            AddTable(lines, skill.Checks);
            if (skill.ExceptionsUsed.Count > 0)
            {
                lines.Add("");
                lines.Add("**採用的危險指令例外（須安全負責人核准）**");
                lines.Add("");
                lines.Add("| 檔案 | 行號 | 規則 | 理由 |");
                lines.Add("| --- | --- | --- | --- |");
                foreach (var used in skill.ExceptionsUsed)
                {
                    lines.Add($"| {Escape(used.File)} | {used.LineNumber} | {Escape(string.Join(", ", used.Rules))} | {Escape(used.Reason)} |");
                }
            }

            lines.Add("");
        }

        lines.Add("### repository");
        lines.Add("");
        AddTable(lines, report.Repository);
        return string.Join("\n", lines) + "\n";
    }

    private static void AddTable(List<string> lines, IReadOnlyList<CheckResult> checks)
    {
        lines.Add("| 檢查 | 結果 | 碼 | 檔案 | 行號 | 原因 | 修正方式 |");
        lines.Add("| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var check in checks)
        {
            var status = check.Status switch
            {
                CheckStatus.Pass => "通過",
                CheckStatus.Fail => "失敗",
                _ => "略過",
            };
            if (check.Issues.Count == 0)
            {
                lines.Add($"| {check.Check.ToSchemaName()} | {status} | | | | {Escape(check.SkippedReason ?? "")} | |");
                continue;
            }

            foreach (var issue in check.Issues)
            {
                var label = issue.Severity == Severity.Error ? status : "警告";
                lines.Add($"| {check.Check.ToSchemaName()} | {label} | {issue.Code} | {Escape(issue.File)} | {issue.Line} | {Escape(issue.Message)} | {Escape(issue.Suggestion)} |");
            }
        }
    }

    internal static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);
}
