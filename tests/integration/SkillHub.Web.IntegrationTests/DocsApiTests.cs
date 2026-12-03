using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T027：格式說明只有一個來源，就是 F01 的 contracts/skill-format.md（FR-013、research R18）
public sealed class DocsApiTests : IDisposable
{
    private readonly TempSkillsRoot _root = new();

    public void Dispose() => _root.Dispose();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SkillHub.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("找不到 SkillHub.sln");
    }

    [Fact]
    public async Task Serves_the_f01_skill_format_document()
    {
        using var factory = new WebAppFactory(_root.Path);

        var json = await factory.GetJsonAsync("/api/docs/skill-format");

        var expected = await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "specs", "001-skill-format", "contracts", "skill-format.md"));
        Assert.Equal(expected, json.GetProperty("markdown").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("title").GetString()));
    }
}
