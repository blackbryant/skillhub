using SkillHub.Application;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.Cli;

// T037：失敗時的文字輸出
public class TextReportWriterFailTests
{
    [Fact]
    public void Fail_output_lists_errors_and_warnings_with_suggestions()
    {
        var report = new ValidationReport([
            new SkillValidationResult(TextReportWriterPassTests.Full("skills/log-redact/SKILL.md"), null, [
                new ValidationIssue("SH-E112", "version", 3, "版本錯誤", "例如 1.2.0"),
                new ValidationIssue("SH-E110", "owner", 1, "缺少必填欄位「負責人」（owner）", "加上 owner: @<組織>/<團隊>"),
                new ValidationIssue("SH-W101", "tags", 8, "不在格式定義內的欄位「tags」", "確認拼字"),
            ]),
        ]);

        var text = TextReportWriterPassTests.Render(report);

        Assert.Equal(
            "FAIL  skills/log-redact/SKILL.md\n" +
            "      ERROR SH-E110 owner (第 1 行): 缺少必填欄位「負責人」（owner）\n" +
            "           → 加上 owner: @<組織>/<團隊>\n" +
            "      ERROR SH-E112 version (第 3 行): 版本錯誤\n" +
            "           → 例如 1.2.0\n" +
            "      WARN SH-W101 tags (第 8 行): 不在格式定義內的欄位「tags」\n" +
            "           → 確認拼字\n" +
            "\n" +
            "驗證 1 份 Skill：0 通過、1 失敗；錯誤 2 筆、警告 1 筆\n",
            text);
    }

    [Fact]
    public void Line_zero_is_not_shown()
    {
        var report = new ValidationReport([
            new SkillValidationResult(TextReportWriterPassTests.Full("missing"), null, [
                new ValidationIssue("SH-E101", "（檔案）", 0, "找不到檔案", "確認路徑"),
            ]),
        ]);

        var text = TextReportWriterPassTests.Render(report);

        Assert.Contains("      ERROR SH-E101 （檔案）: 找不到檔案\n", text);
        Assert.DoesNotContain("第 0 行", text);
    }

    [Fact]
    public void Passing_skill_with_warning_shows_warn_lines()
    {
        var meta = new SkillMetadata("a", "1.0.0", "d", "@o/t", [CliTarget.Claude], [], []);
        var report = new ValidationReport([
            new SkillValidationResult(TextReportWriterPassTests.Full("a/SKILL.md"), meta, [new ValidationIssue("SH-W101", "tags", 7, "未知欄位", "確認拼字")]),
        ]);

        var text = TextReportWriterPassTests.Render(report);

        Assert.Contains("PASS  a/SKILL.md\n", text);
        Assert.Contains("      WARN SH-W101 tags (第 7 行): 未知欄位\n           → 確認拼字\n", text);
        Assert.Contains("錯誤 0 筆、警告 1 筆", text);
    }
}
