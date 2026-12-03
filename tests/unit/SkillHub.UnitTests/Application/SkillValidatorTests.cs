using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application;

// 006 T009：讀檔 → 規則的共用流程（research R3）
public class SkillValidatorTests
{
    private sealed class StubReader(DocumentReadResult result) : ISkillDocumentReader
    {
        public int Calls { get; private set; }

        public Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(result);
        }

        public DocumentReadResult Read(byte[] content) => result;
    }

    private static readonly SkillSource Source = new(TestDocs.SkillPath, TestDocs.SkillDir);

    [Fact]
    public async Task Read_failure_is_returned_without_running_field_rules()
    {
        var issue = new ValidationIssue(ErrorCodes.FrontmatterMissing, ErrorCodes.FileField, 1, "缺少描述資訊", "加上 ---");
        var reader = new StubReader(DocumentReadResult.Failed([issue]));

        var (result, read) = await new SkillValidator(reader, new FakeFileSystem()).ValidateAsync(Source, CancellationToken.None);

        Assert.Equal(1, reader.Calls);
        Assert.Same(issue, Assert.Single(result.Errors));
        Assert.Null(result.Skill);
        Assert.Equal(TestDocs.SkillPath, result.Path);
        Assert.Null(read.Document);
    }

    [Fact]
    public async Task Parsed_document_goes_through_the_single_rule_set()
    {
        var doc = TestDocs.Parse(TestDocs.Md("name: demo\nversion: 1.0.0\ndescription: 示範\ntargets: [claude]\n"));
        var reader = new StubReader(DocumentReadResult.Ok(doc));

        var (result, read) = await new SkillValidator(reader, new FakeFileSystem()).ValidateAsync(Source, CancellationToken.None);

        var expected = SkillFormatRules.Validate(TestDocs.SkillPath, TestDocs.SkillDir, doc, new FakeFileSystem());
        Assert.Equal(TestDocs.Describe(expected), TestDocs.Describe(result));
        Assert.Contains(result.Errors, e => e.Code == ErrorCodes.RequiredMissing && e.Field == "owner");
        Assert.Same(doc, read.Document);
    }

    [Fact]
    public void Evaluate_in_online_mode_uses_syntax_only_script_checks()
    {
        var doc = TestDocs.Parse(TestDocs.Md(TestDocs.ValidFrontmatter + "scripts: [scripts/run.ps1]\n"));

        var result = SkillValidator.Evaluate("SKILL.md", "", DocumentReadResult.Ok(doc), null, ScriptCheckMode.SyntaxOnly);

        Assert.True(result.Passed, TestDocs.Describe(result));
        Assert.Contains(result.Warnings, w => w.Code == ErrorCodes.ScriptUnverifiedOnline);
    }
}
