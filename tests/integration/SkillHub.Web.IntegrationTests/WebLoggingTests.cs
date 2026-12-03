using System.Net.Http.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T057（research R19）：--verbose 的請求日誌只有方法、路徑、狀態與耗時，不含 SKILL.md、貼上內容或腳本內容
public sealed class WebLoggingTests : IDisposable
{
    private const string BodyMarker = "BODY-CONTENT-MARKER-006";
    private const string PasteMarker = "PASTE-CONTENT-MARKER-006";
    private const string ScriptMarker = "SCRIPT-CONTENT-MARKER-006";
    private readonly TempSkillsRoot _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Verbose_log_has_requests_but_no_content()
    {
        _root.AddSkill("logged", TempSkillsRoot.ValidSkill("logged", body: $"# 指令\n{BodyMarker}\n", extra: "scripts: [scripts/run.ps1]\n"))
            .AddFile("logged/scripts/run.ps1", $"Write-Output '{ScriptMarker}'\n");
        var port = WebProcess.FreePort();
        using var web = WebProcess.Start("--skills", _root.Path, "--port", port.ToString(), "--verbose");
        Assert.True(web.WaitForOutput("按 Ctrl+C 結束", TimeSpan.FromSeconds(60)), web.Stdout + web.Stderr);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        (await http.GetAsync("/api/skills")).EnsureSuccessStatusCode();
        (await http.GetAsync("/api/skill?path=logged%2FSKILL.md")).EnsureSuccessStatusCode();
        (await http.PostAsJsonAsync("/api/validate", new { content = $"---\nname: x\n---\n{PasteMarker}\n" })).EnsureSuccessStatusCode();
        var upload = new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"---\nname: y\n---\n{PasteMarker}\n")), "file", "SKILL.md" } };
        (await http.PostAsync("/api/validate/upload", upload)).EnsureSuccessStatusCode();
        await Task.Delay(300);

        var log = web.Stderr;
        Assert.Contains("GET /api/skills", log);
        Assert.Contains("GET /api/skill ", log);
        Assert.Contains("POST /api/validate ", log);
        Assert.Contains("POST /api/validate/upload", log);
        Assert.DoesNotContain(BodyMarker, log);
        Assert.DoesNotContain(PasteMarker, log);
        Assert.DoesNotContain(ScriptMarker, log);
        Assert.DoesNotContain("name: logged", log);
        Assert.DoesNotContain(BodyMarker, web.Stdout + log);
    }
}
