using SkillHub.Application.Installer.Ports;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// contracts/config-and-network.md §1 的三層設定檔位置：組織（<c>SKILLHUB_ORG_CONFIG</c>，否則 ProgramData／<c>/etc/skillhub</c>）、
/// 使用者（<c>$SKILLHUB_HOME/config.json</c>）、專案（<c>&lt;repo&gt;/.skillhub/config.json</c>）。
/// </summary>
/// <remarks>訊息中的位置用標籤（<c>~/.skillhub/config.json</c>、<c>$SKILLHUB_ORG_CONFIG</c>），不輸出含使用者名稱的完整路徑。</remarks>
public sealed class ConfigFileSource(string orgConfigPath, string userHome, string orgDisplay = "組織設定", string userDisplay = "~/.skillhub/config.json") : IConfigSource
{
    /// <summary>依環境變數建立（組織 <c>SKILLHUB_ORG_CONFIG</c>、使用者 <c>SKILLHUB_HOME</c>）。</summary>
    public static ConfigFileSource FromEnvironment(Func<string, string?> getEnvironmentVariable)
    {
        var orgConfigured = !string.IsNullOrEmpty(getEnvironmentVariable("SKILLHUB_ORG_CONFIG"));
        var homeConfigured = !string.IsNullOrEmpty(getEnvironmentVariable("SKILLHUB_HOME"));
        var orgPath = DefaultOrgConfigPath(getEnvironmentVariable);
        return new ConfigFileSource(
            orgPath,
            DefaultUserHome(getEnvironmentVariable),
            orgConfigured ? "組織設定 $SKILLHUB_ORG_CONFIG" : "組織設定 " + Display(orgPath),
            homeConfigured ? "使用者設定 $SKILLHUB_HOME/config.json" : "使用者設定 ~/.skillhub/config.json");
    }

    /// <summary>依環境變數決定組織設定檔位置。</summary>
    public static string DefaultOrgConfigPath(Func<string, string?> getEnvironmentVariable)
    {
        var configured = getEnvironmentVariable("SKILLHUB_ORG_CONFIG");
        if (!string.IsNullOrEmpty(configured))
        {
            return configured;
        }

        return OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SkillHub", "config.json")
            : "/etc/skillhub/config.json";
    }

    /// <summary><c>SKILLHUB_HOME</c>，預設 <c>~/.skillhub</c>。</summary>
    public static string DefaultUserHome(Func<string, string?> getEnvironmentVariable)
    {
        var configured = getEnvironmentVariable("SKILLHUB_HOME");
        return !string.IsNullOrEmpty(configured)
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".skillhub");
    }

    public async Task<ConfigFiles> ReadAsync(string? repoRoot, CancellationToken cancellationToken)
    {
        var org = new ConfigFile(orgDisplay, await ReadFileAsync(orgConfigPath, cancellationToken).ConfigureAwait(false));
        var userPath = Path.Combine(userHome, "config.json");
        var user = new ConfigFile(userDisplay, await ReadFileAsync(userPath, cancellationToken).ConfigureAwait(false));
        ConfigFile? project = null;
        if (repoRoot is not null)
        {
            var projectPath = Path.Combine(repoRoot, ".skillhub", "config.json");
            project = new ConfigFile("專案設定 .skillhub/config.json", await ReadFileAsync(projectPath, cancellationToken).ConfigureAwait(false));
        }

        return new ConfigFiles(org, user, project);
    }

    private static async Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 讀不到的設定檔視為無效（空內容 → JSON 錯誤），不退回預設值
            return [];
        }
    }

    private static string Display(string path) => path.Replace('\\', '/');
}
