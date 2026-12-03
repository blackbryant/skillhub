using System.Net;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T011：安全標頭、Host 過濾、錯誤格式（FR-008、FR-009、research R8、R9、R12）
public sealed class SecurityTests : IDisposable
{
    private readonly TempSkillsRoot _root = new();
    private readonly WebAppFactory _factory;

    public SecurityTests() => _factory = new WebAppFactory(_root.Path);

    public void Dispose()
    {
        _factory.Dispose();
        _root.Dispose();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/health")]
    [InlineData("/api/does-not-exist")]
    [InlineData("/skill?path=x")]
    public async Task Every_response_has_security_headers(string url)
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync(url);

        var csp = string.Join(";", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("evil.example:5199")]
    [InlineData("192.168.1.10")]
    public async Task Foreign_host_header_is_rejected(string host)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Host = host;

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost:5199")]
    [InlineData("127.0.0.1:5199")]
    [InlineData("[::1]:5199")]
    public async Task Local_host_headers_are_allowed(string host)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Host = host;

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Health_reports_status_and_version()
    {
        var json = await _factory.GetJsonAsync("/api/health");

        Assert.Equal("ok", json.GetProperty("status").GetString());
        Assert.Equal("0.2.0", json.GetProperty("version").GetString());
    }

    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/api/skills/extra/segments")]
    [InlineData("/api/file.json")]
    public async Task Unknown_api_path_is_404_sh_e204_json_not_index_html(string url)
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("error");
        Assert.Equal("SH-E204", body.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("message").GetString()));
        Assert.False(string.IsNullOrEmpty(body.GetProperty("suggestion").GetString()));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/validate")]
    [InlineData("/docs/skill-format")]
    [InlineData("/skill")]
    public async Task Page_routes_serve_the_spa_index(string url)
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("<div id=\"root\"></div>", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Json_responses_declare_utf8()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/health");

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
    }
}
