using SkillHub.Domain;
using SkillHub.Domain.Rules;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// T031：腳本路徑語法、/ 與 \ 視為相同、重複警告（含 QA analyze F5）
public class ScriptPathRulesTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/abs.ps1")]
    [InlineData("C:\\x.ps1")]
    [InlineData("c:/x.ps1")]
    [InlineData("\\\\server\\share\\x.ps1")]
    [InlineData("../x.ps1")]
    [InlineData("a/../../x.ps1")]
    [InlineData("scripts\\..\\..\\x.ps1")]
    public void Invalid_syntax_is_rejected(string path)
    {
        Assert.False(ScriptPathRules.IsSyntaxValid(path, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("scripts/a.ps1")]
    [InlineData("scripts\\a.ps1")]
    [InlineData("a.ps1")]
    [InlineData("./scripts/a.ps1")]
    public void Relative_paths_are_accepted(string path)
    {
        Assert.True(ScriptPathRules.IsSyntaxValid(path, out _));
    }

    [Fact]
    public void Backslash_and_slash_normalize_to_same_path()
    {
        Assert.Equal("scripts/a.ps1", ScriptPathRules.Normalize("scripts\\a.ps1"));
        Assert.Equal("scripts/a.ps1", ScriptPathRules.Normalize("scripts/a.ps1"));
    }

    [Theory]
    [InlineData("scripts: ['/abs.ps1']")]
    [InlineData("scripts: [../x.ps1]")]
    [InlineData("scripts: ['']")]
    public void Rules_report_E118_for_invalid_script_paths(string line)
    {
        var issue = TestDocs.Single(TestDocs.Validate(TestDocs.ValidFrontmatter + line + "\n"), ErrorCodes.InvalidScriptPath);

        Assert.Equal("scripts[0]", issue.Field);
        Assert.Equal(7, issue.Line);
    }

    [Fact]
    public void Duplicate_scripts_warn_W103_and_are_deduplicated_keeping_first_order()
    {
        var fs = new FakeFileSystem().WithDirectory("/skills/demo/scripts").WithFile("/skills/demo/scripts/a.ps1").WithFile("/skills/demo/scripts/b.ps1");
        var yaml = TestDocs.ValidFrontmatter + "scripts: [scripts/b.ps1, 'scripts\\a.ps1', scripts/a.ps1]\n";

        var result = TestDocs.Validate(yaml, fs: fs);

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Equal("scripts[2]", TestDocs.Single(result, ErrorCodes.DuplicateScript).Field);
        Assert.Equal(new[] { "scripts/b.ps1", "scripts/a.ps1" }, result.Skill!.Scripts);
    }

    [Fact]
    public void Single_script_with_both_separators_deduplicates_to_one_entry()
    {
        var fs = new FakeFileSystem().WithDirectory("/skills/demo/scripts").WithFile("/skills/demo/scripts/a.ps1");
        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + "scripts: ['scripts\\a.ps1', scripts/a.ps1]\n", fs: fs);

        Assert.Equal(new[] { "scripts/a.ps1" }, result.Skill!.Scripts);
    }

    [Fact]
    public void Script_resolving_outside_skill_directory_reports_E118()
    {
        var fs = new FakeFileSystem()
            .WithDirectory("/skills/demo/scripts")
            .WithDirectory("/outside")
            .WithFile("/outside/evil.ps1")
            .WithLink("/skills/demo/scripts/link.ps1", "/outside/evil.ps1");

        var result = TestDocs.Validate(TestDocs.ValidFrontmatter + "scripts: [scripts/link.ps1]\n", fs: fs);

        var issue = TestDocs.Single(result, ErrorCodes.InvalidScriptPath);
        Assert.Equal("scripts[0]", issue.Field);
        Assert.Contains("scripts/link.ps1", issue.Message);
    }

    [Fact]
    public void Missing_script_reports_E119()
    {
        var issue = TestDocs.Single(TestDocs.Validate(TestDocs.ValidFrontmatter + "scripts: [scripts/none.ps1]\n"), ErrorCodes.ScriptNotFile);

        Assert.Equal("scripts[0]", issue.Field);
        Assert.Contains("scripts/none.ps1", issue.Message);
    }

    [Fact]
    public void Script_pointing_to_directory_reports_E119()
    {
        var fs = new FakeFileSystem().WithDirectory("/skills/demo/scripts");

        TestDocs.Single(TestDocs.Validate(TestDocs.ValidFrontmatter + "scripts: [scripts]\n", fs: fs), ErrorCodes.ScriptNotFile);
    }
}
