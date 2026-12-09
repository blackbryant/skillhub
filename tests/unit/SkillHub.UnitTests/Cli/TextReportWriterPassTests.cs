using SkillHub.Application;
using SkillHub.Cli;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.Cli;

// T020：US1 — 通過時的文字輸出
public class TextReportWriterPassTests
{
    private static readonly string Cwd = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "skillhub-cwd"));

    internal static string Full(string relative) => Path.Combine(Cwd, relative.Replace('/', Path.DirectorySeparatorChar));

    private static SkillMetadata Meta(string name, IReadOnlyList<string>? scripts = null) => new(
        name, "1.2.0", "說明", "@example-org/dev-team-a",
        [CliTarget.Claude, CliTarget.Antigravity], [], scripts ?? []);

    internal static string Render(ValidationReport report)
    {
        var writer = new StringWriter { NewLine = "\n" };
        TextReportWriter.Write(report, writer, Cwd, color: false);
        return writer.ToString();
    }

    [Fact]
    public void Pass_output_lists_metadata_scripts_and_summary()
    {
        var report = new ValidationReport([
            new SkillValidationResult(Full("skills/pr-check/SKILL.md"), Meta("pr-check", ["scripts/check.ps1", "scripts/b.sh"]), []),
        ]);

        var text = Render(report);

        Assert.Equal(
            "PASS  skills/pr-check/SKILL.md\n" +
            "      name=pr-check  version=1.2.0  owner=@example-org/dev-team-a  targets=claude,antigravity\n" +
            "      scripts: scripts/check.ps1, scripts/b.sh\n" +
            "\n" +
            "驗證 1 份 Skill：1 通過、0 失敗；錯誤 0 筆、警告 0 筆\n",
            text);
    }

    [Fact]
    public void No_scripts_line_when_skill_has_no_scripts()
    {
        var report = new ValidationReport([new SkillValidationResult(Full("a/SKILL.md"), Meta("a"), [])]);

        Assert.DoesNotContain("scripts:", Render(report));
    }

    [Fact]
    public void Path_outside_working_directory_is_absolute_with_forward_slashes()
    {
        var outside = Path.GetFullPath(Path.Combine(Cwd, "..", "elsewhere", "SKILL.md"));
        var report = new ValidationReport([new SkillValidationResult(outside, Meta("a"), [])]);

        Assert.Contains("PASS  " + outside.Replace('\\', '/') + "\n", Render(report));
    }
}
