using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T010：一個指令啟動、啟動錯誤、只聽 localhost（FR-009、FR-010、FR-012、contracts/error-codes.md）
public class StartupTests
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Prints_url_and_skills_folder_then_serves_health()
    {
        using var root = new TempSkillsRoot();
        var port = WebProcess.FreePort();
        using var web = WebProcess.Start("--skills", root.Path, "--port", port.ToString());

        Assert.True(web.WaitForOutput("按 Ctrl+C 結束", StartTimeout), web.Stdout + web.Stderr);
        Assert.Contains($"SkillHub 網頁介面：http://localhost:{port}/", web.Stdout);
        Assert.Contains($"Skill 資料夾：{Path.GetFullPath(root.Path)}", web.Stdout);

        using var http = new HttpClient();
        var response = await http.GetAsync($"http://localhost:{port}/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Missing_skills_folder_still_starts()
    {
        var port = WebProcess.FreePort();
        var missing = Path.Combine(Path.GetTempPath(), "sh006-missing-" + Guid.NewGuid().ToString("N")[..8]);
        using var web = WebProcess.Start("--skills", missing, "--port", port.ToString());

        Assert.True(web.WaitForOutput("按 Ctrl+C 結束", StartTimeout), web.Stdout + web.Stderr);
        using var http = new HttpClient();
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"http://127.0.0.1:{port}/api/health")).StatusCode);
    }

    [Theory]
    [InlineData("--port|abc")]
    [InlineData("--port|80")]
    [InlineData("--port|70000")]
    [InlineData("--port")]
    [InlineData("--skills")]
    [InlineData("--unknown")]
    [InlineData("--urls|http://0.0.0.0:5199")]
    public void Bad_arguments_exit_64_with_sh_e190(string joined)
    {
        using var web = WebProcess.Start(joined.Split('|'));

        Assert.Equal(64, web.WaitForExit(StartTimeout));
        Assert.Contains("SH-E190", web.Stderr);
        Assert.DoesNotContain("SkillHub 網頁介面", web.Stdout);
    }

    [Fact]
    public void Port_in_use_exits_69_with_sh_e206()
    {
        var blocker = new TcpListener(IPAddress.Loopback, 0);
        blocker.Start();
        try
        {
            var port = ((IPEndPoint)blocker.LocalEndpoint).Port;
            using var web = WebProcess.Start("--port", port.ToString());

            Assert.Equal(69, web.WaitForExit(StartTimeout));
            Assert.Contains("SH-E206", web.Stderr);
            Assert.Contains("--port", web.Stderr);
        }
        finally
        {
            blocker.Stop();
        }
    }

    [Fact]
    public async Task Listens_on_loopback_only()
    {
        var lan = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));

        var port = WebProcess.FreePort();
        using var web = WebProcess.Start("--port", port.ToString());
        Assert.True(web.WaitForOutput("按 Ctrl+C 結束", StartTimeout), web.Stdout + web.Stderr);

        using (var loopback = new TcpClient())
        {
            await loopback.ConnectAsync(IPAddress.Loopback, port);
            Assert.True(loopback.Connected);
        }

        if (lan is null)
        {
            return; // 這台機器沒有非 loopback 的 IPv4 位址，無法測外部連線；loopback 部分已驗證
        }

        using var external = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(() => external.ConnectAsync(lan, port));
    }
}
