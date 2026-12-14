using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SkillHub.Application.Installer;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;

namespace SkillHub.Cli;

/// <summary>contracts/cli-installer.md §4 文字輸出。碼、檔案清單、版本與 JSON 一致；路徑一律相對 repo 根目錄、<c>/</c> 分隔。</summary>
public static class InstallerTextWriter
{
    private const string Indent = "      ";
    private const string SuggestionIndent = "           → ";
    private const string Green = "\u001b[32m";
    private const string Red = "\u001b[31m";
    private const string Yellow = "\u001b[33m";
    private const string Reset = "\u001b[0m";

    public static void Write(InstallerReport report, TextWriter output, bool color)
    {
        if (report.Registry is not null)
        {
            var cache = report.Registry.Source == "cache" ? $"；使用 {report.Registry.CachedAt} 的快取" : "";
            output.WriteLine($"Registry：{report.Registry.Name}（{report.Registry.IndexUrl}）{cache}");
            output.WriteLine();
        }

        foreach (var error in report.Errors)
        {
            WriteIssue(output, Paint("ERROR", Red, color), error, "");
        }

        foreach (var warning in report.Warnings)
        {
            WriteIssue(output, Paint("WARN", Yellow, color), warning, "");
        }

        if (report.Errors.Count + report.Warnings.Count > 0)
        {
            output.WriteLine();
        }

        foreach (var result in report.Results)
        {
            var target = result.Cli == CliTarget.Codex && result.Mode == InstallMode.AgentsMd ? "codex (agents-md)" : result.Cli.ToValue();
            if (result.Action == InstallAction.Failed)
            {
                output.WriteLine($"{Paint("FAIL", Red, color)}  {result.Skill} → {target}");
            }
            else
            {
                var version = result.FromVersion is not null && result.ToVersion is not null && result.FromVersion != result.ToVersion
                    ? $"{result.FromVersion} → {result.ToVersion}"
                    : result.ToVersion ?? result.FromVersion ?? "";
                output.WriteLine($"{Paint("OK  ", Green, color)}  {result.Skill} {version} → {target}  {result.Action.ToValue()}");
            }

            foreach (var file in result.Files)
            {
                output.WriteLine(file == ManagedScope.AgentsMdFile ? $"{Indent}AGENTS.md（{result.Skill} 區塊）" : $"{Indent}{file}");
            }

            foreach (var error in result.Errors)
            {
                WriteIssue(output, Paint("ERROR", Red, color), error, Indent);
            }

            foreach (var warning in result.Warnings)
            {
                WriteIssue(output, Paint("WARN", Yellow, color), warning, Indent);
            }
        }

        if (report.Results.Count > 0)
        {
            output.WriteLine();
        }

        if (report.Command != "install" && report.Results.Count == 0 && report.Errors.Count == 0)
        {
            output.WriteLine("沒有已安裝的 Skill");
            return;
        }

        var failed = report.Results.Count(r => r.Action == InstallAction.Failed);
        var verb = report.Command switch { "install" => "安裝", "update" => "更新", "uninstall" => "移除", _ => report.Command };
        output.WriteLine(report.Errors.Count > 0
            ? $"{verb}沒有執行：{string.Join("、", report.Errors.Select(e => e.Code))}"
            : $"{verb} {report.Results.Count} 個項目：{report.Results.Count - failed} 成功、{failed} 失敗；lock 檔 {ManagedScope.LockFileName}");
    }

    private static void WriteIssue(TextWriter output, string label, InstallerIssue issue, string indent)
    {
        output.WriteLine($"{indent}{label} {issue.Code} {issue.Message}");
        if (issue.Suggestion is not null)
        {
            output.WriteLine($"{SuggestionIndent}{issue.Suggestion}");
        }
    }

    private static string Paint(string text, string colorCode, bool color) => color ? colorCode + text + Reset : text;
}

/// <summary>
/// contracts/installer-result.schema.json。<c>--format json</c> 與 <c>--ci</c> 只差 <c>mode</c>；UTF-8 無 BOM、LF、結尾換行；
/// 不含絕對路徑、Token、含簽章的網址。
/// </summary>
public static class InstallerJsonWriter
{
    public const string SchemaVersion = "1.0";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(InstallerReport report, TextWriter output, string mode, int exitCode, string toolVersion)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, Options))
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", SchemaVersion);
            json.WriteStartObject("tool");
            json.WriteString("name", "skillhub");
            json.WriteString("version", toolVersion);
            json.WriteEndObject();
            json.WriteString("mode", mode);
            json.WriteString("command", report.Command);
            json.WriteNumber("exitCode", exitCode);
            if (report.Registry is not null)
            {
                json.WriteStartObject("registry");
                json.WriteString("name", report.Registry.Name);
                json.WriteString("indexUrl", report.Registry.IndexUrl);
                json.WriteString("source", report.Registry.Source);
                WriteNullable(json, "cachedAt", report.Registry.CachedAt);
                json.WriteEndObject();
            }

            WriteIssues(json, "errors", report.Errors);
            WriteIssues(json, "warnings", report.Warnings);
            json.WriteStartArray("results");
            foreach (var result in report.Results)
            {
                json.WriteStartObject();
                json.WriteString("skill", result.Skill);
                json.WriteString("cli", result.Cli.ToValue());
                WriteNullable(json, "mode", result.Mode?.ToValue());
                json.WriteString("action", result.Action.ToValue());
                WriteNullable(json, "fromVersion", result.FromVersion);
                WriteNullable(json, "toVersion", result.ToVersion);
                WriteNullable(json, "minCli", result.MinCli);
                json.WriteStartArray("files");
                foreach (var file in result.Files)
                {
                    json.WriteStringValue(file);
                }

                json.WriteEndArray();
                WriteIssues(json, "errors", result.Errors);
                WriteIssues(json, "warnings", result.Warnings);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        var text = Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal);
        output.Write(text);
        output.Write('\n');
    }

    private static void WriteIssues(Utf8JsonWriter json, string name, IReadOnlyList<InstallerIssue> issues)
    {
        json.WriteStartArray(name);
        foreach (var issue in issues)
        {
            json.WriteStartObject();
            json.WriteString("code", issue.Code);
            json.WriteString("message", issue.Message);
            WriteNullable(json, "suggestion", issue.Suggestion);
            json.WriteStartArray("files");
            foreach (var file in issue.Files)
            {
                json.WriteStringValue(file);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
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
