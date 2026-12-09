using System.Text;
using SkillHub.Application.Registry;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Registry.Cli.Output;

/// <summary>
/// publish 的發佈紀錄（FR-021）：tag、commit、執行者、各套件 sha256、轉換警告、結果。
/// 文字與 JSON 寫 stdout，Markdown 附加到 <c>$GITHUB_STEP_SUMMARY</c>。不含 Token、不含 Skill 內容。
/// </summary>
public static class PublishWriter
{
    public const string SkippedMessage = "略過：不是 Skill tag";

    public static string Text(PublishResult result, string actor)
    {
        var text = new StringBuilder();
        if (result.Status == PublishStatus.Skipped)
        {
            text.Append(SkippedMessage).Append('：').Append(result.Tag).Append('\n');
            return text.ToString();
        }

        text.Append("發佈 ").Append(result.Tag).Append('：').Append(result.Status == PublishStatus.Published ? "成功" : "失敗").Append('\n');
        if (result.Commit is not null)
        {
            text.Append("commit  ").Append(result.Commit).Append('\n');
        }

        text.Append("執行者  ").Append(actor).Append('\n');
        if (result.Status == PublishStatus.Published && result.Record is { } record)
        {
            text.Append("套件\n");
            foreach (var package in record.Packages)
            {
                text.Append("  ").Append(package.Cli.ToValue().PadRight(12)).Append(package.File).Append("  sha256 ").Append(package.Sha256).Append('\n');
            }

            text.Append(result.Index == IndexUpdateStatus.Unchanged ? "index.json 沒有變更\n" : "index.json 已更新\n");
        }

        foreach (var error in result.Errors)
        {
            text.Append(error.Code).Append(' ').Append(error.Message).Append('\n');
            text.Append("  建議：").Append(error.Suggestion).Append('\n');
        }

        foreach (var issue in result.CheckIssues)
        {
            text.Append("  ").Append(issue.Code).Append(' ').Append(issue.File);
            if (issue.Line > 0)
            {
                text.Append(':').Append(issue.Line);
            }

            text.Append(' ').Append(issue.Message).Append('\n');
        }

        foreach (var warning in result.Warnings)
        {
            text.Append(warning.Code).Append(' ').Append(warning.Message).Append('\n');
        }

        return text.ToString();
    }

    public static string Json(PublishResult result, string actor) =>
        new UTF8Encoding(false).GetString(DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("tool", "skillhub-registry");
            json.WriteString("toolVersion", RegistryCliApp.ToolVersion);
            json.WriteString("tag", result.Tag);
            json.WriteString("result", result.Status switch
            {
                PublishStatus.Skipped => "skipped",
                PublishStatus.Published => "published",
                _ => "failed",
            });
            if (result.Commit is null)
            {
                json.WriteNull("commit");
            }
            else
            {
                json.WriteString("commit", result.Commit);
            }

            json.WriteString("actor", actor);
            json.WriteStartArray("packages");
            foreach (var package in result.Status == PublishStatus.Published && result.Record is { } record ? record.Packages : [])
            {
                json.WriteStartObject();
                json.WriteString("cli", package.Cli.ToValue());
                json.WriteString("file", package.File);
                json.WriteString("sha256", package.Sha256);
                json.WriteNumber("size", package.Size);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            WriteIssues(json, "errors", result.Errors.Select(e => (e.Code, "", 0, e.Message, e.Suggestion))
                .Concat(result.CheckIssues.Select(i => (i.Code, i.File, i.Line, i.Message, i.Suggestion))));
            WriteIssues(json, "warnings", result.Warnings.Select(w => (w.Code, "", 0, w.Message, w.Suggestion)));
            json.WriteEndObject();
        }));

    public static string Markdown(PublishResult result, string actor)
    {
        var md = new StringBuilder();
        var verdict = result.Status switch
        {
            PublishStatus.Skipped => "略過（不是 Skill tag）",
            PublishStatus.Published => "成功",
            _ => "失敗",
        };
        md.Append("## SkillHub 發佈 `").Append(result.Tag).Append("`：").Append(verdict).Append("\n\n");
        md.Append("| 項目 | 值 |\n| --- | --- |\n");
        md.Append("| commit | `").Append(result.Commit ?? "—").Append("` |\n");
        md.Append("| 執行者 | ").Append(Escape(actor)).Append(" |\n\n");
        if (result.Status == PublishStatus.Published && result.Record is { } record)
        {
            md.Append("| CLI | 檔案 | sha256 |\n| --- | --- | --- |\n");
            foreach (var package in record.Packages)
            {
                md.Append("| ").Append(package.Cli.ToValue()).Append(" | ").Append(package.File).Append(" | `").Append(package.Sha256).Append("` |\n");
            }

            md.Append('\n');
        }

        foreach (var error in result.Errors)
        {
            md.Append("- ❌ **").Append(error.Code).Append("** ").Append(Escape(error.Message)).Append("（").Append(Escape(error.Suggestion)).Append("）\n");
        }

        foreach (var issue in result.CheckIssues)
        {
            md.Append("  - ").Append(issue.Code).Append(" `").Append(issue.File).Append(issue.Line > 0 ? $":{issue.Line}" : "").Append("` ").Append(Escape(issue.Message)).Append('\n');
        }

        foreach (var warning in result.Warnings)
        {
            md.Append("- ⚠️ **").Append(warning.Code).Append("** ").Append(Escape(warning.Message)).Append('\n');
        }

        return md.Append('\n').ToString();
    }

    private static void WriteIssues(System.Text.Json.Utf8JsonWriter json, string name, IEnumerable<(string Code, string File, int Line, string Message, string Suggestion)> issues)
    {
        json.WriteStartArray(name);
        foreach (var (code, file, line, message, suggestion) in issues)
        {
            json.WriteStartObject();
            json.WriteString("code", code);
            json.WriteString("file", file);
            json.WriteNumber("line", line);
            json.WriteString("message", message);
            json.WriteString("suggestion", suggestion);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    private static string Escape(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
