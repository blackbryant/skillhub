using System.Reflection;
using System.Text;
using Serilog;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Coverage;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Logging;
using SkillHub.Infrastructure.Registry;
using SkillHub.Registry.Cli.Adapters;
using SkillHub.Registry.Cli.Output;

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

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        ILogger? logger = null,
        RegistryDependencies? dependencies = null,
        CancellationToken cancellationToken = default)
    {
        dependencies ??= RegistryDependencies.Default;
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
                case RegistryCommand.Gate:
                    return await GateAsync(options, stdout, stderr, logger, dependencies, cancellationToken).ConfigureAwait(false);
                case RegistryCommand.Coverage:
                    return await CoverageAsync(options, stdout, stderr, cancellationToken).ConfigureAwait(false);
                default:
                    // publish／index（Phase B）在後續任務接上
                    await stderr.WriteLineAsync($"{ErrorCodes.RegistryInternalError} 指令「{options.Command.ToString().ToLowerInvariant()}」尚未提供").ConfigureAwait(false);
                    return RegistryExitCodes.InternalError;
            }
        }
        catch (GitCommandException ex) when (ex.Command == "rev-parse")
        {
            await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} 找不到指定的 git ref（--base 或 --head）").ConfigureAwait(false);
            return RegistryExitCodes.UsageError;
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

    /// <summary>contracts/registry-cli.md gate：結束碼 0／30／75。</summary>
    private static async Task<int> GateAsync(RegistryOptions options, TextWriter stdout, TextWriter stderr, ILogger logger, RegistryDependencies dependencies, CancellationToken cancellationToken)
    {
        using var http = new HttpClient(dependencies.CreateHandler()) { Timeout = RetryingHttp.RequestTimeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"skillhub-registry/{ToolVersion}");
        var retrying = new RetryingHttp(http, dependencies.Time);

        var secrets = options.SkipSecrets
            ? SecretsInput.Skip
            : await GitleaksReportReader.ReadAsync(options.SecretsReports, cancellationToken).ConfigureAwait(false);
        foreach (var error in secrets.Errors)
        {
            logger.Warning("{Code} {Reason}", ErrorCodes.CheckIncomplete, error);
        }

        var published = options.Index is null ? null : new PublishedVersionsReader(options.Index, retrying);
        var gate = new GateUseCase(
            new GitCli(Path.GetFullPath(options.Repo!)),
            new FileSkillDocumentReader(),
            new ExceptionListReader(),
            PackageRegistryClient.Create(http, dependencies.Time));

        var report = await gate.RunPullRequestAsync(new GateRequest(options.Base!, options.Head!, secrets, published), cancellationToken).ConfigureAwait(false);
        logger.Debug("gate 完成：{Skills} 個 Skill，通過 {Passed}", report.Skills.Count, report.Passed);

        if (options.Out is not null)
        {
            var path = Path.GetFullPath(options.Out);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, GateJsonWriter.Serialize(report), cancellationToken).ConfigureAwait(false);
        }

        if (options.Summary is not null)
        {
            await File.AppendAllTextAsync(Path.GetFullPath(options.Summary), GateMarkdownWriter.Render(report), Utf8, cancellationToken).ConfigureAwait(false);
        }

        if (options.Annotations)
        {
            await stdout.WriteAsync(GitHubAnnotationWriter.Render(report)).ConfigureAwait(false);
        }
        else if (options.Format == RegistryOutputFormat.Json)
        {
            await stdout.WriteAsync(Utf8.GetString(GateJsonWriter.Serialize(report))).ConfigureAwait(false);
        }
        else
        {
            await stdout.WriteAsync(GateTextWriter.Render(report)).ConfigureAwait(false);
        }

        await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);
        return report.Passed ? RegistryExitCodes.Success
            : GateVerdict.OnlyExternalServiceFailures(report) ? RegistryExitCodes.ExternalUnavailable
            : RegistryExitCodes.GateFailed;
    }

    /// <summary>contracts/registry-cli.md coverage：達標 0、未達或略過超過上限 33；輸入檔讀不到或格式錯誤 64。</summary>
    private static async Task<int> CoverageAsync(RegistryOptions options, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        var lines = new List<CoverageLine>();
        var tests = new List<TestOutcome>();
        foreach (var input in options.Inputs)
        {
            try
            {
                var text = await File.ReadAllTextAsync(input, cancellationToken).ConfigureAwait(false);
                if (input.EndsWith(".trx", StringComparison.OrdinalIgnoreCase))
                {
                    tests.AddRange(TrxReader.Read(text));
                }
                else
                {
                    lines.AddRange(CoberturaReader.Read(text));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CoverageInputException)
            {
                var reason = ex is CoverageInputException ? ex.Message : "檔案不存在或無法讀取";
                await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} {Path.GetFileName(input)}：{reason}").ConfigureAwait(false);
                return RegistryExitCodes.UsageError;
            }
        }

        var verdict = CoverageAggregator.Evaluate(lines, tests, options.Assemblies, options.Threshold, options.MaxSkipped);
        await stdout.WriteAsync(options.Format == RegistryOutputFormat.Json ? CoverageWriter.Json(verdict) : CoverageWriter.Text(verdict)).ConfigureAwait(false);
        await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);
        return verdict.Passed ? RegistryExitCodes.Success : RegistryExitCodes.CoverageFailed;
    }

    /// <summary>Serilog 只輸出到 stderr；預設 Warning，--verbose 為 Debug。</summary>
    public static ILogger CreateLogger(bool verbose, TextWriter stderr)
    {
        var config = new LoggerConfiguration().WriteTo.Sink(new StderrSink(stderr));
        config = verbose ? config.MinimumLevel.Debug() : config.MinimumLevel.Warning();
        return config.CreateLogger();
    }
}
