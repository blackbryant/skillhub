using System.Text;
using SkillHub.Application.Web;
using SkillHub.Domain;
using SkillHub.Infrastructure;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application;

// 006 T046：線上驗證（FR-005–FR-007、research R7）
public class ValidateContentUseCaseTests
{
    private static readonly ValidateContentUseCase UseCase = new(new FileSkillDocumentReader());

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static byte[] Padded(int totalBytes)
    {
        var head = Utf8(TestDocs.Md(TestDocs.ValidFrontmatter, ""));
        return [.. head, .. Enumerable.Repeat((byte)'a', totalBytes - head.Length)];
    }

    [Fact]
    public void Exactly_1_mib_is_accepted()
    {
        var outcome = UseCase.Execute(Padded(ValidateContentUseCase.MaxContentBytes), "SKILL.md");

        Assert.Null(outcome.Rejection);
        Assert.True(outcome.Validation!.Result.Passed);
    }

    [Fact]
    public void One_byte_more_is_rejected_with_e202()
    {
        var outcome = UseCase.Execute(Padded(ValidateContentUseCase.MaxContentBytes + 1), "SKILL.md");

        Assert.Equal(ErrorCodes.ContentTooLarge, outcome.Rejection);
        Assert.Null(outcome.Validation);
    }

    [Fact]
    public void Null_byte_without_bom_is_rejected_with_e203()
    {
        var outcome = UseCase.Execute([.. Utf8("---\nname: a"), 0x00, .. Utf8("\n---\n")], "SKILL.md");

        Assert.Equal(ErrorCodes.UnsupportedUpload, outcome.Rejection);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFE })]
    [InlineData(new byte[] { 0xFE, 0xFF })]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x00, 0x00 })]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF })]
    public void Utf16_and_utf32_bom_are_validated_as_e102(byte[] bom)
    {
        var outcome = UseCase.Execute([.. bom, .. Encoding.Unicode.GetBytes("---\nname: a\n---\n")], "SKILL.md");

        Assert.Null(outcome.Rejection);
        Assert.Equal(ErrorCodes.NotUtf8, Assert.Single(outcome.Validation!.Result.Errors).Code);
        Assert.Null(outcome.Validation.Content);
    }

    [Fact]
    public void Valid_content_uses_syntax_only_mode_and_returns_the_text()
    {
        var text = TestDocs.Md(TestDocs.ValidFrontmatter + "scripts: [scripts/run.ps1]\n");

        var validation = UseCase.Execute(Utf8(text), "SKILL.md").Validation!;

        Assert.True(validation.Result.Passed);
        Assert.Equal(ErrorCodes.ScriptUnverifiedOnline, Assert.Single(validation.Result.Warnings).Code);
        Assert.Equal(["scripts/run.ps1"], validation.Result.Skill!.Scripts);
        Assert.Equal(text, validation.Content);
        Assert.Equal("SKILL.md", validation.FileName);
        Assert.Equal("SKILL.md", validation.Result.Path);
    }

    [Fact]
    public void Empty_content_is_e101_with_empty_text()
    {
        var validation = UseCase.Execute([], "empty.md").Validation!;

        Assert.Equal(ErrorCodes.FileUnreadable, Assert.Single(validation.Result.Errors).Code);
        Assert.Equal("", validation.Content);
    }
}
