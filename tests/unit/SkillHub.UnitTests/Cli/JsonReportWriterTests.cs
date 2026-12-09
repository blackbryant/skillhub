using System.Text.Json;
using SkillHub.Application;
using SkillHub.Cli;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.Cli;

// T047：contracts/validation-result.schema.json（含 QA analyze F5）
public class JsonReportWriterTests
{
    private static string Render(ValidationReport report, string mode = "ci")
    {
        var writer = new StringWriter { NewLine = "\n" };
        JsonReportWriter.Write(report, writer, Path.GetTempPath(), mode);
        return writer.ToString();
    }

    private static ValidationReport SampleReport() => new([
        new SkillValidationResult(Path.Combine(Path.GetTempPath(), "skills", "bad", "SKILL.md"), null, [
            new ValidationIssue("SH-E110", "owner", 1, "缺少必填欄位「負責人」（owner）", "加上 owner: @<組織>/<團隊>"),
            new ValidationIssue("SH-E105", "（指令內容）", 8, "指令內容是空白", "寫指令"),
        ]),
        new SkillValidationResult(Path.Combine(Path.GetTempPath(), "skills", "good", "SKILL.md"),
            new SkillMetadata("good", "1.0.0", "說明", "@example-org/dev-team-a", [CliTarget.Claude, CliTarget.Antigravity], [], []),
            [new ValidationIssue("SH-W101", "tags", 7, "不在格式定義內的欄位「tags」", "確認拼字")]),
    ]);

    [Fact]
    public void Output_has_contract_top_level_shape()
    {
        using var json = JsonDocument.Parse(Render(SampleReport()));
        var root = json.RootElement;

        Assert.Equal(new[] { "schemaVersion", "tool", "mode", "passed", "summary", "results" }, root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("1.0", root.GetProperty("schemaVersion").GetString());
        Assert.Equal("skillhub", root.GetProperty("tool").GetProperty("name").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("tool").GetProperty("version").GetString()));
        Assert.Equal("ci", root.GetProperty("mode").GetString());
        Assert.False(root.GetProperty("passed").GetBoolean());

        var summary = root.GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("total").GetInt32());
        Assert.Equal(1, summary.GetProperty("passed").GetInt32());
        Assert.Equal(1, summary.GetProperty("failed").GetInt32());
        Assert.Equal(2, summary.GetProperty("errors").GetInt32());
        Assert.Equal(1, summary.GetProperty("warnings").GetInt32());
    }

    [Fact]
    public void Results_have_issue_fields_and_null_skill_on_failure()
    {
        using var json = JsonDocument.Parse(Render(SampleReport()));
        var failed = json.RootElement.GetProperty("results")[0];

        Assert.Equal(new[] { "path", "passed", "skill", "errors", "warnings" }, failed.EnumerateObject().Select(p => p.Name));
        Assert.EndsWith("skills/bad/SKILL.md", failed.GetProperty("path").GetString());
        Assert.DoesNotContain('\\', failed.GetProperty("path").GetString()!);
        Assert.Equal(JsonValueKind.Null, failed.GetProperty("skill").ValueKind);

        var issue = failed.GetProperty("errors")[0];
        Assert.Equal(new[] { "code", "severity", "field", "line", "message", "suggestion" }, issue.EnumerateObject().Select(p => p.Name));
        Assert.Equal("SH-E110", issue.GetProperty("code").GetString());
        Assert.Equal("error", issue.GetProperty("severity").GetString());
        Assert.Equal("（指令內容）", failed.GetProperty("errors")[1].GetProperty("field").GetString());
    }

    [Fact]
    public void Passing_skill_has_lowercase_targets_and_empty_optional_collections()
    {
        using var json = JsonDocument.Parse(Render(SampleReport()));
        var passed = json.RootElement.GetProperty("results")[1];
        var skill = passed.GetProperty("skill");

        Assert.Equal(new[] { "name", "version", "description", "owner", "targets", "minCli", "scripts" }, skill.EnumerateObject().Select(p => p.Name));
        Assert.Equal(new[] { "claude", "antigravity" }, skill.GetProperty("targets").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(JsonValueKind.Object, skill.GetProperty("minCli").ValueKind);
        Assert.Empty(skill.GetProperty("minCli").EnumerateObject());
        Assert.Equal(JsonValueKind.Array, skill.GetProperty("scripts").ValueKind);
        Assert.Equal(0, skill.GetProperty("scripts").GetArrayLength());
        Assert.Equal("warning", passed.GetProperty("warnings")[0].GetProperty("severity").GetString());
    }

    [Fact]
    public void Min_cli_and_scripts_are_serialized_in_order()
    {
        var meta = new SkillMetadata("a", "1.0.0", "d", "@o/t", [CliTarget.Claude, CliTarget.Codex],
            [new(CliTarget.Codex, "0.40"), new(CliTarget.Claude, "2.0")], ["scripts/a.ps1", "scripts/b.sh"]);
        var report = new ValidationReport([new SkillValidationResult(Path.Combine(Path.GetTempPath(), "a", "SKILL.md"), meta, [])]);

        using var json = JsonDocument.Parse(Render(report));
        var skill = json.RootElement.GetProperty("results")[0].GetProperty("skill");

        Assert.Equal(new[] { ("codex", "0.40"), ("claude", "2.0") }, skill.GetProperty("minCli").EnumerateObject().Select(p => (p.Name, p.Value.GetString()!)));
        Assert.Equal(new[] { "scripts/a.ps1", "scripts/b.sh" }, skill.GetProperty("scripts").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public void Output_keeps_chinese_and_ends_with_single_newline()
    {
        var text = Render(SampleReport());

        Assert.Contains("負責人", text);
        Assert.DoesNotContain("\\u", text);
        Assert.EndsWith("}\n", text);
        Assert.False(text.EndsWith("\n\n", StringComparison.Ordinal));
        Assert.NotEqual('﻿', text[0]);
    }

    [Fact]
    public void Mode_is_the_only_difference_between_modes()
    {
        var normal = Render(SampleReport(), "normal");
        var ci = Render(SampleReport(), "ci");

        Assert.Equal(ci, normal.Replace("\"mode\": \"normal\"", "\"mode\": \"ci\""));
    }
}
