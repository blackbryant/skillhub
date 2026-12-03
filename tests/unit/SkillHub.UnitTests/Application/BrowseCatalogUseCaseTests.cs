using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Application.Web;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application;

// 006 T025：目錄＝F01 掃描＋F01 驗證＋顯示欄位＋SH-W105（data-model BrowseCatalogUseCase）
public class BrowseCatalogUseCaseTests
{
    private const string Root = "/skills";

    private sealed class FakeLocator(LocateResult result) : ISkillLocator
    {
        public string? RequestedPath { get; private set; }

        public Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken)
        {
            RequestedPath = path;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeReader(Dictionary<string, string> files) : ISkillDocumentReader
    {
        public Task<DocumentReadResult> ReadAsync(SkillSource source, CancellationToken cancellationToken) =>
            Task.FromResult(Read(System.Text.Encoding.UTF8.GetBytes(files[source.Path])));

        public DocumentReadResult Read(byte[] content) => new SkillHub.Infrastructure.FileSkillDocumentReader().Read(content);
    }

    private static SkillSource Source(string relativeDir) => new($"{Root}/{relativeDir}/SKILL.md", $"{Root}/{relativeDir}");

    private static (BrowseCatalogUseCase UseCase, FakeFileSystem Fs) Build(Dictionary<string, string> files, FakeFileSystem? fs = null, LocateResult? located = null)
    {
        fs ??= new FakeFileSystem();
        fs.WithDirectory(Root);
        foreach (var path in files.Keys)
        {
            fs.WithFile(path);
        }

        located ??= new LocateResult(files.Keys.Select(p => new SkillSource(p, p[..p.LastIndexOf('/')])).ToList());
        var reader = new FakeReader(files);
        return (new BrowseCatalogUseCase(new FakeLocator(located), new SkillValidator(reader, fs), fs), fs);
    }

    private static string Valid(string name) => TestDocs.Md(TestDocs.ValidFrontmatter.Replace("name: pr-check", $"name: {name}"));

    [Fact]
    public async Task Missing_root_gives_root_missing_and_empty_list()
    {
        var useCase = new BrowseCatalogUseCase(new FakeLocator(new LocateResult([])), new SkillValidator(new FakeReader([]), new FakeFileSystem()), new FakeFileSystem());

        var catalog = await useCase.ExecuteAsync("/nope", CancellationToken.None);

        Assert.False(catalog.SkillsRootExists);
        Assert.Empty(catalog.Entries);
        Assert.Equal("/nope", catalog.SkillsRoot);
    }

    [Fact]
    public async Task No_skill_found_is_an_empty_catalog()
    {
        var issue = new ValidationIssue(ErrorCodes.NoSkillFound, ErrorCodes.FileField, 0, "資料夾內找不到 SKILL.md", "確認");
        var (useCase, _) = Build([], located: new LocateResult([], Root, issue));

        var catalog = await useCase.ExecuteAsync(Root, CancellationToken.None);

        Assert.True(catalog.SkillsRootExists);
        Assert.Empty(catalog.Entries);
    }

    [Fact]
    public async Task Entries_are_sorted_by_relative_path_with_forward_slashes()
    {
        var (useCase, _) = Build(new()
        {
            [$"{Root}/b/SKILL.md"] = Valid("b"),
            [$"{Root}/A/x/SKILL.md"] = Valid("ax"),
            [$"{Root}/a/SKILL.md"] = Valid("a"),
        });

        var catalog = await useCase.ExecuteAsync(Root, CancellationToken.None);

        Assert.Equal(["A/x/SKILL.md", "a/SKILL.md", "b/SKILL.md"], catalog.Entries.Select(e => e.RelativePath));
        Assert.All(catalog.Entries, e => Assert.True(e.Result.Passed));
        Assert.Equal("ax", catalog.Entries[0].Display.Name);
    }

    [Fact]
    public async Task Skill_md_resolving_outside_the_root_is_excluded()
    {
        var fs = new FakeFileSystem().WithFile("/elsewhere/SKILL.md").WithLink($"{Root}/escape/SKILL.md", "/elsewhere/SKILL.md");
        var (useCase, _) = Build(new()
        {
            [$"{Root}/ok/SKILL.md"] = Valid("ok"),
            [$"{Root}/escape/SKILL.md"] = Valid("escape"),
        }, fs);

        var catalog = await useCase.ExecuteAsync(Root, CancellationToken.None);

        Assert.Equal(["ok/SKILL.md"], catalog.Entries.Select(e => e.RelativePath));
    }

    [Fact]
    public async Task Duplicate_names_get_w105_without_failing()
    {
        var (useCase, _) = Build(new()
        {
            [$"{Root}/team-a/pr-check/SKILL.md"] = Valid("pr-check"),
            [$"{Root}/team-b/pr-check/SKILL.md"] = Valid("pr-check"),
            [$"{Root}/solo/SKILL.md"] = Valid("solo"),
        });

        var catalog = await useCase.ExecuteAsync(Root, CancellationToken.None);

        var dup = catalog.Entries.Where(e => e.HasDuplicateName).Select(e => e.RelativePath).ToList();
        Assert.Equal(["team-a/pr-check/SKILL.md", "team-b/pr-check/SKILL.md"], dup);
        Assert.All(catalog.Entries, e => Assert.True(e.Result.Passed));
        Assert.Contains(catalog.Entries[1].Result.Warnings, w => w.Code == ErrorCodes.DuplicateName);
        Assert.Equal($"{Root}/team-a/pr-check/SKILL.md", catalog.Entries[1].Result.Path);
        Assert.False(catalog.Entries[0].HasDuplicateName);
    }

    [Fact]
    public async Task Failed_skills_keep_their_errors_and_partial_display()
    {
        var (useCase, _) = Build(new()
        {
            [$"{Root}/no-owner/SKILL.md"] = TestDocs.Md("name: demo\nversion: 1.0.0\ndescription: 說明\ntargets: [claude]\n"),
            [$"{Root}/broken/SKILL.md"] = "---\nname: [oops\n---\n內容\n",
        });

        var catalog = await useCase.ExecuteAsync(Root, CancellationToken.None);

        var broken = catalog.Entries.Single(e => e.RelativePath == "broken/SKILL.md");
        Assert.False(broken.Result.Passed);
        Assert.Null(broken.Display.Name);
        var noOwner = catalog.Entries.Single(e => e.RelativePath == "no-owner/SKILL.md");
        Assert.Equal(ErrorCodes.RequiredMissing, Assert.Single(noOwner.Result.Errors).Code);
        Assert.Equal("demo", noOwner.Display.Name);
        Assert.Null(noOwner.Display.Owner);
    }
}
