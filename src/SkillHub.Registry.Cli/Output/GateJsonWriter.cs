using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SkillHub.Application.Registry;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Registry.Cli.Output;

/// <summary>
/// contracts/gate-report.schema.json。UTF-8 無 BOM、LF、2 格縮排、結尾一個換行；屬性順序固定。
/// 選填屬性（field、rule、package、related、skippedReason）沒有值時不輸出；base、name、package.license 為 null 時照常輸出 null。
/// </summary>
public static class GateJsonWriter
{
    public const string SchemaVersion = "1.0";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static byte[] Serialize(GateReport report)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, Options))
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", SchemaVersion);
            json.WriteStartObject("tool");
            json.WriteString("name", "skillhub-registry");
            json.WriteString("version", RegistryCliApp.ToolVersion);
            json.WriteEndObject();
            json.WriteString("mode", report.Mode == GateMode.Pr ? "pr" : "publish");
            json.WriteBoolean("passed", report.Passed);
            WriteNullable(json, "base", report.Base);
            json.WriteString("head", report.Head);

            var summary = report.Summary;
            json.WriteStartObject("summary");
            json.WriteNumber("skills", summary.Skills);
            json.WriteNumber("passedSkills", summary.PassedSkills);
            json.WriteNumber("failedSkills", summary.FailedSkills);
            json.WriteNumber("errors", summary.Errors);
            json.WriteNumber("warnings", summary.Warnings);
            json.WriteEndObject();

            json.WriteStartArray("skills");
            foreach (var skill in report.Skills)
            {
                json.WriteStartObject();
                json.WriteString("path", skill.Path);
                WriteNullable(json, "name", skill.Name);
                json.WriteString("change", skill.Change switch
                {
                    SkillChange.Added => "added",
                    SkillChange.Modified => "modified",
                    SkillChange.Deleted => "deleted",
                    _ => "full",
                });
                json.WriteBoolean("passed", skill.Passed);
                WriteChecks(json, skill.Checks);
                json.WriteStartArray("exceptionsUsed");
                foreach (var used in skill.ExceptionsUsed)
                {
                    json.WriteStartObject();
                    json.WriteString("file", used.File);
                    json.WriteString("line", used.Line);
                    json.WriteNumber("lineNumber", used.LineNumber);
                    json.WriteStartArray("rules");
                    foreach (var rule in used.Rules)
                    {
                        json.WriteStringValue(rule);
                    }

                    json.WriteEndArray();
                    json.WriteString("reason", used.Reason);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();

            json.WriteStartObject("repository");
            WriteChecks(json, report.Repository);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        // .NET 8 的 Utf8JsonWriter 以 Environment.NewLine 縮排；統一成 LF（字串內的換行已被跳脫成 \n）
        var text = Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n") + "\n";
        return new UTF8Encoding(false).GetBytes(text);
    }

    private static void WriteChecks(Utf8JsonWriter json, IReadOnlyList<CheckResult> checks)
    {
        json.WriteStartArray("checks");
        foreach (var check in checks)
        {
            json.WriteStartObject();
            json.WriteString("check", check.Check.ToSchemaName());
            json.WriteString("status", check.Status switch
            {
                CheckStatus.Pass => "pass",
                CheckStatus.Fail => "fail",
                _ => "skipped",
            });
            if (check.SkippedReason is not null)
            {
                json.WriteString("skippedReason", check.SkippedReason);
            }

            json.WriteStartArray("issues");
            foreach (var issue in check.Issues)
            {
                WriteIssue(json, issue);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    private static void WriteIssue(Utf8JsonWriter json, GateIssue issue)
    {
        json.WriteStartObject();
        json.WriteString("code", issue.Code);
        json.WriteString("severity", issue.Severity == Severity.Error ? "error" : "warning");
        json.WriteString("file", issue.File);
        json.WriteNumber("line", issue.Line);
        if (issue.Field is not null)
        {
            json.WriteString("field", issue.Field);
        }

        if (issue.Rule is not null)
        {
            json.WriteString("rule", issue.Rule);
        }

        if (issue.Package is { } package)
        {
            json.WriteStartObject("package");
            json.WriteString("ecosystem", package.Ecosystem == PackageEcosystem.Npm ? "npm" : "nuget");
            json.WriteString("name", package.Name);
            json.WriteString("version", package.Version);
            WriteNullable(json, "license", package.License);
            json.WriteEndObject();
        }

        if (issue.Related is { } related)
        {
            json.WriteStartArray("related");
            foreach (var path in related)
            {
                json.WriteStringValue(path);
            }

            json.WriteEndArray();
        }

        json.WriteString("message", issue.Message);
        json.WriteString("suggestion", issue.Suggestion);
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
}
