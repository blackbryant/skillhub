using SkillHub.Domain;
using SkillHub.Domain.Rules;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// 006 T006：線上驗證（SyntaxOnly）只做腳本語法與重複檢查，其餘改成 SH-W104（FR-007、research R2）
public class ScriptCheckModeTests
{
    private const string Header = "name: demo\nversion: 1.0.0\ndescription: 示範\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n";

    private static SkillHub.Domain.Model.SkillValidationResult Online(string scripts) =>
        SkillFormatRules.Validate(TestDocs.SkillPath, TestDocs.SkillDir, TestDocs.Parse(TestDocs.Md(Header + scripts)), null, ScriptCheckMode.SyntaxOnly);

    [Fact]
    public void Each_syntactically_valid_script_gets_one_w104_and_the_skill_still_passes()
    {
        var result = Online("scripts:\n  - scripts/run.ps1\n  - tools/a.sh\n");

        Assert.True(result.Passed, TestDocs.Describe(result));
        var warnings = result.Warnings.Where(w => w.Code == ErrorCodes.ScriptUnverifiedOnline).ToList();
        Assert.Equal(2, warnings.Count);
        Assert.Equal("scripts[0]", warnings[0].Field);
        Assert.Equal(8, warnings[0].Line);
        Assert.Equal("scripts[1]", warnings[1].Field);
        Assert.Equal(9, warnings[1].Line);
        Assert.All(warnings, w => Assert.Contains("線上驗證無法確認腳本檔案", w.Message));
        Assert.Equal(["scripts/run.ps1", "tools/a.sh"], result.Skill!.Scripts);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("/abs.ps1")]
    [InlineData("C:\\\\x.ps1")]
    [InlineData("../outside.ps1")]
    [InlineData("a/../../x.ps1")]
    public void Syntax_errors_are_still_sh_e118(string path)
    {
        var result = Online($"scripts:\n  - {path}\n");

        Assert.False(result.Passed);
        Assert.Contains(result.Errors, e => e.Code == ErrorCodes.InvalidScriptPath && e.Field == "scripts[0]");
        Assert.DoesNotContain(result.Warnings, w => w.Code == ErrorCodes.ScriptUnverifiedOnline);
    }

    [Fact]
    public void Duplicate_script_is_w103_and_only_the_first_gets_w104()
    {
        var result = Online("scripts:\n  - scripts/a.ps1\n  - scripts\\a.ps1\n");

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Contains(result.Warnings, w => w.Code == ErrorCodes.DuplicateScript && w.Field == "scripts[1]");
        Assert.Single(result.Warnings, w => w.Code == ErrorCodes.ScriptUnverifiedOnline);
        Assert.Equal("scripts[0]", result.Warnings.Single(w => w.Code == ErrorCodes.ScriptUnverifiedOnline).Field);
    }

    [Fact]
    public void Online_mode_never_reports_sh_e119_and_does_not_need_a_file_system()
    {
        var result = Online("scripts: [scripts/missing.ps1]\n");

        Assert.DoesNotContain(result.Errors, e => e.Code == ErrorCodes.ScriptNotFile);
    }

    [Fact]
    public void File_system_mode_is_unchanged()
    {
        var fs = new FakeFileSystem();
        var doc = TestDocs.Parse(TestDocs.Md(Header + "scripts: [scripts/missing.ps1]\n"));

        var byDefault = SkillFormatRules.Validate(TestDocs.SkillPath, TestDocs.SkillDir, doc, fs);
        var explicitMode = SkillFormatRules.Validate(TestDocs.SkillPath, TestDocs.SkillDir, doc, fs, ScriptCheckMode.FileSystem);

        Assert.Contains(byDefault.Errors, e => e.Code == ErrorCodes.ScriptNotFile);
        Assert.Equal(TestDocs.Describe(byDefault), TestDocs.Describe(explicitMode));
        Assert.DoesNotContain(byDefault.Warnings, w => w.Code == ErrorCodes.ScriptUnverifiedOnline);
    }

    [Fact]
    public void File_system_mode_requires_a_file_system() =>
        Assert.Throws<ArgumentNullException>(() =>
            SkillFormatRules.Validate(TestDocs.SkillPath, TestDocs.SkillDir, TestDocs.Parse(TestDocs.Md(Header)), null, ScriptCheckMode.FileSystem));
}
