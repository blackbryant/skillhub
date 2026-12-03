using System.Reflection;
using Serilog;
using SkillHub.Domain;

namespace SkillHub.Cli;

/// <summary>CLI 進入點邏輯。stdout 只放結果；日誌與 SH-E190／SH-E199 走 stderr。</summary>
public static class CliApp
{
    public static string ToolVersion { get; } =
        typeof(CliApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(CliApp).Assembly.GetName().Version?.ToString(3)
        ?? "0.0.0";

    public static async Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr, ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        var parsed = CommandLineParser.Parse(args);
        if (parsed.Options is null)
        {
            await stderr.WriteLineAsync(parsed.Error).ConfigureAwait(false);
            await stderr.WriteLineAsync(CommandLineParser.Usage).ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        var options = parsed.Options;
        logger ??= CreateLogger(options.Verbose, stderr);

        try
        {
            switch (options.Command)
            {
                case CliCommand.Help:
                    await stdout.WriteLineAsync(CommandLineParser.Usage).ConfigureAwait(false);
                    return ExitCodes.Passed;
                case CliCommand.Version:
                    await stdout.WriteLineAsync($"skillhub {ToolVersion}").ConfigureAwait(false);
                    return ExitCodes.Passed;
                default:
                    return await ValidateAsync(options, stdout, logger, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (options.Verbose)
            {
                logger.Error(ex, "{Code} 非預期錯誤", ErrorCodes.InternalError);
            }

            await stderr.WriteLineAsync($"{ErrorCodes.InternalError} 非預期的內部錯誤：{ex.GetType().Name}").ConfigureAwait(false);
            return ExitCodes.InternalError;
        }
    }

    private static Task<int> ValidateAsync(CliOptions options, TextWriter stdout, ILogger logger, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary>Serilog 只輸出到 stderr；預設 Warning，--verbose 為 Debug（research R11）。</summary>
    public static ILogger CreateLogger(bool verbose, TextWriter stderr)
    {
        var config = new LoggerConfiguration()
            .WriteTo.Sink(new StderrSink(stderr));
        config = verbose ? config.MinimumLevel.Debug() : config.MinimumLevel.Warning();
        return config.CreateLogger();
    }
}
