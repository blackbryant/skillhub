using SkillHub.Application.Registry;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Registry.Cli.Output;

/// <summary>人看的文字報告（stdout，<c>--format text</c>）。</summary>
public static class GateTextWriter
{
    public static string Render(GateReport report)
    {
        var lines = new List<string>();
        foreach (var skill in report.Skills)
        {
            lines.Add($"{(skill.Passed ? "通過" : "失敗")}  {skill.Path}（{skill.Name ?? "讀不到名稱"}）");
            AddChecks(lines, skill.Checks);
            foreach (var used in skill.ExceptionsUsed)
            {
                lines.Add($"    使用例外：{used.File} 第 {used.LineNumber} 行（規則 {string.Join(",", used.Rules)}）理由「{used.Reason}」，須安全負責人核准");
            }
        }

        lines.Add($"{(report.Repository.All(c => c.Status == CheckStatus.Pass) ? "通過" : "失敗")}  repository");
        AddChecks(lines, report.Repository);

        var summary = report.Summary;
        lines.Add($"結果：{(report.Passed ? "通過" : "失敗")}。Skill {summary.Skills} 個（通過 {summary.PassedSkills}、失敗 {summary.FailedSkills}），錯誤 {summary.Errors}、警告 {summary.Warnings}");
        return string.Join("\n", lines) + "\n";
    }

    private static void AddChecks(List<string> lines, IReadOnlyList<CheckResult> checks)
    {
        foreach (var check in checks)
        {
            var status = check.Status switch
            {
                CheckStatus.Pass => "通過",
                CheckStatus.Fail => "失敗",
                _ => $"略過（{check.SkippedReason}）",
            };
            lines.Add($"  {check.Check.ToSchemaName(),-20} {status}");
            foreach (var issue in check.Issues)
            {
                var kind = issue.Severity == Severity.Error ? "錯誤" : "警告";
                lines.Add($"    {kind} {issue.Code} {issue.File}:{issue.Line} {issue.Message}");
                lines.Add($"      建議：{issue.Suggestion}");
            }
        }
    }
}
