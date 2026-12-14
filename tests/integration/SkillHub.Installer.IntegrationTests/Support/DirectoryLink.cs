using System.Diagnostics;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// 建立指向其他位置的資料夾連結：先試符號連結；Windows 沒有開發人員模式時改用 junction（不需要權限）。
/// 兩者都不行時 <see cref="DirectoryLinkFactAttribute"/> 把測試標示為略過。
/// </summary>
public static class DirectoryLink
{
    private static readonly Lazy<bool> Probe = new(() =>
    {
        var dir = TempGitRepo.NewTempDirectory("skillhub-link-probe-");
        try
        {
            var target = Path.Combine(dir, "target");
            Directory.CreateDirectory(target);
            return TryCreate(Path.Combine(dir, "link"), target);
        }
        finally
        {
            TempGitRepo.DeleteDirectory(dir);
        }
    });

    public static bool Supported => Probe.Value;

    public static void Create(string link, string target)
    {
        if (!TryCreate(link, target))
        {
            throw new InvalidOperationException("無法建立資料夾連結");
        }
    }

    private static bool TryCreate(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            if (!OperatingSystem.IsWindows())
            {
                return false;
            }
        }

        // 測試專用：以 mklink /J 建立 junction（參數固定，路徑來自暫存資料夾）
        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in new[] { "/c", "mklink", "/J", link, target })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(link);
    }
}

/// <summary>不能建立資料夾連結時略過並說明原因（T045）。</summary>
public sealed class DirectoryLinkFactAttribute : FactAttribute
{
    public DirectoryLinkFactAttribute()
    {
        if (!DirectoryLink.Supported)
        {
            Skip = "此環境無法建立符號連結或 junction（Windows 請開啟開發人員模式），略過寫入位置連結測試";
        }
    }
}
