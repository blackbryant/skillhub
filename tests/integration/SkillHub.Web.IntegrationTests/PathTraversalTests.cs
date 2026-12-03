using System.Net;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T038：任何想讀 Skill 資料夾以外檔案的網址，一律是「找不到這個 Skill」（FR-008、Edge Cases）
public sealed class PathTraversalTests : IDisposable
{
    private readonly TempSkillsRoot _outer = new();
    private readonly string _skills;

    public PathTraversalTests()
    {
        _outer.AddFile("secret.md", "TOP-SECRET-OUTSIDE");
        _outer.AddSkill("skills/pr-check", TempSkillsRoot.ValidSkill("pr-check"));
        _skills = Path.Combine(_outer.Path, "skills");
    }

    public void Dispose() => _outer.Dispose();

    [Theory]
    [InlineData("/api/skill?path=..%2Fsecret.md")]
    [InlineData("/api/skill?path=../secret.md")]
    [InlineData("/api/skill?path=..%2F..%2FAGENTS.md")]
    [InlineData("/api/skill?path=%2e%2e/secret.md")]
    [InlineData("/api/skill?path=%252e%252e%252fsecret.md")]
    [InlineData("/api/skill?path=pr-check%2F..%2F..%2Fsecret.md")]
    [InlineData("/api/skill?path=C%3A%5CWindows%5Cwin.ini")]
    [InlineData("/api/skill?path=%2Fetc%2Fpasswd")]
    [InlineData("/api/skill?path=pr-check%5CSKILL.md")]
    [InlineData("/api/skill?path=PR-CHECK%2FSKILL.md")]
    [InlineData("/api/skill?path=pr-check")]
    [InlineData("/api/skill?path=")]
    [InlineData("/api/skill")]
    public async Task Is_404_sh_e201(string url)
    {
        using var factory = new WebAppFactory(_skills);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("SH-E201", JsonDocument.Parse(text).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain("TOP-SECRET-OUTSIDE", text);
    }

    [Theory]
    [InlineData("/../secret.md")]
    [InlineData("/..%2Fsecret.md")]
    [InlineData("/pr-check/SKILL.md")]
    [InlineData("/skills/pr-check/SKILL.md")]
    public async Task Skill_files_are_not_served_as_static_files(string url)
    {
        using var factory = new WebAppFactory(_skills);
        using var client = factory.CreateClient();

        var text = await (await client.GetAsync(url)).Content.ReadAsStringAsync();

        Assert.DoesNotContain("TOP-SECRET-OUTSIDE", text);
        Assert.DoesNotContain("name: pr-check", text);
    }

    [Fact]
    public async Task The_real_skill_is_found()
    {
        using var factory = new WebAppFactory(_skills);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/skill?path=pr-check%2FSKILL.md")).StatusCode);
    }

    [SymlinkFact]
    public async Task Skill_md_linked_outside_the_folder_is_hidden()
    {
        _outer.AddSkill("outside-skill", TempSkillsRoot.ValidSkill("outside"));
        Directory.CreateDirectory(Path.Combine(_skills, "linked"));
        File.CreateSymbolicLink(Path.Combine(_skills, "linked", "SKILL.md"), Path.Combine(_outer.Path, "outside-skill", "SKILL.md"));
        using var factory = new WebAppFactory(_skills);
        using var client = factory.CreateClient();

        var catalog = await factory.GetJsonAsync("/api/skills");
        var detail = await client.GetAsync("/api/skill?path=linked%2FSKILL.md");

        Assert.DoesNotContain(catalog.GetProperty("skills").EnumerateArray(), s => s.GetProperty("path").GetString() == "linked/SKILL.md");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
    }
}
