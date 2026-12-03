using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Connections;
using SkillHub.Domain;
using SkillHub.Web;

// research R10：一個指令啟動；只聽 localhost（R9）；結束碼見 contracts/error-codes.md
const int ExitUsage = 64;
const int ExitPortInUse = 69;
const int ExitInternal = 70;

Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

var (options, error) = WebOptions.Parse(args, Directory.GetCurrentDirectory());
if (options is null)
{
    await Console.Error.WriteLineAsync($"{ErrorCodes.UsageError} {error}");
    return ExitUsage;
}

if (options.ShowHelp)
{
    await Console.Out.WriteAsync(WebOptions.Usage);
    return 0;
}

WebApplication app;
try
{
    app = WebApp.Build(options);
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    await Console.Error.WriteLineAsync($"{ErrorCodes.InternalError} 非預期的內部錯誤：{ex.GetType().Name}");
    return ExitInternal;
}

try
{
    await app.StartAsync();
}
catch (Exception ex) when (IsAddressInUse(ex))
{
    await Console.Error.WriteLineAsync(
        $"{ErrorCodes.PortInUse} 連接埠 {options.Port} 已被使用，請用 --port 指定其他連接埠，例如 --port {(options.Port == 65535 ? 5200 : options.Port + 1)}");
    return ExitPortInUse;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    await Console.Error.WriteLineAsync($"{ErrorCodes.InternalError} 非預期的內部錯誤：{ex.GetType().Name}");
    return ExitInternal;
}

var settings = app.Services.GetRequiredService<WebSettings>();
await Console.Out.WriteLineAsync($"SkillHub 網頁介面：http://localhost:{options.Port}/");
await Console.Out.WriteLineAsync($"Skill 資料夾：{settings.SkillsRoot}");
await Console.Out.WriteLineAsync("按 Ctrl+C 結束");
await Console.Out.FlushAsync();

await app.WaitForShutdownAsync();
return 0;

static bool IsAddressInUse(Exception? ex)
{
    for (; ex is not null; ex = ex.InnerException)
    {
        if (ex is AddressInUseException || ex is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse })
        {
            return true;
        }
    }

    return false;
}

public partial class Program;
