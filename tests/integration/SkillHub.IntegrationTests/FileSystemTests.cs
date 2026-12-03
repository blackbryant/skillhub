using System.Text;
using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// T036：檔案層級錯誤、編碼、符號連結、資料夾掃描，以及 Fixtures/invalid 每個範例
public class FileSystemTests
{
    private sealed record Issue(string Code, string Field, int Line);

    /// <summary>以文字模式執行，解析每一行 ERROR 的錯誤碼、欄位、行號。</summary>
    private static (int ExitCode, List<Issue> Errors, string Stdout) Validate(string workingDirectory, string path)
    {
        var run = CliRunner.RunIn(workingDirectory, "validate", path);
        var errors = new List<Issue>();
        foreach (var raw in run.Stdout.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (!line.StartsWith("ERROR ", StringComparison.Ordinal))
            {
                continue;
            }

            // ERROR <code> <field> (第 N 行): ... 或 ERROR <code> <field>: ...
            var rest = line["ERROR ".Length..];
            var code = rest[..rest.IndexOf(' ')];
            rest = rest[(code.Length + 1)..];
            var colon = rest.IndexOf(": ", StringComparison.Ordinal);
            var head = rest[..colon];
            var lineNo = 0;
            var paren = head.LastIndexOf(" (第 ", StringComparison.Ordinal);
            if (paren >= 0)
            {
                lineNo = int.Parse(head[(paren + 4)..head.IndexOf(" 行)", StringComparison.Ordinal)]);
                head = head[..paren];
            }

            errors.Add(new Issue(code, head, lineNo));
        }

        return (run.ExitCode, errors, run.Stdout);
    }

    public static TheoryData<string, string, string, int> InvalidFixtures => new()
    {
        { "missing-owner", "SH-E110", "owner", 1 },
        { "personal-owner", "SH-E114", "owner", 5 },
        { "bad-version", "SH-E112", "version", 3 },
        { "bad-name", "SH-E111", "name", 2 },
        { "unknown-target", "SH-E115", "targets[1]", 6 },
        { "no-frontmatter", "SH-E103", "（檔案）", 1 },
        { "unclosed-frontmatter", "SH-E103", "（檔案）", 1 },
        { "broken-yaml", "SH-E104", "（描述資訊）", 3 },
        { "empty-body", "SH-E105", "（指令內容）", 8 },
        { "empty-targets", "SH-E115", "targets", 6 },
        { "min-cli-undeclared", "SH-E116", "min_cli.codex", 7 },
        { "script-outside", "SH-E118", "scripts[0]", 7 },
        { "script-missing", "SH-E119", "scripts[0]", 7 },
        { "script-is-directory", "SH-E119", "scripts[0]", 7 },
        { "script-absolute", "SH-E118", "scripts[0]", 7 },
    };

    [Theory]
    [MemberData(nameof(InvalidFixtures))]
    public void Each_invalid_fixture_reports_expected_error(string fixture, string code, string field, int line)
    {
        var (exit, errors, stdout) = Validate(CliRunner.BaseDirectory, $"Fixtures/invalid/{fixture}");

        Assert.Equal(10, exit);
        Assert.True(errors.Count == 1, stdout);
        Assert.Equal(new Issue(code, field, line), errors[0]);
    }

    [Fact]
    public void Three_errors_fixture_lists_all_three()
    {
        var (exit, errors, _) = Validate(CliRunner.BaseDirectory, "Fixtures/invalid/three-errors");

        Assert.Equal(10, exit);
        Assert.Equal(
            new[] { new Issue("SH-E111", "name", 2), new Issue("SH-E112", "version", 3), new Issue("SH-E114", "owner", 5) },
            errors);
    }

    [Fact]
    public void Missing_path_reports_E101_with_line_zero()
    {
        using var temp = new TempSkill();

        var (exit, errors, _) = Validate(temp.Root, "does-not-exist");

        Assert.Equal(10, exit);
        Assert.Equal(new Issue("SH-E101", "（檔案）", 0), Assert.Single(errors));
    }

    [Fact]
    public void Zero_byte_file_reports_E101()
    {
        using var temp = new TempSkill();
        temp.WriteBytes("s/SKILL.md", []);

        var (_, errors, _) = Validate(temp.Root, "s");

        Assert.Equal(new Issue("SH-E101", "（檔案）", 0), Assert.Single(errors));
    }

    [Fact]
    public void Utf16_file_reports_E102()
    {
        using var temp = new TempSkill();
        temp.WriteBytes("s/SKILL.md", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(TempSkill.ValidSkill)).ToArray());

        var (_, errors, stdout) = Validate(temp.Root, "s");

        Assert.Equal(new Issue("SH-E102", "（檔案）", 1), Assert.Single(errors));
        Assert.Contains("UTF-8", stdout);
    }

    [Fact]
    public void Big5_bytes_report_E102()
    {
        using var temp = new TempSkill();
        // 「中文」的 Big5 位元組：A4 A4 A4 E5（不是合法的 UTF-8）
        var bytes = Encoding.ASCII.GetBytes("---\nname: demo\n---\n").Concat(new byte[] { 0xA4, 0xA4, 0xA4, 0xE5 }).ToArray();
        temp.WriteBytes("s/SKILL.md", bytes);

        var (_, errors, _) = Validate(temp.Root, "s");

        Assert.Equal(new Issue("SH-E102", "（檔案）", 1), Assert.Single(errors));
    }

    [Fact]
    public void Utf8_with_bom_passes()
    {
        using var temp = new TempSkill();
        temp.WriteBytes("s/SKILL.md", Encoding.UTF8.GetPreamble().Concat(new UTF8Encoding(false).GetBytes(TempSkill.ValidSkill)).ToArray());

        var (exit, errors, _) = Validate(temp.Root, "s");

        Assert.Equal(0, exit);
        Assert.Empty(errors);
    }

    [Fact]
    public void Folder_without_skill_reports_E106()
    {
        using var temp = new TempSkill();
        temp.WriteText("docs/readme.md", "x");
        temp.WriteText("docs/skill.md", TempSkill.ValidSkill);

        var (exit, errors, _) = Validate(temp.Root, "docs");

        Assert.Equal(10, exit);
        Assert.Equal(new Issue("SH-E106", "（檔案）", 0), Assert.Single(errors));
    }

    [Fact]
    public void Folder_scan_skips_build_and_vcs_folders()
    {
        using var temp = new TempSkill();
        temp.WriteText("skills/a/SKILL.md", TempSkill.ValidSkill);
        temp.WriteText("skills/a/bin/SKILL.md", "broken");
        temp.WriteText("skills/.git/SKILL.md", "broken");
        temp.WriteText("skills/node_modules/x/SKILL.md", "broken");

        var run = CliRunner.RunIn(temp.Root, "validate", "skills");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("驗證 1 份 Skill", run.Stdout);
    }

    [SymlinkFact]
    public void Script_symlink_to_outside_file_reports_E118()
    {
        using var temp = new TempSkill();
        var outside = temp.WriteText("outside/evil.ps1", "Write-Output x");
        temp.WriteText("skill/SKILL.md", TempSkill.ValidSkill.Replace("targets: [claude]\n", "targets: [claude]\nscripts: [scripts/link.ps1]\n"));
        Directory.CreateDirectory(temp.PathOf("skill/scripts"));
        File.CreateSymbolicLink(temp.PathOf("skill/scripts/link.ps1"), outside);

        var (_, errors, _) = Validate(temp.Root, "skill");

        Assert.Equal(new Issue("SH-E118", "scripts[0]", 7), Assert.Single(errors));
    }

    [SymlinkFact]
    public void Script_through_directory_symlink_to_outside_reports_E118()
    {
        using var temp = new TempSkill();
        temp.WriteText("outside/tools/run.ps1", "Write-Output x");
        temp.WriteText("skill/SKILL.md", TempSkill.ValidSkill.Replace("targets: [claude]\n", "targets: [claude]\nscripts: [tools/run.ps1]\n"));
        Directory.CreateSymbolicLink(temp.PathOf("skill/tools"), temp.PathOf("outside/tools"));

        var (_, errors, _) = Validate(temp.Root, "skill");

        Assert.Equal(new Issue("SH-E118", "scripts[0]", 7), Assert.Single(errors));
    }

    [SymlinkFact]
    public void Script_symlink_inside_skill_passes()
    {
        using var temp = new TempSkill();
        var real = temp.WriteText("skill/scripts/real.ps1", "Write-Output x");
        temp.WriteText("skill/SKILL.md", TempSkill.ValidSkill.Replace("targets: [claude]\n", "targets: [claude]\nscripts: [scripts/link.ps1]\n"));
        File.CreateSymbolicLink(temp.PathOf("skill/scripts/link.ps1"), real);

        var (exit, errors, _) = Validate(temp.Root, "skill");

        Assert.Equal(0, exit);
        Assert.Empty(errors);
    }
}
