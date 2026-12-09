using System.Net.Http.Json;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 US4 情境 4、FR-016：前端 3 個範本（src/SkillHub.Web.Client/src/validate/templates.json，唯一一份）
// 用 F01 引擎實測，結果須與 ui-spec.md 第 7 節的預期一致。
public sealed class TemplateValidationTests : IClassFixture<TemplateValidationTests.Server>
{
    public sealed class Server : IDisposable
    {
        internal WebAppFactory Factory { get; } = new(WebAppFactory.Fx("seed"));

        public void Dispose() => Factory.Dispose();
    }

    private sealed record Template(string Id, string Label, string Content);

    private readonly Server _server;

    public TemplateValidationTests(Server server) => _server = server;

    private static Template Load(string id)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ClientTemplates", "templates.json"));
        var all = JsonSerializer.Deserialize<Template[]>(json, WebAppFactory.Json)!;
        return all.Single(t => t.Id == id);
    }

    private async Task<JsonElement> ValidateOnline(Template template)
    {
        using var client = _server.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/validate", new { content = template.Content });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
    }

    private static string[] Issues(JsonElement result, string kind) =>
        [.. CliBaseline.Describe(result.GetProperty(kind)).Order(StringComparer.Ordinal)];

    [Fact]
    public void Has_exactly_the_three_templates_with_lf_line_endings()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ClientTemplates", "templates.json"));
        var all = JsonSerializer.Deserialize<Template[]>(json, WebAppFactory.Json)!;

        Assert.Equal(["minimal", "with-script", "broken"], all.Select(t => t.Id));
        Assert.Equal(["最小可用範本", "含腳本範本", "出錯練習題"], all.Select(t => t.Label));
        Assert.All(all, t => Assert.DoesNotContain("\r", t.Content));
        Assert.All(all, t => Assert.StartsWith("---\n", t.Content));
    }

    [Fact]
    public async Task Minimal_template_passes_without_issues()
    {
        var result = await ValidateOnline(Load("minimal"));

        Assert.True(result.GetProperty("passed").GetBoolean());
        Assert.Empty(Issues(result, "errors"));
        Assert.Empty(Issues(result, "warnings"));
    }

    [Fact]
    public async Task Script_template_passes_with_one_SH_W104_warning()
    {
        var result = await ValidateOnline(Load("with-script"));

        Assert.True(result.GetProperty("passed").GetBoolean());
        Assert.Empty(Issues(result, "errors"));
        Assert.Equal(["SH-W104|scripts[0]|8"], Issues(result, "warnings"));
        Assert.Contains("線上驗證無法確認腳本檔案", result.GetProperty("warnings")[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task Broken_template_fails_with_three_errors_and_one_warning()
    {
        var result = await ValidateOnline(Load("broken"));

        Assert.False(result.GetProperty("passed").GetBoolean());
        Assert.Equal(["SH-E112|version|3", "SH-E114|owner|5", "SH-E118|scripts[0]|7"], Issues(result, "errors"));
        Assert.Equal(["SH-W101|tags|8"], Issues(result, "warnings"));
    }

    [Theory]
    [InlineData("minimal")]
    [InlineData("broken")]
    public async Task Online_result_matches_the_cli(string id)
    {
        // 不含需要檔案系統的腳本檢查：線上與 skillhub validate --ci 的 (code, field, line) 完全相同（FR-006）
        var template = Load(id);
        using var root = new TempSkillsRoot().AddSkill(id, template.Content);
        var cli = CliBaseline.SingleResult(Path.Combine(root.Path, id));

        var web = await ValidateOnline(template);

        Assert.Equal(Issues(cli, "errors"), Issues(web, "errors"));
        Assert.Equal(Issues(cli, "warnings"), Issues(web, "warnings"));
    }
}
