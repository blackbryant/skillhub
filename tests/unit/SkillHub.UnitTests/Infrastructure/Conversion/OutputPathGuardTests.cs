using SkillHub.Domain;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Conversion;

namespace SkillHub.UnitTests.Infrastructure.Conversion;

// 002 T038：research R9 輸出資料夾的安全檢查（SH-E214、Edge Cases）
public sealed class OutputPathGuardTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("skillhub-guard-");
    private readonly OutputPathGuard _guard = new(new PhysicalSkillFileSystem());

    public OutputPathGuardTests()
    {
        Directory.CreateDirectory(Path.Combine(_root.FullName, "skills", "pr-check"));
        System.IO.File.WriteAllText(Path.Combine(_root.FullName, "skills", "pr-check", "SKILL.md"), "x");
        Directory.CreateDirectory(Path.Combine(_root.FullName, "skills2"));
        System.IO.File.WriteAllText(Path.Combine(_root.FullName, "note.txt"), "x");
    }

    private string P(params string[] parts) => Path.Combine([_root.FullName, .. parts]);

    [Fact]
    public void Existing_file_is_rejected() => AssertRejected(_guard.Check(P("skills"), P("note.txt")));

    [Fact]
    public void Same_as_source_is_rejected() => AssertRejected(_guard.Check(P("skills"), P("skills")));

    [Fact]
    public void Inside_source_folder_is_rejected_even_if_missing() => AssertRejected(_guard.Check(P("skills"), P("skills", "out", "deeper")));

    [Fact]
    public void Inside_single_skill_folder_is_rejected() => AssertRejected(_guard.Check(P("skills", "pr-check", "SKILL.md"), P("skills", "pr-check", "out")));

    [Fact]
    public void Dot_dot_back_into_source_is_rejected() => AssertRejected(_guard.Check(P("skills"), P("skills2", "..", "skills", "out")));

    [Fact]
    public void Parent_of_source_is_allowed() => Assert.Null(_guard.Check(P("skills"), _root.FullName));

    [Fact]
    public void Similar_name_is_allowed() => Assert.Null(_guard.Check(P("skills"), P("skills2")));

    [Fact]
    public void Missing_output_outside_source_is_allowed_and_not_created()
    {
        Assert.Null(_guard.Check(P("skills"), P("out", "nested")));
        Assert.False(Directory.Exists(P("out")));
    }

    [Fact]
    public void Missing_source_is_left_to_the_locator() => Assert.Null(_guard.Check(P("nope"), P("nope", "out")));

    [Fact]
    public void Windows_compares_without_case()
    {
        var issue = _guard.Check(P("skills"), P("SKILLS", "out"));

        if (OperatingSystem.IsWindows())
        {
            AssertRejected(issue);
        }
        else
        {
            Assert.Null(issue);
        }
    }

    public void Dispose() => _root.Delete(recursive: true);

    private static void AssertRejected(SkillHub.Domain.Model.ValidationIssue? issue)
    {
        Assert.NotNull(issue);
        Assert.Equal(ErrorCodes.ConversionOutputPathRejected, issue.Code);
        Assert.Equal(ErrorCodes.FileField, issue.Field);
        Assert.Equal(0, issue.Line);
    }
}
