using SkillHub.Domain;

namespace SkillHub.Cli;

public enum CliCommand { Validate, Help, Version }

public enum OutputFormat { Text, Json }

public sealed record CliOptions(CliCommand Command, string? Path, OutputFormat Format, bool Ci, bool Verbose);

/// <summary>解析結果：成功時有 <see cref="Options"/>；失敗時 <see cref="Error"/> 以 SH-E190 開頭。</summary>
public sealed record ParseResult(CliOptions? Options, string? Error);

/// <summary>contracts/cli-validate.md 的手寫參數解析（research R7）。</summary>
public static class CommandLineParser
{
    public const string Usage =
        "用法：skillhub validate <path> [--format text|json] [--ci] [--verbose]\n" +
        "      skillhub --help | --version";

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

        if (args[0] != "validate")
        {
            return Fail($"不認識的指令「{args[0]}」");
        }

        string? path = null;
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
            return Fail("缺少要驗證的路徑");
        }

        return new ParseResult(new CliOptions(CliCommand.Validate, path, ci ? OutputFormat.Json : format, ci, verbose), null);
    }

    private static ParseResult Ok(CliCommand command) =>
        new(new CliOptions(command, null, OutputFormat.Text, false, false), null);

    private static ParseResult Fail(string message) =>
        new(null, $"{ErrorCodes.UsageError} {message}");
}
