using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SkillHub.Application;
using SkillHub.Domain.Model;

namespace SkillHub.Cli;

/// <summary>
/// 機器可讀輸出（contracts/validation-result.schema.json）。<c>--format json</c> 與 <c>--ci</c> 只差 <c>mode</c>（SC-003）。
/// 一律以 LF 換行、UTF-8 無 BOM、中文不跳脫。
/// </summary>
public static class JsonReportWriter
{
    public const string SchemaVersion = "1.0";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(ValidationReport report, TextWriter output, string workingDirectory, string mode)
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

            var passed = report.Results.Count(r => r.Passed);
            json.WriteStartObject("summary");
            json.WriteNumber("total", report.Results.Count);
            json.WriteNumber("passed", passed);
            json.WriteNumber("failed", report.Results.Count - passed);
            json.WriteNumber("errors", report.Results.Sum(r => r.Errors.Count));
            json.WriteNumber("warnings", report.Results.Sum(r => r.Warnings.Count));
            json.WriteEndObject();

            json.WriteStartArray("results");
            foreach (var result in report.Results)
            {
                WriteResult(json, result, workingDirectory);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        // .NET 8 的 Utf8JsonWriter 以 Environment.NewLine 縮排；統一成 LF，讓各平台輸出逐位元組相同。
        // 字串值內的換行會被跳脫成 \n，所以這裡只會換到結構性的換行。
        var text = Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n");
        output.Write(text);
        output.Write('\n');
    }

    private static void WriteResult(Utf8JsonWriter json, SkillValidationResult result, string workingDirectory)
    {
        json.WriteStartObject();
        json.WriteString("path", PathDisplay.ToDisplay(result.Path, workingDirectory));
        json.WriteBoolean("passed", result.Passed);

        if (result.Skill is { } skill)
        {
            json.WriteStartObject("skill");
            json.WriteString("name", skill.Name);
            json.WriteString("version", skill.Version);
            json.WriteString("description", skill.Description);
            json.WriteString("owner", skill.Owner);

            json.WriteStartArray("targets");
            foreach (var target in skill.Targets)
            {
                json.WriteStringValue(target.ToValue());
            }

            json.WriteEndArray();

            json.WriteStartObject("minCli");
            foreach (var (target, version) in skill.MinCli)
            {
                json.WriteString(target.ToValue(), version);
            }

            json.WriteEndObject();

            json.WriteStartArray("scripts");
            foreach (var script in skill.Scripts)
            {
                json.WriteStringValue(script);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }
        else
        {
            json.WriteNull("skill");
        }

        WriteIssues(json, "errors", result.Errors);
        WriteIssues(json, "warnings", result.Warnings);
        json.WriteEndObject();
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
