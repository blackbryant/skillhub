using System.ComponentModel;
using System.Diagnostics;
using SkillHub.Application.Installer.Ports;

namespace SkillHub.Cli.Adapters;

/// <summary>
/// research R6 步驟 1 的最後一個來源：<c>git credential fill</c>（<c>protocol=https</c>、<c>host=github.com</c>），讀出 <c>password</c>。
/// 這是 <c>skillhub</c> 唯一啟動外部程序的地方（QA F1）：固定執行 <c>git</c>、參數固定、不經過 shell、不跳出互動提示；
/// 失敗、逾時或 <c>git</c> 不存在時回傳 null（公開 Registry 照常可用）。Token 只留在記憶體。
/// </summary>
public sealed class GitCredentialSource : IGitHubTokenSource
{
    public const string Request = "protocol=https\nhost=github.com\n\n";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo
        {
            FileName = "git",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("credential");
        start.ArgumentList.Add("fill");
        // 不在終端機或視窗詢問帳號密碼；找不到憑證時 git 直接失敗
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";
        start.Environment["GIT_ASKPASS"] = "";
        start.Environment["SSH_ASKPASS"] = "";

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return null;
        }

        if (process is null)
        {
            return null;
        }

        using (process)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(Timeout);
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var error = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.StandardInput.WriteAsync(Request.AsMemory(), timeout.Token).ConfigureAwait(false);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                var text = await output.ConfigureAwait(false);
                await error.ConfigureAwait(false);
                return process.ExitCode == 0 ? ParsePassword(text) : null;
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException)
            {
                TryKill(process);
                cancellationToken.ThrowIfCancellationRequested();
                return null;
            }
        }
    }

    /// <summary>取出 <c>password=</c> 行的值；沒有或不能放進標頭時回傳 null。</summary>
    public static string? ParsePassword(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith("password=", StringComparison.Ordinal))
            {
                var value = trimmed["password=".Length..];
                return value.Length == 0 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) ? null : value;
            }
        }

        return null;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // 已結束
        }
    }
}
