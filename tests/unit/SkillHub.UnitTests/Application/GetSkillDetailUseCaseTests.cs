using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Application.Web;
using SkillHub.Infrastructure;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application;

// 006 T035：詳細頁只接受目錄中完全相同的相對路徑（research R4、FR-008）
public class GetSkillDetailUseCaseTests
{
    private const string Root = "/skills";

    private sealed class Locator(IReadOnlyList<SkillSource> sources) : ISkillLocator
    {
        public Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken) => Task.FromResult(new LocateResult(sources));
    }

    private sealed class Reader(Dictionary<string, byte[]> files) : ISkillDocumentReader
    {
        public Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken) => Task.FromResult(Read(files[source.Path]));

        public DocumentReadResult Read(byte[] content) => new FileSkillDocumentReader().Read(content);
    }

    private static GetSkillDetailUseCase Build(Dictionary<string, byte[]> files)
    {
        var fs = new FakeFileSystem().WithDirectory(Root);
        foreach (var path in files.Keys)
        {
            fs.WithFile(path);
        }

        var sources = files.Keys.Select(p => new SkillSource(p, p[..p.LastIndexOf('/')])).ToList();
        var browse = new BrowseCatalogUseCase(new Locator(sources), new SkillValidator(new Reader(files), fs), fs);
        return new GetSkillDetailUseCase(browse);
    }

    private static byte[] Utf8(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    private static readonly Dictionary<string, byte[]> Files = new()
    {
        [$"{Root}/pr-check/SKILL.md"] = Utf8(TestDocs.Md(TestDocs.ValidFrontmatter, "# 指令\n內容\n")),
        [$"{Root}/broken/SKILL.md"] = Utf8("---\nname: [oops\n---\n內容\n"),
        [$"{Root}/empty/SKILL.md"] = [],
        [$"{Root}/big5/SKILL.md"] = [0x2D, 0x2D, 0x2D, 0x0A, 0xA4, 0xA4],
    };

    [Fact]
    public async Task Finds_exact_relative_path_with_body_and_source()
    {
        var detail = await Build(Files).ExecuteAsync(Root, "pr-check/SKILL.md", CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("pr-check/SKILL.md", detail.Entry.RelativePath);
        Assert.Equal("# 指令\n內容\n", detail.Body);
        Assert.Equal(SourceStatus.Ok, detail.SourceStatus);
        Assert.StartsWith("---\nname: pr-check", detail.SourceText);
    }

    [Theory]
    [InlineData("../pr-check/SKILL.md")]
    [InlineData("pr-check/../pr-check/SKILL.md")]
    [InlineData("/skills/pr-check/SKILL.md")]
    [InlineData("pr-check\\SKILL.md")]
    [InlineData("PR-CHECK/SKILL.md")]
    [InlineData("pr-check/SKILL.md ")]
    [InlineData("pr-check")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Anything_else_is_not_found(string? path) =>
        Assert.Null(await Build(Files).ExecuteAsync(Root, path, CancellationToken.None));

    [Fact]
    public async Task Broken_yaml_has_no_body_but_keeps_source()
    {
        var detail = await Build(Files).ExecuteAsync(Root, "broken/SKILL.md", CancellationToken.None);

        Assert.Null(detail!.Body);
        Assert.Equal(SourceStatus.Ok, detail.SourceStatus);
        Assert.False(detail.Entry.Result.Passed);
    }

    [Theory]
    [InlineData("empty/SKILL.md", SourceStatus.Empty)]
    [InlineData("big5/SKILL.md", SourceStatus.NotUtf8)]
    public async Task Source_status_is_passed_through(string path, SourceStatus status)
    {
        var detail = await Build(Files).ExecuteAsync(Root, path, CancellationToken.None);

        Assert.Equal(status, detail!.SourceStatus);
        Assert.Null(detail.Body);
    }
}
