using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SkillHub.Application.Conversion;
using SkillHub.Domain.Model;

namespace SkillHub.Cli;

/// <summary>002 contracts/cli-convert.md 文字輸出。碼、欄位、行號、檔案清單與 JSON 一致。</summary>
public static class ConvertTextWriter
{
    private const string Indent = "      ";
    private const string SuggestionIndent = "           → ";
    private const string Green = "\u001b[32m";
    private const string Red = "\u001b[31m";
    private const string Yellow = "\u001b[33m";
    private const string Reset = "\u001b[0m";

    public static void Write(ConversionReport report, TextWriter output, string workingDirectory, bool color)
    {
        foreach (var result in report.Results)
        {
            var status = result.Passed ? Paint("OK  ", Green, color) : Paint("FAIL", Red, color);
            var identity = result.Name is null ? "" : $"  {result.Name} {result.Version}";
            output.WriteLine($"{status}  {PathDisplay.ToDisplay(result.Path, workingDirectory)}{identity}");

            foreach (var target in result.Targets.Where(t => t.Files.Count > 0))
            {
                var label = target.Cli.ToValue();
                var continuation = new string(' ', Indent.Length + label.Length + 2);
                output.WriteLine($"{Indent}{label}  {target.Files[0]}");
                foreach (var file in target.Files.Skip(1))
                {
                    output.WriteLine($"{continuation}{file}");
                }
            }

            var minCli = result.Targets.Where(t => t.MinCli is not null).Select(t => $"{t.Cli.ToValue()} {t.MinCli}").ToList();
            if (result.Passed && minCli.Count > 0)
            {
                output.WriteLine($"{Indent}最低版本：{string.Join("、", minCli)}");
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

        var summary = report.Summary;
        output.WriteLine($"轉換 {summary.Total} 份 Skill：{summary.Passed} 成功、{summary.Failed} 失敗；錯誤 {summary.Errors} 筆、警告 {summary.Warnings} 筆；輸出資料夾 {PathDisplay.ToDisplay(Path.GetFullPath(report.OutputDirectory), workingDirectory)}");
    }

    private static void WriteIssue(TextWriter output, string label, ValidationIssue issue)
    {
        var location = issue.Line > 0 ? $" (第 {issue.Line} 行)" : "";
        output.WriteLine($"{Indent}{label} {issue.Code} {issue.Field}{location}: {issue.Message}");
        output.WriteLine($"{SuggestionIndent}{issue.Suggestion}");
    }

    private static string Paint(string text, string colorCode, bool color) => color ? colorCode + text + Reset : text;
}

/// <summary>
/// 002 contracts/conversion-result.schema.json。<c>--format json</c> 與 <c>--ci</c> 只差 <c>mode</c>；LF、UTF-8 無 BOM、中文不跳脫。
/// </summary>
public static class ConvertJsonWriter
{
    public const string SchemaVersion = "1.0";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(ConversionReport report, TextWriter output, string workingDirectory, string mode)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, Options))
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", SchemaVersion);
            json.WriteStartObject("tool");
            json.WriteString("name", "skillhub");
            json.WriteString("version", CliApp.ToolVersion);
            json.WriteEndObject();
            json.WriteString("mode", mode);
            json.WriteBoolean("passed", report.Passed);
            json.WriteString("outputDirectory", PathDisplay.ToDisplay(Path.GetFullPath(report.OutputDirectory), workingDirectory));

            var summary = report.Summary;
            json.WriteStartObject("summary");
            json.WriteNumber("total", summary.Total);
            json.WriteNumber("passed", summary.Passed);
            json.WriteNumber("failed", summary.Failed);
            json.WriteNumber("errors", summary.Errors);
            json.WriteNumber("warnings", summary.Warnings);
            json.WriteEndObject();

            json.WriteStartArray("results");
            foreach (var result in report.Results)
            {
                WriteResult(json, result, workingDirectory);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        // 與 001 JsonReportWriter 相同：結構性換行統一成 LF
        output.Write(Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n"));
        output.Write('\n');
    }

    private static void WriteResult(Utf8JsonWriter json, SkillConversionResult result, string workingDirectory)
    {
        json.WriteStartObject();
        json.WriteString("path", PathDisplay.ToDisplay(Path.GetFullPath(result.Path), workingDirectory));
        json.WriteBoolean("passed", result.Passed);
        WriteNullable(json, "name", result.Name);
        WriteNullable(json, "version", result.Version);

        json.WriteStartArray("targets");
        foreach (var target in result.Targets)
        {
            json.WriteStartObject();
            json.WriteString("cli", target.Cli.ToValue());
            WriteNullable(json, "minCli", target.MinCli);
            json.WriteStartArray("files");
            foreach (var file in target.Files)
            {
                json.WriteStringValue(file);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        WriteIssues(json, "errors", result.Errors);
        WriteIssues(json, "warnings", result.Warnings);
        json.WriteEndObject();
    }

    private static void WriteNullable(Utf8JsonWriter json, string name, string? value)
    {
        if (value is null)
        {
            json.WriteNull(name);
        }
        else
        {
            json.WriteString(name, value);
        }
    }

    private static void WriteIssues(Utf8JsonWriter json, string name, IReadOnlyList<ValidationIssue> issues)
    {
        json.WriteStartArray(name);
        foreach (var issue in issues)
        {
            json.WriteStartObject();
            json.WriteString("code", issue.Code);
            json.WriteString("severity", issue.Severity == Severity.Error ? "error" : "warning");
            json.WriteString("field", issue.Field);
            json.WriteNumber("line", issue.Line);
            json.WriteString("message", issue.Message);
            json.WriteString("suggestion", issue.Suggestion);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }
}
