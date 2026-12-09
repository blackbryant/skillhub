using SkillHub.Application.Registry;
using SkillHub.Domain.Model;

namespace SkillHub.Registry.Cli.Output;

/// <summary>
/// GitHub workflow annotations（research R12）：<c>::error file=…,line=…,title=SH-E302::訊息</c>，警告用 <c>::warning</c>。
/// 訊息跳脫 <c>%</c>、<c>\r</c>、<c>\n</c>；屬性另外跳脫 <c>:</c>、<c>,</c>。跳脫後每筆一定是單一行，訊息中的 <c>::</c> 不會形成新指令。
/// </summary>
public static class GitHubAnnotationWriter
{
    public static string Render(GateReport report)
    {
        var lines = report.AllIssues
            .Select(issue =>
            {
                var command = issue.Severity == Severity.Error ? "error" : "warning";
                var properties = $"file={Property(issue.File)},line={Math.Max(issue.Line, 1)},title={Property(issue.Code)}";
                return $"::{command} {properties}::{Data(issue.Message + " 建議：" + issue.Suggestion)}";
            })
            .ToList();
        return lines.Count == 0 ? "" : string.Join("\n", lines) + "\n";
    }

    public static string Data(string value) =>
        value.Replace("%", "%25", StringComparison.Ordinal)
            .Replace("\r", "%0D", StringComparison.Ordinal)
            .Replace("\n", "%0A", StringComparison.Ordinal);

    public static string Property(string value) =>
        Data(value)
            .Replace(":", "%3A", StringComparison.Ordinal)
            .Replace(",", "%2C", StringComparison.Ordinal);
}
