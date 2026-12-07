using System.Reflection;
using Serilog;
using SkillHub.Domain;
using SkillHub.Infrastructure.Logging;

namespace SkillHub.Registry.Cli;

/// <summary>
/// <c>skillhub-registry</c> 進入點邏輯。stdout 只放結果；日誌、SH-E390、SH-E399 走 stderr（research R19）。
/// SH-E399 只輸出錯誤碼與例外類型；<c>--verbose</c> 才輸出堆疊。
/// </summary>
public static class RegistryCliApp
{
    public static string ToolVersion { get; } =
        typeof(RegistryCliApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(RegistryCliApp).Assembly.GetName().Version?.ToString(3)
        ?? "0.0.0";

    public static async Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr, ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        var parsed = RegistryCommandLine.Parse(args);
        if (parsed.Options is null)
        {
            await stderr.WriteLineAsync(parsed.Error).ConfigureAwait(false);
            await stderr.WriteLineAsync(RegistryCommandLine.Usage).ConfigureAwait(false);
            return RegistryExitCodes.UsageError;
        }

        var options = parsed.Options;
        logger ??= CreateLogger(options.Verbose, stderr);

        try
        {
            switch (options.Command)
            {
                case RegistryCommand.Help:
                    await stdout.WriteLineAsync(RegistryCommandLine.Usage).ConfigureAwait(false);
                    return RegistryExitCodes.Success;
                case RegistryCommand.Version:
                    await stdout.WriteLineAsync($"skillhub-registry {ToolVersion}").ConfigureAwait(false);
                    return RegistryExitCodes.Success;
                default:
                    // gate（003 Phase 3）、coverage（Phase 4）、publish／index（Phase B）在後續任務接上
                    await stderr.WriteLineAsync($"{ErrorCodes.RegistryInternalError} 指令「{options.Command.ToString().ToLowerInvariant()}」尚未提供").ConfigureAwait(false);
                    return RegistryExitCodes.InternalError;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (options.Verbose)
            {
                logger.Error(ex, "{Code} 非預期錯誤", ErrorCodes.RegistryInternalError);
            }

            await stderr.WriteLineAsync($"{ErrorCodes.RegistryInternalError} 非預期的內部錯誤：{ex.GetType().Name}").ConfigureAwait(false);
            return RegistryExitCodes.InternalError;
        }
    }

    /// <summary>Serilog 只輸出到 stderr；預設 Warning，--verbose 為 Debug。</summary>
    public static ILogger CreateLogger(bool verbose, TextWriter stderr)
    {
        var config = new LoggerConfiguration().WriteTo.Sink(new StderrSink(stderr));
        config = verbose ? config.MinimumLevel.Debug() : config.MinimumLevel.Warning();
        return config.CreateLogger();
    }
}
