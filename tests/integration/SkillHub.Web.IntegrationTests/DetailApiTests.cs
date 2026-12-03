using System.Net;
using System.Text;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T037：GET /api/skill（US2、FR-004、FR-006、FR-008）
public sealed class DetailApiTests : IDisposable
{
    private const string Marker = "SCRIPT-CONTENT-MARKER-006";
    private readonly TempSkillsRoot _root = new();

    public void Dispose() => _root.Dispose();

    private static string Url(string path) => "/api/skill?path=" + Uri.EscapeDataString(path);

    private static async Task<JsonElement> Detail(string skillsRoot, string path)
    {
        using var factory = new WebAppFactory(skillsRoot);
        return await factory.GetJsonAsync(Url(path));
    }

    [Fact]
    public async Task Passing_skill_has_full_metadata_body_and_source()
    {
        var detail = await Detail(WebAppFactory.Fx("seed"), "pr-check/SKILL.md");

        Assert.Equal("pr-check/SKILL.md", detail.GetProperty("path").GetString());
        var skill = detail.GetProperty("result").GetProperty("skill");
        Assert.Equal("pr-check", skill.GetProperty("name").GetString());
        Assert.Equal("2.0", skill.GetProperty("minCli").GetProperty("claude").GetString());
        Assert.Equal(["scripts/check.ps1"], skill.GetProperty("scripts").EnumerateArray().Select(s => s.GetString()));
        Assert.StartsWith("# PR 自檢", detail.GetProperty("body").GetString());
        Assert.Equal("ok", detail.GetProperty("source").GetProperty("status").GetString());
        Assert.StartsWith("---", detail.GetProperty("source").GetProperty("text").GetString());
        Assert.Equal(
            ["body", "display", "path", "result", "source"],
            detail.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("missing-owner")]
    [InlineData("three-errors")]
    [InlineData("broken-yaml")]
    [InlineData("script-missing")]
    [InlineData("min-cli-undeclared")]
    public async Task Errors_match_the_cli_exactly(string fixture)
    {
        var dir = WebAppFactory.Fx("invalid", fixture);
        var cli = CliBaseline.SingleResult(dir);

        var result = (await Detail(WebAppFactory.Fx("invalid"), $"{fixture}/SKILL.md")).GetProperty("result");

        Assert.False(result.GetProperty("passed").GetBoolean());
        Assert.Equal(CliBaseline.Describe(cli.GetProperty("errors"), withText: true), CliBaseline.Describe(result.GetProperty("errors"), withText: true));
        // SH-W105 只存在於網頁目錄（同一資料夾裡的其他樣本可能同名），CLI 不產生，比對時排除（research R6）
        Assert.Equal(
            CliBaseline.Describe(cli.GetProperty("warnings"), withText: true),
            CliBaseline.Describe(result.GetProperty("warnings"), withText: true).Where(w => !w.StartsWith("SH-W105|", StringComparison.Ordinal)));
        Assert.Equal(JsonValueKind.Null, result.GetProperty("skill").ValueKind);
    }

    [Fact]
    public async Task Broken_yaml_has_null_body_but_shows_source()
    {
        var detail = await Detail(WebAppFactory.Fx("invalid"), "broken-yaml/SKILL.md");

        Assert.Equal(JsonValueKind.Null, detail.GetProperty("body").ValueKind);
        Assert.Equal("ok", detail.GetProperty("source").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("display").GetProperty("name").ValueKind);
    }

    [Fact]
    public async Task Empty_and_non_utf8_files_report_source_status()
    {
        _root.AddBytes("empty/SKILL.md", [])
            .AddBytes("big5/SKILL.md", [0x2D, 0x2D, 0x2D, 0x0A, 0xA4, 0xA4, 0x0A])
            .AddBytes("utf16/SKILL.md", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("---\nname: a\n---\n")]);
        using var factory = new WebAppFactory(_root.Path);

        var empty = await factory.GetJsonAsync(Url("empty/SKILL.md"));
        var big5 = await factory.GetJsonAsync(Url("big5/SKILL.md"));
        var utf16 = await factory.GetJsonAsync(Url("utf16/SKILL.md"));

        Assert.Equal("empty", empty.GetProperty("source").GetProperty("status").GetString());
        Assert.Equal("SH-E101", empty.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
        foreach (var notUtf8 in new[] { big5, utf16 })
        {
            Assert.Equal("notUtf8", notUtf8.GetProperty("source").GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, notUtf8.GetProperty("source").GetProperty("text").ValueKind);
            Assert.Equal("SH-E102", notUtf8.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Duplicate_name_warning_is_in_the_detail()
    {
        var warnings = (await Detail(WebAppFactory.OwnFixture("duplicate-names"), "team-a/pr-check/SKILL.md"))
            .GetProperty("result").GetProperty("warnings");

        var w105 = warnings.EnumerateArray().Single(w => w.GetProperty("code").GetString() == "SH-W105");
        Assert.Equal("name", w105.GetProperty("field").GetString());
        Assert.Equal("warning", w105.GetProperty("severity").GetString());
        Assert.Contains("team-b/pr-check/SKILL.md", w105.GetProperty("message").GetString());
    }

    [Fact]
    public async Task No_response_ever_contains_script_content()
    {
        var root = WebAppFactory.OwnFixture("with-script");
        Assert.Contains(Marker, await File.ReadAllTextAsync(Path.Combine(root, "with-script", "scripts", "run.ps1")));
        using var factory = new WebAppFactory(root);
        using var client = factory.CreateClient();

        var detail = await factory.GetJsonAsync(Url("with-script/SKILL.md"));
        Assert.Equal(["scripts/run.ps1"], detail.GetProperty("result").GetProperty("skill").GetProperty("scripts").EnumerateArray().Select(s => s.GetString()));

        foreach (var url in new[]
        {
            "/api/skills",
            Url("with-script/SKILL.md"),
            Url("with-script/scripts/run.ps1"),
            "/with-script/scripts/run.ps1",
            "/scripts/run.ps1",
            "/skill?path=with-script%2Fscripts%2Frun.ps1",
        })
        {
            var text = await (await client.GetAsync(url)).Content.ReadAsStringAsync();
            Assert.DoesNotContain(Marker, text);
        }
    }

    [Fact]
    public async Task Xss_text_is_returned_as_json_data_only()
    {
        using var factory = new WebAppFactory(WebAppFactory.OwnFixture("xss"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync(Url("xss-sample/SKILL.md"));
        var detail = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("<script>window.__xss=1</script>", detail.GetProperty("body").GetString());
        Assert.StartsWith("<script>", detail.GetProperty("display").GetProperty("description").GetString());
    }

    [Fact]
    public async Task Unknown_path_is_404_sh_e201()
    {
        using var factory = new WebAppFactory(WebAppFactory.Fx("seed"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync(Url("nope/SKILL.md"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("error");
        Assert.Equal("SH-E201", error.GetProperty("code").GetString());
        Assert.Equal("找不到這個 Skill", error.GetProperty("message").GetString());
    }
}
