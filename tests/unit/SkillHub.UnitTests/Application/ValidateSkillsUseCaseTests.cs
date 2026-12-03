using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application;

// T019：US1 — 多份 Skill 各一筆結果、依路徑序數排序
public class ValidateSkillsUseCaseTests
{
    private sealed class FakeLocator(LocateResult result) : ISkillLocator
    {
        public Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class FakeReader(Dictionary<string, DocumentReadResult> documents) : ISkillDocumentReader
    {
        public Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken) =>
            Task.FromResult(documents[source.Path]);

        // 006：介面新增的記憶體內讀取；CLI 流程不使用
        public DocumentReadResult Read(byte[] content) => throw new NotSupportedException();
    }

    private static DocumentReadResult Doc(string frontmatter) => DocumentReadResult.Ok(TestDocs.Parse(TestDocs.Md(frontmatter)));

    [Fact]
    public async Task Each_skill_gets_one_result_sorted_by_path()
    {
        var sources = new[]
        {
            new SkillSource("/r/b/SKILL.md", "/r/b"),
            new SkillSource("/r/a/SKILL.md", "/r/a"),
            new SkillSource("/r/C/SKILL.md", "/r/C"),
        };
        var reader = new FakeReader(sources.ToDictionary(s => s.Path, _ => Doc(TestDocs.ValidFrontmatter)));
        var useCase = new ValidateSkillsUseCase(new FakeLocator(new LocateResult(sources)), reader, new FakeFileSystem());

        var report = await useCase.ExecuteAsync("/r", CancellationToken.None);

        Assert.True(report.Passed);
        Assert.Equal(new[] { "/r/C/SKILL.md", "/r/a/SKILL.md", "/r/b/SKILL.md" }, report.Results.Select(r => r.Path));
        Assert.All(report.Results, r => Assert.NotNull(r.Skill));
    }

    [Fact]
    public async Task Report_fails_when_any_skill_fails()
    {
        var sources = new[] { new SkillSource("/r/a/SKILL.md", "/r/a"), new SkillSource("/r/b/SKILL.md", "/r/b") };
        var reader = new FakeReader(new Dictionary<string, DocumentReadResult>
        {
            ["/r/a/SKILL.md"] = Doc(TestDocs.ValidFrontmatter),
            ["/r/b/SKILL.md"] = Doc(TestDocs.ValidFrontmatter.Replace("1.2.0", "1.2")),
        });
        var useCase = new ValidateSkillsUseCase(new FakeLocator(new LocateResult(sources)), reader, new FakeFileSystem());

        var report = await useCase.ExecuteAsync("/r", CancellationToken.None);

        Assert.False(report.Passed);
        Assert.True(report.Results[0].Passed);
        Assert.False(report.Results[1].Passed);
    }

    [Fact]
    public async Task Reader_failures_become_results_without_field_rules()
    {
        var sources = new[] { new SkillSource("/r/a/SKILL.md", "/r/a") };
        var issue = new ValidationIssue("SH-E103", "（檔案）", 1, "缺少描述資訊區塊", "第 1 行寫 ---");
        var reader = new FakeReader(new Dictionary<string, DocumentReadResult> { ["/r/a/SKILL.md"] = DocumentReadResult.Failed([issue]) });
        var useCase = new ValidateSkillsUseCase(new FakeLocator(new LocateResult(sources)), reader, new FakeFileSystem());

        var report = await useCase.ExecuteAsync("/r", CancellationToken.None);

        var result = Assert.Single(report.Results);
        Assert.Equal(issue, Assert.Single(result.Errors));
    }
}
