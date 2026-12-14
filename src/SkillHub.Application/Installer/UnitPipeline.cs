using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Installer;

/// <summary>一個選版單位中的一個 CLI 與它的安裝方式。</summary>
internal sealed record UnitCli(CliTarget Cli, InstallMode Mode);

/// <summary>
/// install、update 共用的步驟 9–10（contracts/cli-installer.md）：下載或取快取套件 → sha256、大小、內容檢查 → 規劃 → 交易 → 結果。
/// 一個選版單位一個交易；任何一步失敗，整個單位失敗且沒有改動（FR-010）。
/// </summary>
internal sealed class UnitPipeline(InstallerDependencies deps, RegistryAccess access, InstallPlanner planner, TransactionRunner runner)
{
    /// <param name="selectionWarnings">選版本的提示（SH-W002、SH-W003、SH-W008），加在單位中每個 CLI 的結果。</param>
    /// <param name="packagesUsed">每個 CLI 實際取得的套件 sha256（稽核用），由這個方法填入。</param>
    public async Task<(List<UnitResult> Results, LockFile Lock)> ApplyAsync(
        RepoLocation repo,
        LockFile lockFile,
        RegistrySource source,
        string skill,
        CatalogVersion version,
        IReadOnlyList<CliPrecheck> prechecks,
        string installedAt,
        bool force,
        IReadOnlyList<InstallerIssue> selectionWarnings,
        Dictionary<CliTarget, string> packagesUsed,
        CancellationToken cancellationToken)
    {
        var clis = prechecks.Select(c => new UnitCli(c.Cli, c.Mode)).ToList();
        if (prechecks.All(c => c.Action == PlanAction.Unchanged))
        {
            return (prechecks.Select(c => Result(skill, c.Cli, c.Mode, InstallAction.Unchanged, c.Existing, version, [], [.. selectionWarnings, .. MinCliWarning(version, c.Cli)])).ToList(), lockFile);
        }

        // 9. 下載、驗證、解開
        var fetchWarnings = new Dictionary<CliTarget, List<InstallerIssue>>();
        var packages = new Dictionary<CliTarget, PackageFiles>();
        foreach (var check in prechecks.Where(c => c.Action != PlanAction.Unchanged))
        {
            var package = version.Package(check.Cli)!;
            var fileName = $"{skill}-{version.Version}-{check.Cli.ToValue()}.zip";
            var fetch = await access.GetPackageAsync(source, package, fileName, cancellationToken).ConfigureAwait(false);
            fetchWarnings[check.Cli] = [.. fetch.Warnings];
            if (fetch.Error is not null)
            {
                return (FailAll(clis, skill, lockFile, version, fetch.Error, selectionWarnings), lockFile);
            }

            packagesUsed[check.Cli] = package.Sha256;
            var (archive, archiveError) = deps.Archives.Read(fetch.Content!);
            var entryError = archiveError ?? PackageEntryRules.Check(archive!.Entries, check.Cli, skill);
            if (entryError is not null)
            {
                var error = new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"{fileName}：{entryError}");
                return (FailAll(clis, skill, lockFile, version, error, selectionWarnings), lockFile);
            }

            packages[check.Cli] = new PackageFiles(package, archive!.Files);
        }

        var plan = await planner.PlanAsync(repo, lockFile, skill, version, prechecks, packages, source.IndexUrl.AbsoluteUri, installedAt, force, cancellationToken).ConfigureAwait(false);
        if (plan.Error is not null)
        {
            return (FailAll(clis, skill, lockFile, version, plan.Error, selectionWarnings), lockFile);
        }

        // 10. 交易
        var applied = await runner.ApplyAsync(repo, plan.Changes, cancellationToken).ConfigureAwait(false);
        if (!applied.Succeeded)
        {
            return (FailAll(clis, skill, lockFile, version, WriteFailed(applied), selectionWarnings), lockFile);
        }

        var results = plan.Clis.Select(p =>
        {
            var existing = prechecks.First(c => c.Cli == p.Cli).Existing;
            var w = selectionWarnings.Concat(fetchWarnings.TryGetValue(p.Cli, out var fw) ? fw : []).Concat(p.Warnings);
            if (p.Action == InstallAction.Unchanged)
            {
                w = w.Concat(MinCliWarning(version, p.Cli));
            }

            return Result(skill, p.Cli, p.Mode, p.Action, existing, version, p.Files, w.ToList());
        }).ToList();
        return (results, plan.NewLock);
    }

    public static InstallerIssue WriteFailed(TransactionResult applied)
    {
        var where = applied.FailedPath is null ? "交易資料夾" : applied.FailedPath;
        return new InstallerIssue(ErrorCodes.InstallWriteFailed, $"無法寫入 {where}（{applied.Reason}），已恢復到操作前的狀態").WithFiles(applied.FailedPath is null ? [] : [applied.FailedPath]);
    }

    public static IReadOnlyList<InstallerIssue> MinCliWarning(CatalogVersion version, CliTarget cli)
    {
        var min = version.MinCliFor(cli);
        return min is null ? [] : [new InstallerIssue(ErrorCodes.InstallMinCli, $"{cli.ToValue()} 需要 {min} 以上", null)];
    }

    public static UnitResult Result(string skill, CliTarget cli, InstallMode mode, InstallAction action, Installation? existing, CatalogVersion version, IReadOnlyList<string> files, IReadOnlyList<InstallerIssue> warnings) =>
        new(skill, cli, mode, action, existing?.Version.ToString(), version.Version.ToString(), version.MinCliFor(cli), files.Order(StringComparer.Ordinal).ToList(), [], warnings);

    /// <summary>整個單位失敗：每個 CLI 一筆 <c>failed</c>，沒有改動。</summary>
    public static List<UnitResult> FailAll(IEnumerable<UnitCli> clis, string skill, LockFile lockFile, CatalogVersion? version, InstallerIssue error, IReadOnlyList<InstallerIssue> warnings) =>
        clis.Select(c => new UnitResult(
            skill,
            c.Cli,
            c.Mode,
            InstallAction.Failed,
            lockFile.Find(skill, c.Cli)?.Version.ToString(),
            version?.Version.ToString(),
            version?.MinCliFor(c.Cli),
            [],
            [error],
            warnings)).ToList();
}

/// <summary>寫入指令共用的步驟 4–5（contracts/cli-installer.md §2）：讀 lock 檔 → 寫入鎖 → 復原殘留交易（SH-W012）→ 重新讀 lock 檔。</summary>
internal static class WriteSession
{
    /// <returns>成功時 <c>Handle</c> 是寫入鎖（呼叫端負責釋放）；失敗時 <c>Error</c> 為頂層錯誤（SH-E015、SH-E018）。</returns>
    public static async Task<(LockFile? Lock, IDisposable? Handle, InstallerIssue? Error)> BeginAsync(
        InstallerDependencies deps, RepoLocation repo, TransactionRunner runner, List<InstallerIssue> warnings, CancellationToken cancellationToken)
    {
        var (_, lockError) = await LockFiles.ReadForWriteAsync(deps.FileSystem, repo, cancellationToken).ConfigureAwait(false);
        if (lockError is not null)
        {
            return (null, null, lockError);
        }

        var handle = await deps.WriteLock.TryAcquireAsync(repo.GitDir, cancellationToken).ConfigureAwait(false);
        if (handle is null)
        {
            return (null, null, new InstallerIssue(ErrorCodes.InstallWriteLockTimeout, "這個專案正在執行另一個 SkillHub 指令"));
        }

        try
        {
            var recovered = await runner.RecoverAsync(repo, cancellationToken).ConfigureAwait(false);
            if (recovered > 0)
            {
                warnings.Add(new InstallerIssue(ErrorCodes.InstallRecoveredInterrupted, $"上次的操作沒有完成，已依日誌復原 {recovered} 個交易", null));
            }

            var (lockFile, error) = await LockFiles.ReadForWriteAsync(deps.FileSystem, repo, cancellationToken).ConfigureAwait(false);
            if (error is not null)
            {
                handle.Dispose();
                return (null, null, error);
            }

            return (lockFile, handle, null);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }
}
