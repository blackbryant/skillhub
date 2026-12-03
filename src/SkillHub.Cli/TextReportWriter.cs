using SkillHub.Application;
using SkillHub.Domain.Model;

namespace SkillHub.Cli;

/// <summary>人看的文字輸出（contracts/cli-validate.md）。代碼、欄位、行號與 JSON 輸出一致（SC-003）。</summary>
public static class TextReportWriter
{
    private const string Indent = "      ";
    private const string SuggestionIndent = "           → ";
    private const string Green = "\u001b[32m";
    private const string Red = "\u001b[31m";
    private const string Yellow = "\u001b[33m";
    private const string Reset = "\u001b[0m";

    public static void Write(ValidationReport report, TextWriter output, string workingDirectory, bool color)
    {
        foreach (var result in report.Results)
        {
            var path = PathDisplay.ToDisplay(result.Path, workingDirectory);
            var status = result.Passed ? Paint("PASS", Green, color) : Paint("FAIL", Red, color);
            output.WriteLine($"{status}  {path}");

            if (result.Skill is { } skill)
            {
                output.WriteLine($"{Indent}name={skill.Name}  version={skill.Version}  owner={skill.Owner}  targets={string.Join(",", skill.Targets.Select(t => t.ToValue()))}");
                if (skill.Scripts.Count > 0)
                {
                    output.WriteLine($"{Indent}scripts: {string.Join(", ", skill.Scripts)}");
                }
            }

            foreach (var error in result.Errors)
            {
                WriteIssue(output, Paint("ERROR", Red, color), error);
            }

            foreach (var warning in result.Warnings)
            {
                WriteIssue(output, Paint("WARN", Yellow, color), warning);
            }

            output.WriteLine();
        }

        var passed = report.Results.Count(r => r.Passed);
        var errors = report.Results.Sum(r => r.Errors.Count);
        var warnings = report.Results.Sum(r => r.Warnings.Count);
        output.WriteLine($"驗證 {report.Results.Count} 份 Skill：{passed} 通過、{report.Results.Count - passed} 失敗；錯誤 {errors} 筆、警告 {warnings} 筆");
    }

    private static void WriteIssue(TextWriter output, string label, ValidationIssue issue)
    {
        var location = issue.Line > 0 ? $" (第 {issue.Line} 行)" : "";
        output.WriteLine($"{Indent}{label} {issue.Code} {issue.Field}{location}: {issue.Message}");
        output.WriteLine($"{SuggestionIndent}{issue.Suggestion}");
    }

    private static string Paint(string text, string colorCode, bool color) => color ? colorCode + text + Reset : text;
}
