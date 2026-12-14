using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Installer;

/// <summary>contracts/cli-installer.md uninstall 的參數（已通過 SH-E190 檢查）。</summary>
/// <param name="Targets">空＝這個 Skill 已安裝的每個 CLI。</param>
public sealed record UninstallRequest(string Skill, IReadOnlyList<CliTarget> Targets, bool Force);

/// <summary>
/// contracts/cli-installer.md uninstall（T055，FR-014、FR-015）：不連網、不讀設定。
/// 每個單位一個交易（codex 原生＋antigravity 同時移除時為一組）；每個 CLI 一筆稽核。
/// </summary>
public sealed class UninstallUseCase(InstallerDependencies deps)
{
    private const string Command = "uninstall";

    public async Task<InstallerReport> ExecuteAsync(UninstallRequest request, string workingDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var targets = request.Targets.Distinct().Order().ToList();
        var warnings = new List<InstallerIssue>();
        var audit = new AuditWriter(deps, Command, request.Force);

        var repo = deps.RepoLocator.Locate(workingDirectory);
        if (repo is null)
        {
            return await TopLevelAsync(new InstallerIssue(ErrorCodes.InstallNotGitRepo, "不在 Git repo 內；project 範圍安裝需要 Git repo"), warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        audit.Repo = repo.Root;
        var runner = new TransactionRunner(deps.FileSystem);
        var (lockFile, writeLock, sessionError) = await WriteSession.BeginAsync(deps, repo, runner, warnings, cancellationToken).ConfigureAwait(false);
        if (sessionError is not null)
        {
            return await TopLevelAsync(sessionError, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        using var held = writeLock;
        var (selected, selectError) = Selection.Choose(lockFile!, request.Skill, targets);
        if (selectError is not null)
        {
            return await TopLevelAsync(selectError, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        var planner = new InstallPlanner(deps.FileSystem);
        var results = new List<UnitResult>();
        var current = lockFile!;
        var clis = selected.Single().Clis;
        foreach (var unit in Units(current, request.Skill, clis))
        {
            var (unitResults, newLock) = await RunUnitAsync(repo, current, planner, runner, request, unit, cancellationToken).ConfigureAwait(false);
            current = newLock;
            results.AddRange(unitResults);
            foreach (var r in unitResults)
            {
                audit.Add(r, null, unit.First(i => i.Cli == r.Cli).Registry);
            }
        }

        if (!await audit.FlushAsync(cancellationToken).ConfigureAwait(false))
        {
            warnings.Add(AuditWriter.FailedWarning);
        }

        return new InstallerReport(Command, null, [], warnings, results.OrderBy(r => r.Cli).ToList());
    }

    private static List<List<Installation>> Units(LockFile lockFile, string skill, IReadOnlyList<CliTarget> clis)
    {
        var installations = clis.Select(c => lockFile.Find(skill, c)!).ToList();
        var codex = installations.FirstOrDefault(i => i.Cli == CliTarget.Codex && i.Mode == InstallMode.Native);
        var antigravity = installations.FirstOrDefault(i => i.Cli == CliTarget.Antigravity);
        var paired = codex is not null && antigravity is not null;
        return installations
            .Where(i => !(paired && i == antigravity))
            .Select(i => paired && i == codex ? new List<Installation> { codex!, antigravity! } : [i])
            .ToList();
    }

    private static async Task<(List<UnitResult> Results, LockFile Lock)> RunUnitAsync(
        RepoLocation repo, LockFile lockFile, InstallPlanner planner, TransactionRunner runner, UninstallRequest request, List<Installation> unit, CancellationToken cancellationToken)
    {
        var clis = unit.Select(i => new UnitCli(i.Cli, i.Mode)).ToList();
        var plan = await planner.PlanUninstallAsync(repo, lockFile, request.Skill, unit, request.Force, cancellationToken).ConfigureAwait(false);
        if (plan.Error is not null)
        {
            return (UnitPipeline.FailAll(clis, request.Skill, lockFile, null, plan.Error, []), lockFile);
        }

        var applied = await runner.ApplyAsync(repo, plan.Changes, cancellationToken).ConfigureAwait(false);
        if (!applied.Succeeded)
        {
            return (UnitPipeline.FailAll(clis, request.Skill, lockFile, null, UnitPipeline.WriteFailed(applied), []), lockFile);
        }

        var results = plan.Clis.Select(p =>
        {
            var existing = unit.First(i => i.Cli == p.Cli);
            return new UnitResult(request.Skill, p.Cli, p.Mode, InstallAction.Removed, existing.Version.ToString(), null, null, p.Files, [], p.Warnings);
        }).ToList();
        return (results, plan.NewLock);
    }

    private static async Task<InstallerReport> TopLevelAsync(InstallerIssue error, List<InstallerIssue> warnings, UninstallRequest request, IReadOnlyList<CliTarget> targets, AuditWriter audit, CancellationToken cancellationToken)
    {
        foreach (var cli in targets.Count == 0 ? [null] : targets.Select(t => (CliTarget?)t))
        {
            audit.AddFailure(request.Skill, cli?.ToValue(), null, null, error.Code);
        }

        if (!await audit.FlushAsync(cancellationToken).ConfigureAwait(false))
        {
            warnings.Add(AuditWriter.FailedWarning);
        }

        return new InstallerReport(Command, null, [error], warnings, []);
    }
}
