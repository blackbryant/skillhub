namespace SkillHub.Web;

/// <summary>啟動參數（research R10）：--skills、--port、--verbose、--help。</summary>
internal sealed record WebOptions(string SkillsRoot, int Port, bool Verbose, bool ShowHelp, IReadOnlyList<string> HostArgs)
{
    public const int DefaultPort = 5199;

    // WebApplicationFactory 以 --key=value 傳入主機設定與 SkillHub:* 設定；只放行這些，--urls 等一律視為錯誤（research R9）
    private static readonly string[] HostArgKeys = ["environment", "contentRoot", "applicationName"];

    public const string Usage =
        "用法：dotnet run --project src/SkillHub.Web -- [--skills <資料夾>] [--port <連接埠>] [--verbose]\n" +
        "  --skills   Skill 資料夾，預設為目前目錄下的 skills/\n" +
        "  --port     連接埠，1024–65535，預設 5199\n" +
        "  --verbose  在 stderr 輸出請求日誌\n";

    public static (WebOptions? Options, string? Error) Parse(IReadOnlyList<string> args, string currentDirectory)
    {
        var skills = Path.Combine(currentDirectory, "skills");
        var port = DefaultPort;
        var verbose = false;
        var help = false;
        var hostArgs = new List<string>();

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--skills":
                    if (!TryValue(args, ref i, out var dir))
                    {
                        return (null, "--skills 需要指定資料夾，例如 --skills skills");
                    }

                    skills = Path.GetFullPath(dir, currentDirectory);
                    break;
                case "--port":
                    if (!TryValue(args, ref i, out var value))
                    {
                        return (null, "--port 需要指定連接埠，例如 --port 5200");
                    }

                    if (!int.TryParse(value, out port) || port is < 1024 or > 65535)
                    {
                        return (null, $"--port 的值「{value}」不正確，請輸入 1024–65535 的整數");
                    }

                    break;
                case "--verbose":
                    verbose = true;
                    break;
                case "--help" or "-h":
                    help = true;
                    break;
                default:
                    if (IsHostArg(arg))
                    {
                        hostArgs.Add(arg);
                        break;
                    }

                    return (null, $"不認識的參數「{arg}」。{Usage.Split('\n')[0]}");
            }
        }

        return (new WebOptions(skills, port, verbose, help, hostArgs), null);
    }

    private static bool TryValue(IReadOnlyList<string> args, ref int i, out string value)
    {
        if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
        {
            value = args[++i];
            return true;
        }

        value = "";
        return false;
    }

    private static bool IsHostArg(string arg)
    {
        if (!arg.StartsWith("--", StringComparison.Ordinal) || !arg.Contains('='))
        {
            return false;
        }

        var key = arg[2..arg.IndexOf('=')];
        return HostArgKeys.Contains(key, StringComparer.OrdinalIgnoreCase)
            || key.Equals("SkillHub", StringComparison.OrdinalIgnoreCase)
            || key.StartsWith("SkillHub:", StringComparison.OrdinalIgnoreCase);
    }
}
