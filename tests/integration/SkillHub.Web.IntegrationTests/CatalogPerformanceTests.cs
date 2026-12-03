using System.Diagnostics;
using System.Net;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T055（SC-002 後端部分）：50 份 Skill 時 GET /api/skills < 1 秒
public sealed class CatalogPerformanceTests : IDisposable
{
    private readonly TempSkillsRoot _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Fifty_skills_list_within_one_second()
    {
        for (var i = 0; i < 50; i++)
        {
            _root.AddSkill($"team-{i % 5}/skill-{i:D2}", TempSkillsRoot.ValidSkill($"skill-{i:D2}", body: string.Concat(Enumerable.Repeat("# 步驟\n照步驟執行。\n", 50))));
        }

        using var factory = new WebAppFactory(_root.Path);
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/skills")).StatusCode); // 暖機

        var stopwatch = Stopwatch.StartNew();
        var response = await client.GetAsync("/api/skills");
        var json = await response.Content.ReadAsStringAsync();
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(50, System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("skills").GetArrayLength());
        Assert.True(stopwatch.ElapsedMilliseconds < 1000, $"GET /api/skills 花了 {stopwatch.ElapsedMilliseconds} ms");
    }
}
