using System.Net.Http.Json;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T049（SC-003）：線上驗證與 CLI 的錯誤一致；需要檔案系統的檢查（SH-E119）改為 SH-W104
public sealed class OnlineValidationParityTests : IClassFixture<OnlineValidationParityTests.Server>
{
    public sealed class Server : IDisposable
    {
        internal WebAppFactory Factory { get; } = new(WebAppFactory.Fx("seed"));

        public void Dispose() => Factory.Dispose();
    }

    private readonly Server _server;

    public OnlineValidationParityTests(Server server) => _server = server;

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var group in new[] { "invalid", "seed", "valid" })
        {
            foreach (var dir in Directory.GetDirectories(WebAppFactory.Fx(group)).Order(StringComparer.Ordinal))
            {
                if (File.Exists(Path.Combine(dir, "SKILL.md")))
                {
                    data.Add(group, Path.GetFileName(dir));
                }
            }
        }

        return data;
    }

    private static HashSet<string> Set(JsonElement result) =>
        [.. CliBaseline.Describe(result.GetProperty("errors")), .. CliBaseline.Describe(result.GetProperty("warnings"))];

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Online_matches_cli(string group, string name)
    {
        var dir = WebAppFactory.Fx(group, name);
        var cli = Set(CliBaseline.SingleResult(dir));
        using var client = _server.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/validate", new { content = await File.ReadAllTextAsync(Path.Combine(dir, "SKILL.md")) });
        var web = Set((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result"));

        static string Field(string entry) => entry.Split('|')[1];
        var cliFs = cli.Where(c => c.StartsWith("SH-E119|", StringComparison.Ordinal)).ToList();
        var webW104 = web.Where(w => w.StartsWith("SH-W104|", StringComparison.Ordinal)).ToList();

        // 不需要檔案系統的部分 100% 相同
        Assert.Equal(cli.Except(cliFs).Order(StringComparer.Ordinal), web.Except(webW104).Order(StringComparer.Ordinal));
        // 需要檔案系統的 SH-E119 在線上一律變成同一欄位的 SH-W104
        Assert.DoesNotContain(web, w => w.StartsWith("SH-E119|", StringComparison.Ordinal));
        Assert.All(cliFs, c => Assert.Contains(webW104, w => Field(w) == Field(c)));
    }

    [Fact]
    public void Covers_the_filesystem_cases()
    {
        var names = Cases().Select(c => (string)c[1]).ToList();
        Assert.Contains("script-missing", names);
        Assert.Contains("script-is-directory", names);
        Assert.Contains("with-scripts", names);
        Assert.Contains("pr-check", names);
    }
}
