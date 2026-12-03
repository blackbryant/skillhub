using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SkillHub.Web.IntegrationTests.Support;

/// <summary>以指定的 Skill 資料夾啟動 Web（TestServer）；可替換服務。</summary>
internal sealed class WebAppFactory(string skillsRoot, Action<IServiceCollection>? configure = null) : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>F01 的樣本（唯讀），連結到輸出資料夾的 FX/。</summary>
    public static string Fx(params string[] parts) =>
        Path.Combine([AppContext.BaseDirectory, "FX", .. parts]);

    public static string OwnFixture(params string[] parts) =>
        Path.Combine([AppContext.BaseDirectory, "Fixtures", .. parts]);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("SkillHub:SkillsRoot", skillsRoot);
        if (configure is not null)
        {
            builder.ConfigureServices(configure);
        }
    }

    public async Task<JsonElement> GetJsonAsync(string url)
    {
        using var client = CreateClient();
        var response = await client.GetAsync(url);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Json);
    }
}
