using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T047：POST /api/validate（US3、FR-005–FR-007、contracts/web-api.md）
public sealed class ValidateApiTests : IDisposable
{
    private const string Valid = "---\nname: pr-check\nversion: 1.0.0\ndescription: 提交 PR 前執行檢查\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n";
    private readonly WebAppFactory _factory = new(WebAppFactory.Fx("seed"));

    public void Dispose() => _factory.Dispose();

    private static StringContent Json(object body) => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(HttpContent content)
    {
        using var client = _factory.CreateClient();
        var response = await client.PostAsync("/api/validate", content);
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    private static string Codes(JsonElement issues) => string.Join(",", issues.EnumerateArray().Select(i => i.GetProperty("code").GetString()));

    [Fact]
    public async Task Valid_content_passes()
    {
        var text = Valid + "---\n# 指令\n";
        var (status, body) = await PostAsync(Json(new { content = text }));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("SKILL.md", body.GetProperty("fileName").GetString());
        Assert.Equal(text, body.GetProperty("content").GetString());
        Assert.True(body.GetProperty("result").GetProperty("passed").GetBoolean());
        Assert.Equal("pr-check", body.GetProperty("result").GetProperty("skill").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Missing_owner_and_bad_version_give_two_errors()
    {
        var text = "---\nname: pr-check\nversion: 1.0\ndescription: x\ntargets: [claude]\n---\n# 指令\n";
        var (status, body) = await PostAsync(Json(new { content = text }));

        Assert.Equal(HttpStatusCode.OK, status);
        var result = body.GetProperty("result");
        Assert.False(result.GetProperty("passed").GetBoolean());
        Assert.Equal(2, result.GetProperty("errors").GetArrayLength());
        Assert.Contains("SH-E110", Codes(result.GetProperty("errors")));
    }

    [Theory]
    [InlineData("{not json", "application/json")]
    [InlineData("{}", "application/json")]
    [InlineData("{\"content\": 42}", "application/json")]
    [InlineData("{\"content\": null}", "application/json")]
    [InlineData("[\"content\"]", "application/json")]
    [InlineData("{\"content\": \"x\"}", "text/plain")]
    public async Task Malformed_requests_are_400_sh_e204(string raw, string mediaType)
    {
        var (status, body) = await PostAsync(new StringContent(raw, Encoding.UTF8, mediaType));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E204", body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Content_over_1_mib_is_413_sh_e202()
    {
        var text = Valid + "---\n" + new string('a', 1_048_576);
        var (status, body) = await PostAsync(Json(new { content = text }));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, status);
        Assert.Equal("SH-E202", body.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("內容超過 1 MB（1,048,576 bytes）上限", body.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task Body_over_2_mib_is_413_sh_e202_in_test_server()
    {
        var (status, body) = await PostAsync(Json(new { content = new string('a', 3 * 1024 * 1024) }));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, status);
        Assert.Equal("SH-E202", body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Body_over_2_mib_is_413_sh_e202_in_real_kestrel()
    {
        var port = WebProcess.FreePort();
        using var web = WebProcess.Start("--skills", WebAppFactory.Fx("seed"), "--port", port.ToString());
        Assert.True(web.WaitForOutput("按 Ctrl+C 結束", TimeSpan.FromSeconds(60)), web.Stdout + web.Stderr);
        using var http = new HttpClient();

        var response = await http.PostAsync($"http://127.0.0.1:{port}/api/validate", Json(new { content = new string('a', 3 * 1024 * 1024) }));
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("SH-E202", body.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain("SH-E299", web.Stderr);
    }

    [Fact]
    public async Task Null_character_is_400_sh_e203()
    {
        var (status, body) = await PostAsync(Json(new { content = Valid + "---\na\u0000b\n" }));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E203", body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Scripts_are_only_warned_online()
    {
        var (_, body) = await PostAsync(Json(new { content = Valid + "scripts: [scripts/run.ps1]\n---\n# 指令\n" }));

        var result = body.GetProperty("result");
        Assert.True(result.GetProperty("passed").GetBoolean());
        var w104 = Assert.Single(result.GetProperty("warnings").EnumerateArray());
        Assert.Equal("SH-W104", w104.GetProperty("code").GetString());
        Assert.Contains("線上驗證無法確認腳本檔案", w104.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("../outside.ps1")]
    [InlineData("/etc/run.sh")]
    [InlineData("C:/tools/run.ps1")]
    public async Task Unsafe_script_paths_are_still_e118(string script)
    {
        var (_, body) = await PostAsync(Json(new { content = Valid + $"scripts: [\"{script}\"]\n---\n# 指令\n" }));

        var result = body.GetProperty("result");
        Assert.False(result.GetProperty("passed").GetBoolean());
        Assert.Equal("SH-E118", Codes(result.GetProperty("errors")));
    }

    [Fact]
    public async Task Json_content_type_with_charset_is_accepted()
    {
        var content = new StringContent(JsonSerializer.Serialize(new { content = Valid + "---\n# 指令\n" }));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json; charset=utf-8");

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(content)).Status);
    }
}
