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
                case RegistryCommand.Publish:
                    return await PublishAsync(options, stdout, stderr, logger, dependencies, cancellationToken).ConfigureAwait(false);
                case RegistryCommand.Index:
                    return await IndexAsync(options, stdout, stderr, dependencies, cancellationToken).ConfigureAwait(false);
                default:
                    await stderr.WriteLineAsync($"{ErrorCodes.RegistryInternalError} 指令「{options.Command.ToString().ToLowerInvariant()}」尚未提供").ConfigureAwait(false);
                    return RegistryExitCodes.InternalError;
            }
        }
        catch (GitCommandException ex) when (ex.Command == "rev-parse")
        {
            var which = options.Command == RegistryCommand.Publish ? "--tag" : "--base 或 --head";
            await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} 找不到指定的 git ref（{which}）").ConfigureAwait(false);
            return RegistryExitCodes.UsageError;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (options.Verbose)
            {
                // 堆疊只在 --verbose 輸出；先遮蔽 Token（例外訊息可能來自 HttpClient 或處理器，不保證不含授權資訊）
                logger.Error("{Code} 非預期錯誤：{Detail}", ErrorCodes.RegistryInternalError, Redact(ex.ToString(), dependencies.Environment(GitHubApiClient.TokenVariable)));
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

    /// <summary>contracts/registry-cli.md publish：結束碼 0（成功或略過）／31／32／75。發佈紀錄寫 stdout 與 <c>$GITHUB_STEP_SUMMARY</c>。</summary>
    private static async Task<int> PublishAsync(RegistryOptions options, TextWriter stdout, TextWriter stderr, ILogger logger, RegistryDependencies dependencies, CancellationToken cancellationToken)
    {
        if (!IsRepositorySlug(options.GitHub))
        {
            await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} --github 必須是 owner/repo 格式").ConfigureAwait(false);
            return RegistryExitCodes.UsageError;
        }

        if (options.SkipSecrets && !options.DryRun)
        {
            await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} publish 只有本機演練（--dry-run --store）可以使用 --skip-secrets").ConfigureAwait(false);
            return RegistryExitCodes.UsageError;
        }

        using var http = new HttpClient(dependencies.CreateHandler()) { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"skillhub-registry/{ToolVersion}");
        var stores = await CreateStoresAsync(options, http, stderr, dependencies).ConfigureAwait(false);
        if (stores is null)
        {
            return RegistryExitCodes.UsageError;
        }

        var secrets = options.SkipSecrets
            ? SecretsInput.Skip
            : await GitleaksReportReader.ReadAsync(options.SecretsReports, cancellationToken).ConfigureAwait(false);
        foreach (var error in secrets.Errors)
        {
            logger.Warning("{Code} {Reason}", ErrorCodes.CheckIncomplete, error);
        }

        var git = new GitCli(Path.GetFullPath(options.Repo!));
        var gate = new GateUseCase(git, new FileSkillDocumentReader(), new ExceptionListReader(), PackageRegistryClient.Create(http, dependencies.Time));
        var actor = dependencies.Environment("GITHUB_ACTOR") is { Length: > 0 } ci ? ci : "local";
        var useCase = new PublishUseCase(git, gate, new ConverterAdapter(git), stores.Value.Releases, stores.Value.Index, dependencies.Time, ToolVersion);
        var result = await useCase.RunAsync(new PublishRequest(options.Tag!, secrets, actor, options.IndexLockTimeout), cancellationToken).ConfigureAwait(false);

        await stdout.WriteAsync(options.Format == RegistryOutputFormat.Json ? PublishWriter.Json(result, actor) : PublishWriter.Text(result, actor)).ConfigureAwait(false);
        await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);
        if (dependencies.Environment("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
        {
            await File.AppendAllTextAsync(summary, PublishWriter.Markdown(result, actor), Utf8, cancellationToken).ConfigureAwait(false);
        }

        return result.Failure switch
        {
            PublishFailure.None => RegistryExitCodes.Success,
            PublishFailure.IndexConflict => RegistryExitCodes.IndexConflict,
            PublishFailure.ExternalUnavailable => RegistryExitCodes.ExternalUnavailable,
            _ => RegistryExitCodes.PublishFailed,
        };
    }

    /// <summary>contracts/registry-cli.md index：結束碼 0（已更新或沒有變更）／32（衝突、排隊逾時、讀寫失敗）／31（SH-E328）。</summary>
    private static async Task<int> IndexAsync(RegistryOptions options, TextWriter stdout, TextWriter stderr, RegistryDependencies dependencies, CancellationToken cancellationToken)
    {
        if (options.GitHub is not null && !IsRepositorySlug(options.GitHub))
        {
            await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} --github 必須是 owner/repo 格式").ConfigureAwait(false);
            return RegistryExitCodes.UsageError;
        }

        using var http = new HttpClient(dependencies.CreateHandler()) { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"skillhub-registry/{ToolVersion}");
        var stores = await CreateStoresAsync(options, http, stderr, dependencies).ConfigureAwait(false);
        if (stores is null)
        {
            return RegistryExitCodes.UsageError;
        }

        var git = new GitCli(Path.GetFullPath(options.Repo!));
        var update = new IndexUpdateUseCase(stores.Value.Releases, stores.Value.Index, ct => ReadDeprecationsOnMainAsync(git, ct), dependencies.Time);
        var result = await update.RunAsync(options.AsOf, options.IndexLockTimeout, cancellationToken).ConfigureAwait(false);
        switch (result.Status)
        {
            case IndexUpdateStatus.Written:
                await stdout.WriteLineAsync($"index.json 已更新：{result.Index!.Skills.Count} 個 Skill（asOf {result.Index.AsOf:yyyy-MM-dd}）").ConfigureAwait(false);
                return RegistryExitCodes.Success;
            case IndexUpdateStatus.Unchanged:
                await stdout.WriteLineAsync("index.json 沒有變更").ConfigureAwait(false);
                return RegistryExitCodes.Success;
            default:
                foreach (var error in result.Errors)
                {
                    await stdout.WriteLineAsync($"{error.Code} {error.Message}").ConfigureAwait(false);
                    await stdout.WriteLineAsync($"  建議：{error.Suggestion}").ConfigureAwait(false);
                }

                return result.Errors.Any(e => e.Code == ErrorCodes.IndexWriteConflict) ? RegistryExitCodes.IndexConflict : RegistryExitCodes.PublishFailed;
        }
    }

    /// <summary>main 上的 <c>registry/deprecations.json</c>；沒有 main 時讀 HEAD（index workflow 的 checkout 即 main）。</summary>
    private static async Task<byte[]?> ReadDeprecationsOnMainAsync(GitCli git, CancellationToken cancellationToken)
    {
        var commit = await MainBranch.ResolveAsync(git, [.. MainBranch.DefaultRefs, "HEAD"], cancellationToken).ConfigureAwait(false);
        return commit is null ? null : await git.ReadFileAtAsync(commit, Domain.Registry.DeprecationLedger.FilePath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>--store</c>：本機資料夾；否則 GitHub（需要 <c>GITHUB_TOKEN</c>，缺少 → SH-E390）。</summary>
    private static async Task<(IReleaseStore Releases, IIndexStore Index)?> CreateStoresAsync(RegistryOptions options, HttpClient http, TextWriter stderr, RegistryDependencies dependencies)
    {
        if (options.Store is not null)
        {
            // 本機演練：publish 與 index 用同一個固定網址前綴，store 內的 index.json 才會一致（index 不接受 --store 與 --github 併用）
            return (new FileReleaseStore(options.Store), new FileIndexStore(options.Store));
        }

        if (dependencies.Environment(GitHubApiClient.TokenVariable) is not { Length: > 0 } token)
        {
            await stderr.WriteLineAsync($"{ErrorCodes.RegistryUsageError} 缺少環境變數 {GitHubApiClient.TokenVariable}").ConfigureAwait(false);
            return null;
        }

        var api = new GitHubApiClient(http, options.GitHub!, token, dependencies.Time);
        return (new GitHubReleaseStore(api), new GitHubIndexStore(api));
    }

    private static bool IsRepositorySlug(string? value) =>
        value is not null && System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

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

    /// <summary>把 <paramref name="secret"/> 從文字中遮蔽（SH-E399 不得包含 Token）。</summary>
    internal static string Redact(string text, string? secret) =>
        string.IsNullOrEmpty(secret) ? text : text.Replace(secret, "***", StringComparison.Ordinal);

    /// <summary>Serilog 只輸出到 stderr；預設 Warning，--verbose 為 Debug。</summary>
    public static ILogger CreateLogger(bool verbose, TextWriter stderr)
    {
        var config = new LoggerConfiguration().WriteTo.Sink(new StderrSink(stderr));
        config = verbose ? config.MinimumLevel.Debug() : config.MinimumLevel.Warning();
        return config.CreateLogger();
    }
}
