using SkillHub.Domain;
using SkillHub.Domain.Model;

namespace SkillHub.Cli;

public enum CliCommand { Validate, Convert, Help, Version, Install, Update, Uninstall, List, Search }

public enum OutputFormat { Text, Json }

/// <param name="Out">convert 的輸出資料夾。</param>
/// <param name="Targets">convert 的 --target；null＝每份 Skill 宣告的全部 CLI。已去除重複並依 claude、codex、antigravity 排序。</param>
/// <param name="Installer">004 install／update／uninstall／list／search 的參數。</param>
public sealed record CliOptions(CliCommand Command, string? Path, OutputFormat Format, bool Ci, bool Verbose, string? Out = null, IReadOnlyList<CliTarget>? Targets = null, InstallerOptions? Installer = null);

/// <summary>解析結果：成功時有 <see cref="Options"/>；失敗時 <see cref="Error"/> 以 SH-E190 開頭。</summary>
public sealed record ParseResult(CliOptions? Options, string? Error);

/// <summary>001 contracts/cli-validate.md 與 002 contracts/cli-convert.md 的手寫參數解析（001 research R7）。</summary>
public static class CommandLineParser
{
    public const string Usage =
        "用法：skillhub validate <path> [--format text|json] [--ci] [--verbose]\n" +
        "      skillhub convert <path> --out <dir> [--target <cli>]… [--format text|json] [--ci] [--verbose]\n" +
        "      skillhub install <name>[@<version>] --target <cli>… [--codex-mode native|agents-md] [--force] [--registry <name>]\n" +
        "      skillhub update [<name>[@<version>]] [--target <cli>…] [--major] [--force]\n" +
        "      skillhub uninstall <name> [--target <cli>…] [--force]\n" +
        "      skillhub list\n" +
        "      skillhub search [<keyword>] [--registry <name>]\n" +
        "      （install、update、uninstall、list、search 共通：[--format text|json] [--ci] [--verbose]）\n" +
        "      skillhub --help | --version";

    private static string AllowedTargets => string.Join("、", CliTargets.AllowedValues);

    public static ParseResult Parse(string[] args)
    {
        if (args.Contains("--help") || args.Contains("-h"))
        {
            return Ok(CliCommand.Help);
        }

        if (args.Contains("--version"))
        {
            return Ok(CliCommand.Version);
        }

        if (args.Length == 0)
        {
            return Fail("缺少指令");
        }

        CliCommand command;
        switch (args[0])
        {
            case "validate": command = CliCommand.Validate; break;
            case "convert": command = CliCommand.Convert; break;
            case "install":
            case "update":
            case "uninstall":
            case "list":
            case "search":
                return InstallerCommandLine.Parse(args);
            default: return Fail($"不認識的指令「{args[0]}」");
        }

        var isConvert = command == CliCommand.Convert;
        string? path = null;
        string? output = null;
        HashSet<CliTarget>? targets = null;
        var format = OutputFormat.Text;
        var ci = false;
        var verbose = false;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--ci":
                    ci = true;
                    break;
                case "--verbose":
                    verbose = true;
                    break;
                case "--format":
                    if (i + 1 >= args.Length)
                    {
                        return Fail("--format 缺少值（text 或 json）");
                    }

                    var value = args[++i];
                    switch (value)
                    {
                        case "text": format = OutputFormat.Text; break;
                        case "json": format = OutputFormat.Json; break;
                        default: return Fail($"--format 的值「{value}」不正確，可用 text 或 json");
                    }

                    break;
                case "--out" when isConvert:
                    if (i + 1 >= args.Length || args[i + 1].Length == 0)
                    {
                        return Fail("--out 缺少輸出資料夾");
                    }

                    if (output is not null)
                    {
                        return Fail("只能指定一個 --out");
                    }

                    output = args[++i];
                    break;
                case "--target" when isConvert:
                    if (i + 1 >= args.Length)
                    {
                        return Fail($"--target 缺少值（{AllowedTargets}）");
                    }

                    targets ??= [];
                    foreach (var name in args[++i].Split(','))
                    {
                        if (!CliTargets.TryParse(name, out var target))
                        {
                            return Fail($"--target 的值「{name}」不認識，可用 {AllowedTargets}");
                        }

                        targets.Add(target);
                    }

                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        return Fail($"不認識的選項「{arg}」");
                    }

                    if (path is not null)
                    {
                        return Fail("只能指定一個路徑");
                    }

                    path = arg;
                    break;
            }
        }

        if (path is null)
        {
            return Fail(isConvert ? "缺少要轉換的路徑" : "缺少要驗證的路徑");
        }

        if (isConvert && output is null)
        {
            return Fail("缺少 --out <dir>");
        }

        return new ParseResult(new CliOptions(command, path, ci ? OutputFormat.Json : format, ci, verbose, output, targets?.Order().ToList()), null);
    }

    private static ParseResult Ok(CliCommand command) =>
        new(new CliOptions(command, null, OutputFormat.Text, false, false), null);

    internal static ParseResult Fail(string message) =>
        new(null, $"{ErrorCodes.UsageError} {message}");
}
