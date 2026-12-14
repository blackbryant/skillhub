using System.Reflection;
using Serilog;
using SkillHub.Application;
using SkillHub.Application.Conversion;
using SkillHub.Application.Installer;
using SkillHub.Application.Installer.Ports;
using SkillHub.Cli.Adapters;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Conversion;
using SkillHub.Infrastructure.Installer;
using SkillHub.Infrastructure.Logging;

namespace SkillHub.Cli;

/// <summary>
/// 安裝器的執行環境。正式程式全部用預設值；整合測試以假的 <see cref="Handler"/> 扮演 Registry、指定工作目錄與環境變數
/// （research R15：不在產品中留「略過 TLS」或「改用 http」的後門，只替換 handler）。
/// <see cref="GitCredentials"/> 取代 <c>git credential fill</c>（測試不讀取電腦上的真實憑證）；<see cref="DecorateFileSystem"/> 讓測試模擬寫入失敗。
/// </summary>
public sealed record InstallerHostOptions(
    HttpMessageHandler? Handler = null,
    TimeProvider? Time = null,
    string? WorkingDirectory = null,
    Func<string, string?>? GetEnvironmentVariable = null,
    IGitHubTokenSource? GitCredentials = null,
    Func<IProjectFileSystem, IProjectFileSystem>? DecorateFileSystem = null);

/// <summary>CLI 進入點邏輯。stdout 只放結果；日誌與 SH-E190／SH-E199 走 stderr。</summary>
public static class CliApp
{
    public static string ToolVersion { get; } =
        typeof(CliApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(CliApp).Assembly.GetName().Version?.ToString(3)
        ?? "0.0.0";

    public static async Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr, ILogger? logger = null, bool stdoutIsTerminal = false, CancellationToken cancellationToken = default, InstallerHostOptions? installerHost = null)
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
                case CliCommand.Convert:
                    return await ConvertAsync(options, stdout, logger, stdoutIsTerminal, cancellationToken).ConfigureAwait(false);
                case CliCommand.Install:
                case CliCommand.Update:
                case CliCommand.Uninstall:
                    return await InstallerAsync(options, stdout, logger, stdoutIsTerminal, installerHost ?? new InstallerHostOptions(), cancellationToken).ConfigureAwait(false);
                case CliCommand.List:
                case CliCommand.Search:
                    // 004 US4 尚未提供；在連線與讀檔之前停止，沒有任何副作用
                    await stderr.WriteLineAsync($"{ErrorCodes.UsageError} {args[0]} 尚未提供（004 後續版本）").ConfigureAwait(false);
                    return ExitCodes.UsageError;
                default:
                    return await ValidateAsync(options, stdout, logger, stdoutIsTerminal, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (options.Verbose)
            {
                logger.Error(ex, "{Code} 非預期錯誤", ErrorCodes.InternalError);
            }

            var message = $"非預期的內部錯誤：{ex.GetType().Name}";
            await stderr.WriteLineAsync($"{ErrorCodes.InternalError} {message}").ConfigureAwait(false);
            if (InstallerCommandName(options.Command) is { } command && options.Format == OutputFormat.Json)
            {
                // QA R3：contracts/error-codes.md §2 把 SH-E199 列為頂層錯誤；機器可讀輸出仍是一份符合 schema 的 JSON（results 為空）。
                // 不寫例外訊息與堆疊（可能含路徑），只寫型別名稱
                var report = new InstallerReport(command, null, [new InstallerIssue(ErrorCodes.InternalError, message, "以 --verbose 重新執行並回報問題")], [], []);
                InstallerJsonWriter.Write(report, stdout, options.Ci ? "ci" : "normal", ExitCodes.InternalError, ToolVersion);
                await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            return ExitCodes.InternalError;
        }
    }

    private static async Task<int> ValidateAsync(CliOptions options, TextWriter stdout, ILogger logger, bool stdoutIsTerminal, CancellationToken cancellationToken)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var fileSystem = new PhysicalSkillFileSystem();
        var useCase = new ValidateSkillsUseCase(new FileSystemSkillLocator(), new FileSkillDocumentReader(), fileSystem);

        logger.Debug("開始驗證 {Path}", options.Path);
        var report = await useCase.ExecuteAsync(options.Path!, cancellationToken).ConfigureAwait(false);
        foreach (var result in report.Results)
        {
            logger.Debug("{Path} {Status} {Codes}", result.Path, result.Passed ? "PASS" : "FAIL", result.Errors.Select(e => e.Code).ToArray());
        }

        var workingDirectory = Directory.GetCurrentDirectory();
        if (options.Format == OutputFormat.Json)
        {
            // --ci 與 --format json 走同一個 writer，只差 mode（SC-003）
            JsonReportWriter.Write(report, stdout, workingDirectory, options.Ci ? "ci" : "normal");
        }
        else
        {
            var color = stdoutIsTerminal && !options.Ci && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
            TextReportWriter.Write(report, stdout, workingDirectory, color);
        }

        await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);

        logger.Debug("驗證完成，{Count} 份，耗時 {ElapsedMs} ms", report.Results.Count, stopwatch.ElapsedMilliseconds);
        return report.Passed ? ExitCodes.Passed : ExitCodes.ValidationFailed;
    }

    /// <summary>002 contracts/cli-convert.md。日誌只記錄路徑、碼與耗時，不記錄指令內容與腳本內容。</summary>
    private static async Task<int> ConvertAsync(CliOptions options, TextWriter stdout, ILogger logger, bool stdoutIsTerminal, CancellationToken cancellationToken)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var fileSystem = new PhysicalSkillFileSystem();
        var useCase = new ConvertSkillsUseCase(
            new FileSystemSkillLocator(),
            new FileSkillDocumentReader(),
            fileSystem,
            new ScriptContentReader(),
            new AtomicOutputWriter(),
            new OutputPathGuard(fileSystem));

        logger.Debug("開始轉換 {Path} → {Out}", options.Path, options.Out);
        var report = await useCase.ExecuteAsync(new ConversionRequest(options.Path!, options.Out!, options.Targets), cancellationToken).ConfigureAwait(false);
        foreach (var result in report.Results)
        {
            logger.Debug("{Path} {Status} {Codes}", result.Path, result.Passed ? "OK" : "FAIL", result.Errors.Select(e => e.Code).ToArray());
        }

        var workingDirectory = Directory.GetCurrentDirectory();
        if (options.Format == OutputFormat.Json)
        {
            ConvertJsonWriter.Write(report, stdout, workingDirectory, options.Ci ? "ci" : "normal");
        }
        else
        {
            var color = stdoutIsTerminal && !options.Ci && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
            ConvertTextWriter.Write(report, stdout, workingDirectory, color);
        }

        await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);
        logger.Debug("轉換完成，{Count} 份，耗時 {ElapsedMs} ms", report.Results.Count, stopwatch.ElapsedMilliseconds);
        return report.Passed ? ExitCodes.Passed : ExitCodes.ConversionFailed;
    }

    private static string? InstallerCommandName(CliCommand command) => command switch
    {
        CliCommand.Install => "install",
        CliCommand.Update => "update",
        CliCommand.Uninstall => "uninstall",
        _ => null,
    };

    /// <summary>004 contracts/cli-installer.md install、update、uninstall。日誌只記錄 Skill、CLI、碼與耗時，不記錄網址查詢字串與 Token。</summary>
    private static async Task<int> InstallerAsync(CliOptions options, TextWriter stdout, ILogger logger, bool stdoutIsTerminal, InstallerHostOptions host, CancellationToken cancellationToken)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var installer = options.Installer!;
        // research R6：GH_TOKEN → GITHUB_TOKEN → git credential fill；只有 auth: github 的 Registry 才會讀取
        var tokens = new GitHubTokenChain(
            new EnvironmentTokenSource(host.GetEnvironmentVariable ?? Environment.GetEnvironmentVariable),
            host.GitCredentials ?? new GitCredentialSource());
        using var registry = new RegistryHttpClient(host.Handler ?? SharedHandler.Value, host.Time ?? TimeProvider.System, ToolVersion, tokens);
        var deps = CreateInstallerDependencies(host, registry);
        var workingDirectory = host.WorkingDirectory ?? Directory.GetCurrentDirectory();

        logger.Debug("開始 {Command} {Skill} → {Targets}", InstallerCommandName(options.Command), installer.SkillName, installer.Targets.Select(t => t.ToValue()).ToArray());
        var report = options.Command switch
        {
            CliCommand.Update => await new UpdateUseCase(deps).ExecuteAsync(
                new UpdateRequest(installer.SkillName, installer.Version, installer.Targets, installer.Major, installer.Force), workingDirectory, cancellationToken).ConfigureAwait(false),
            CliCommand.Uninstall => await new UninstallUseCase(deps).ExecuteAsync(
                new UninstallRequest(installer.SkillName!, installer.Targets, installer.Force), workingDirectory, cancellationToken).ConfigureAwait(false),
            _ => await new InstallUseCase(deps).ExecuteAsync(
                new InstallRequest(installer.SkillName!, installer.Version, installer.Targets, installer.CodexMode ?? InstallMode.Native, installer.Force, installer.RegistryName), workingDirectory, cancellationToken).ConfigureAwait(false),
        };
        var exitCode = ExitCodes.SelectForCodes(report.ErrorCodes);
        foreach (var result in report.Results)
        {
            logger.Debug("{Skill} {Cli} {Action} {Codes}", result.Skill, result.Cli.ToValue(), result.Action.ToValue(), result.Errors.Select(e => e.Code).ToArray());
        }

        WriteInstallerReport(report, options, stdout, stdoutIsTerminal, exitCode);
        await stdout.FlushAsync(cancellationToken).ConfigureAwait(false);
        logger.Debug("完成，結束碼 {ExitCode}，耗時 {ElapsedMs} ms", exitCode, stopwatch.ElapsedMilliseconds);
        return exitCode;
    }

    private static readonly Lazy<HttpMessageHandler> SharedHandler = new(RegistryHttpClient.CreateHandler);

    private static InstallerDependencies CreateInstallerDependencies(InstallerHostOptions host, IRegistryClient registry)
    {
        var env = host.GetEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        var time = host.Time ?? TimeProvider.System;
        var home = ConfigFileSource.DefaultUserHome(env);
        var store = new UserStore(home);
        return new InstallerDependencies(
            new RepoLocator(),
            host.DecorateFileSystem is null ? new PhysicalProjectFileSystem() : host.DecorateFileSystem(new PhysicalProjectFileSystem()),
            ConfigFileSource.FromEnvironment(env),
            new FileWriteLock(time),
            registry,
            store,
            store,
            new ZipPackageReader(),
            store,
            time,
            ToolVersion);
    }

    private static void WriteInstallerReport(InstallerReport report, CliOptions options, TextWriter stdout, bool stdoutIsTerminal, int exitCode)
    {
        if (options.Format == OutputFormat.Json)
        {
            InstallerJsonWriter.Write(report, stdout, options.Ci ? "ci" : "normal", exitCode, ToolVersion);
        }
        else
        {
            var color = stdoutIsTerminal && !options.Ci && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
            InstallerTextWriter.Write(report, stdout, color);
        }
    }

    /// <summary>Serilog 只輸出到 stderr；預設 Warning，--verbose 為 Debug（research R11）。</summary>
    public static ILogger CreateLogger(bool verbose, TextWriter stderr)
    {
        var config = new LoggerConfiguration()
            .WriteTo.Sink(new StderrSink(stderr));
        config = verbose ? config.MinimumLevel.Debug() : config.MinimumLevel.Warning();
        return config.CreateLogger();
    }
}
