namespace SkillHub.Web.IntegrationTests.Support;

/// <summary>目前環境不能建立符號連結（Windows 需開發人員模式或系統管理員）時，標示為略過並說明原因。</summary>
internal sealed class SymlinkFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> Supported = new(Probe);

    public SymlinkFactAttribute()
    {
        if (!Supported.Value)
        {
            Skip = "此環境無法建立符號連結（Windows 請開啟開發人員模式或以系統管理員執行），略過符號連結測試";
        }
    }

    private static bool Probe()
    {
        var dir = Directory.CreateTempSubdirectory("skillhub-symlink-probe-");
        try
        {
            var target = Path.Combine(dir.FullName, "target.txt");
            File.WriteAllText(target, "x");
            File.CreateSymbolicLink(Path.Combine(dir.FullName, "link.txt"), target);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return false;
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
