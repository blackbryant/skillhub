using System.Globalization;
using SkillHub.Domain;

namespace SkillHub.Registry.Cli;

public enum RegistryCommand { Gate, Publish, Index, Coverage, Help, Version }

public enum RegistryOutputFormat { Text, Json }

/// <summary>解析後的參數（contracts/registry-cli.md）。沒用到的欄位保持預設值。</summary>
public sealed record RegistryOptions
{
    public RegistryCommand Command { get; init; }

    public bool Verbose { get; init; }

    public RegistryOutputFormat Format { get; init; } = RegistryOutputFormat.Text;

    public string? Repo { get; init; }

    public string? Base { get; init; }

    public string? Head { get; init; }

    public IReadOnlyList<string> SecretsReports { get; init; } = [];

    public bool SkipSecrets { get; init; }

    public string? Index { get; init; }

    public string? Out { get; init; }

    public string? Summary { get; init; }

    public bool Annotations { get; init; }

    public string? Tag { get; init; }

    public string? GitHub { get; init; }

    public TimeSpan IndexLockTimeout { get; init; } = TimeSpan.FromMinutes(10);

    public bool DryRun { get; init; }

    public string? Store { get; init; }

    public DateOnly? AsOf { get; init; }

    public decimal Threshold { get; init; }

    public IReadOnlyList<string> Assemblies { get; init; } = [];

    public int MaxSkipped { get; init; }

    public IReadOnlyList<string> Inputs { get; init; } = [];
}

/// <summary>成功時有 <see cref="Options"/>；失敗時 <see cref="Error"/> 以 SH-E390 開頭。</summary>
public sealed record RegistryParseResult(RegistryOptions? Options, string? Error);

/// <summary>contracts/registry-cli.md 的手寫參數解析（沿用 001 research R7 的做法，不引入套件）。</summary>
public static class RegistryCommandLine
{
    public const string Usage =
        "用法：skillhub-registry gate     --repo <dir> --base <ref> --head <ref> (--secrets-report <file>… | --skip-secrets)\n" +
        "                                [--index <file|url>] [--out <file>] [--summary <file>] [--annotations | --format text|json]\n" +
        "      skillhub-registry publish  --repo <dir> --tag <tag> --github <owner/repo> (--secrets-report <file>… | --skip-secrets)\n" +
        "                                [--index-lock-timeout <分鐘>] [--dry-run --store <dir>] [--format text|json]\n" +
        "      skillhub-registry index    --repo <dir> (--github <owner/repo> | --store <dir>) [--as-of <yyyy-MM-dd>]\n" +
        "                                [--index-lock-timeout <分鐘>] [--format text|json]\n" +
        "      skillhub-registry coverage --threshold <百分比> --assemblies <名稱,名稱> --max-skipped <數量> [--format text|json] <檔案…>\n" +
        "      skillhub-registry --help | --version\n" +
        "共通選項：--verbose（stderr 日誌改為 Debug）";

    private static readonly Dictionary<RegistryCommand, HashSet<string>> ValueOptions = new()
    {
        [RegistryCommand.Gate] = ["--repo", "--base", "--head", "--secrets-report", "--index", "--out", "--summary", "--format"],
        [RegistryCommand.Publish] = ["--repo", "--tag", "--github", "--secrets-report", "--index-lock-timeout", "--store", "--format"],
        [RegistryCommand.Index] = ["--repo", "--github", "--store", "--as-of", "--index-lock-timeout", "--format"],
        [RegistryCommand.Coverage] = ["--threshold", "--assemblies", "--max-skipped", "--format"],
    };

    private static readonly Dictionary<RegistryCommand, HashSet<string>> FlagOptions = new()
    {
        [RegistryCommand.Gate] = ["--skip-secrets", "--annotations", "--verbose"],
        [RegistryCommand.Publish] = ["--skip-secrets", "--dry-run", "--verbose"],
        [RegistryCommand.Index] = ["--verbose"],
        [RegistryCommand.Coverage] = ["--verbose"],
    };

    private const string MultiValueOption = "--secrets-report";

    public static RegistryParseResult Parse(string[] args)
    {
        if (args.Contains("--help") || args.Contains("-h"))
        {
            return Ok(new RegistryOptions { Command = RegistryCommand.Help });
        }

        if (args.Contains("--version"))
        {
            return Ok(new RegistryOptions { Command = RegistryCommand.Version });
        }

        if (args.Length == 0)
        {
            return Fail("缺少指令（gate、publish、index、coverage）");
        }

        RegistryCommand command;
        switch (args[0])
        {
            case "gate": command = RegistryCommand.Gate; break;
            case "publish": command = RegistryCommand.Publish; break;
            case "index": command = RegistryCommand.Index; break;
            case "coverage": command = RegistryCommand.Coverage; break;
            default: return Fail($"不認識的指令「{args[0]}」");
        }

        var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var flags = new HashSet<string>(StringComparer.Ordinal);
        var positional = new List<string>();
        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (ValueOptions[command].Contains(arg))
            {
                if (i + 1 >= args.Length)
                {
                    return Fail($"{arg} 缺少值");
                }

                if (!values.TryGetValue(arg, out var list))
                {
                    values[arg] = list = [];
                }
                else if (arg != MultiValueOption)
                {
                    return Fail($"{arg} 只能指定一次");
                }

                list.Add(args[++i]);
            }
            else if (FlagOptions[command].Contains(arg))
            {
                flags.Add(arg);
            }
            else if (arg.StartsWith('-'))
            {
                return Fail($"不認識的選項「{arg}」（指令 {args[0]}）");
            }
            else if (command == RegistryCommand.Coverage)
            {
                positional.Add(arg);
            }
            else
            {
                return Fail($"多餘的參數「{arg}」");
            }
        }

        string? Single(string name) => values.TryGetValue(name, out var v) ? v[0] : null;

        var options = new RegistryOptions { Command = command, Verbose = flags.Contains("--verbose") };

        if (Single("--format") is { } format)
        {
            switch (format)
            {
                case "text": options = options with { Format = RegistryOutputFormat.Text }; break;
                case "json": options = options with { Format = RegistryOutputFormat.Json }; break;
                default: return Fail($"--format 的值「{format}」不正確，可用 text 或 json");
            }
        }

        if (Single("--index-lock-timeout") is { } timeout)
        {
            if (!int.TryParse(timeout, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) || minutes <= 0)
            {
                return Fail($"--index-lock-timeout 必須是正整數（分鐘），目前是「{timeout}」");
            }

            options = options with { IndexLockTimeout = TimeSpan.FromMinutes(minutes) };
        }

        return command switch
        {
            RegistryCommand.Gate => ParseGate(options, values, flags, Single),
            RegistryCommand.Publish => ParsePublish(options, values, flags, Single),
            RegistryCommand.Index => ParseIndex(options, Single),
            _ => ParseCoverage(options, positional, Single),
        };
    }

    private static RegistryParseResult ParseGate(RegistryOptions options, Dictionary<string, List<string>> values, HashSet<string> flags, Func<string, string?> single)
    {
        if (Required(single, "--repo", "--base", "--head") is { } missing)
        {
            return Fail($"缺少必要參數 {missing}");
        }

        if (SecretsError(values, flags) is { } secretsError)
        {
            return Fail(secretsError);
        }

        var annotations = flags.Contains("--annotations");
        if (annotations && single("--format") is not null)
        {
            return Fail("--annotations 與 --format 不能同時使用");
        }

        return Ok(options with
        {
            Repo = single("--repo"),
            Base = single("--base"),
            Head = single("--head"),
            SecretsReports = values.TryGetValue("--secrets-report", out var reports) ? reports : [],
            SkipSecrets = flags.Contains("--skip-secrets"),
            Index = single("--index"),
            Out = single("--out"),
            Summary = single("--summary"),
            Annotations = annotations,
        });
    }

    private static RegistryParseResult ParsePublish(RegistryOptions options, Dictionary<string, List<string>> values, HashSet<string> flags, Func<string, string?> single)
    {
        if (Required(single, "--repo", "--tag", "--github") is { } missing)
        {
            return Fail($"缺少必要參數 {missing}");
        }

        if (SecretsError(values, flags) is { } secretsError)
        {
            return Fail(secretsError);
        }

        var dryRun = flags.Contains("--dry-run");
        var store = single("--store");
        if (dryRun != (store is not null))
        {
            return Fail("--dry-run 與 --store 必須一起使用");
        }

        return Ok(options with
        {
            Repo = single("--repo"),
            Tag = single("--tag"),
            GitHub = single("--github"),
            SecretsReports = values.TryGetValue("--secrets-report", out var reports) ? reports : [],
            SkipSecrets = flags.Contains("--skip-secrets"),
            DryRun = dryRun,
            Store = store,
        });
    }

    private static RegistryParseResult ParseIndex(RegistryOptions options, Func<string, string?> single)
    {
        if (Required(single, "--repo") is { } missing)
        {
            return Fail($"缺少必要參數 {missing}");
        }

        var github = single("--github");
        var store = single("--store");
        if ((github is null) == (store is null))
        {
            return Fail("--github 與 --store 必須擇一指定");
        }

        DateOnly? asOf = null;
        if (single("--as-of") is { } asOfText)
        {
            if (!DateOnly.TryParseExact(asOfText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                return Fail($"--as-of 必須是 yyyy-MM-dd 日期，目前是「{asOfText}」");
            }

            asOf = date;
        }

        return Ok(options with { Repo = single("--repo"), GitHub = github, Store = store, AsOf = asOf });
    }

    private static RegistryParseResult ParseCoverage(RegistryOptions options, List<string> inputs, Func<string, string?> single)
    {
        if (Required(single, "--threshold", "--assemblies", "--max-skipped") is { } missing)
        {
            return Fail($"缺少必要參數 {missing}");
        }

        var thresholdText = single("--threshold")!;
        if (!decimal.TryParse(thresholdText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var threshold) || threshold > 100m)
        {
            return Fail($"--threshold 必須是 0–100 的數字，目前是「{thresholdText}」");
        }

        var assemblies = single("--assemblies")!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (assemblies.Length == 0)
        {
            return Fail("--assemblies 至少要有一個組件名稱");
        }

        var maxSkippedText = single("--max-skipped")!;
        if (!int.TryParse(maxSkippedText, NumberStyles.None, CultureInfo.InvariantCulture, out var maxSkipped))
        {
            return Fail($"--max-skipped 必須是非負整數，目前是「{maxSkippedText}」");
        }

        if (inputs.Count == 0)
        {
            return Fail("缺少 Cobertura 或 TRX 檔案");
        }

        return Ok(options with { Threshold = threshold, Assemblies = assemblies, MaxSkipped = maxSkipped, Inputs = inputs });
    }

    private static string? SecretsError(Dictionary<string, List<string>> values, HashSet<string> flags)
    {
        var hasReport = values.ContainsKey("--secrets-report");
        var skip = flags.Contains("--skip-secrets");
        return (hasReport, skip) switch
        {
            (true, true) => "--secrets-report 與 --skip-secrets 不能同時使用",
            (false, false) => "缺少 --secrets-report（本機演練可改用 --skip-secrets）",
            _ => null,
        };
    }

    private static string? Required(Func<string, string?> single, params string[] names) =>
        names.FirstOrDefault(n => single(n) is null);

    private static RegistryParseResult Ok(RegistryOptions options) => new(options, null);

    private static RegistryParseResult Fail(string message) => new(null, $"{ErrorCodes.RegistryUsageError} {message}");
}
