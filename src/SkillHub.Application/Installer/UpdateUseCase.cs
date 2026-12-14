using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Installer;

/// <summary>contracts/cli-installer.md update 的參數（已通過 SH-E190 檢查；update 不接受 <c>--registry</c>）。</summary>
/// <param name="Skill">省略＝lock 檔中的每個 Skill。</param>
/// <param name="Targets">空＝每個已安裝的 CLI。</param>
public sealed record UpdateRequest(string? Skill, SemVersion? Version, IReadOnlyList<CliTarget> Targets, bool Major, bool Force);

/// <summary>
/// contracts/cli-installer.md update 步驟 2–10（T054）。每個 Skill 依 lock 檔記錄的 Registry 取 index（FR-020）；
/// 一個選版單位一個交易（codex 原生＋antigravity 成對）。codex 的安裝方式沿用 lock 檔記錄。
/// </summary>
public sealed class UpdateUseCase(InstallerDependencies deps)
{
    private const string Command = "update";

    public async Task<InstallerReport> ExecuteAsync(UpdateRequest request, string workingDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var targets = request.Targets.Distinct().Order().ToList();
        var warnings = new List<InstallerIssue>();
        var audit = new AuditWriter(deps, Command, request.Force);

        // 2. repo 根目錄
        var repo = deps.RepoLocator.Locate(workingDirectory);
        if (repo is null)
        {
            return await TopLevelAsync(new InstallerIssue(ErrorCodes.InstallNotGitRepo, "不在 Git repo 內；project 範圍安裝需要 Git repo"), warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        audit.Repo = repo.Root;

        // 3. 設定與允許清單（只用來確認 lock 檔記錄的來源仍在允許清單中）。
        // QA P11-2（FR-020）：只有組織或使用者設定無效才中止；預設 Registry 選不出（例如 disableOfficial 且沒有 defaultRegistry）不影響 update，
        // 來源由步驟 7 依各 Skill 的 lock 檔記錄逐一檢查
        var resolution = await InstallerConfiguration.ResolveAsync(deps.Config, repo.Root, null, cancellationToken).ConfigureAwait(false);
        warnings.AddRange(resolution.Warnings);
        if (resolution.ConfigInvalid && resolution.Error is not null)
        {
            return await TopLevelAsync(resolution.Error, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        // 4–5. lock 檔、寫入鎖、復原
        var runner = new TransactionRunner(deps.FileSystem);
        var (lockFile, writeLock, sessionError) = await WriteSession.BeginAsync(deps, repo, runner, warnings, cancellationToken).ConfigureAwait(false);
        if (sessionError is not null)
        {
            return await TopLevelAsync(sessionError, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        using var held = writeLock;

        // 6. 要更新的 (Skill, CLI)
        var (selected, selectError) = Selection.Choose(lockFile!, request.Skill, targets);
        if (selectError is not null)
        {
            return await TopLevelAsync(selectError, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        var access = new RegistryAccess(deps.Registry, deps.IndexCache, deps.PackageCache, deps.Time);
        var planner = new InstallPlanner(deps.FileSystem);
        var pipeline = new UnitPipeline(deps, access, planner, runner);
        var installedAt = LockFileWriter.FormatInstalledAt(deps.Time.GetLocalNow());
        var indexes = new Dictionary<string, IndexFetchResult>(StringComparer.Ordinal);
        var results = new List<UnitResult>();
        var current = lockFile!;
        foreach (var (skill, clis) in selected)
        {
            foreach (var unit in Units(current, skill, clis))
            {
                var packages = new Dictionary<CliTarget, string>();
                var (unitResults, newLock) = await RunUnitAsync(repo, current, resolution, access, indexes, warnings, pipeline, planner, skill, unit, request, installedAt, packages, cancellationToken).ConfigureAwait(false);
                current = newLock;
                results.AddRange(unitResults);
                foreach (var r in unitResults)
                {
                    audit.Add(r, packages.TryGetValue(r.Cli, out var sha) ? sha : null, unit[0].Registry);
                }
            }
        }

        if (!await audit.FlushAsync(cancellationToken).ConfigureAwait(false))
        {
            warnings.Add(AuditWriter.FailedWarning);
        }

        return new InstallerReport(Command, null, [], warnings, results.OrderBy(r => r.Skill, StringComparer.Ordinal).ThenBy(r => r.Cli).ToList());
    }

    /// <summary>選版單位：codex（原生）＋antigravity 都要更新時合成一組，其他各自獨立。</summary>
    private static List<List<Installation>> Units(LockFile lockFile, string skill, IReadOnlyList<CliTarget> clis)
    {
        var installations = clis.Select(c => lockFile.Find(skill, c)!).ToList();
        var codex = installations.FirstOrDefault(i => i.Cli == CliTarget.Codex && i.Mode == InstallMode.Native);
        var antigravity = installations.FirstOrDefault(i => i.Cli == CliTarget.Antigravity);
        var units = new List<List<Installation>>();
        foreach (var installation in installations)
        {
            if (codex is not null && antigravity is not null && installation == antigravity)
            {
                continue;
            }

            units.Add(codex is not null && antigravity is not null && installation == codex ? [codex, antigravity] : [installation]);
        }

        return units;
    }

    private static async Task<(List<UnitResult> Results, LockFile Lock)> RunUnitAsync(
        RepoLocation repo,
        LockFile lockFile,
        RegistryResolution resolution,
        RegistryAccess access,
        Dictionary<string, IndexFetchResult> indexes,
        List<InstallerIssue> warnings,
        UnitPipeline pipeline,
        InstallPlanner planner,
        string skill,
        List<Installation> unit,
        UpdateRequest request,
        string installedAt,
        Dictionary<CliTarget, string> packages,
        CancellationToken cancellationToken)
    {
        var clis = unit.Select(i => new UnitCli(i.Cli, i.Mode)).ToList();
        List<UnitResult> Fail(InstallerIssue error, IReadOnlyList<InstallerIssue> selectionWarnings, CatalogVersion? version = null) =>
            UnitPipeline.FailAll(clis, skill, lockFile, version, error, selectionWarnings);

        // 8. 只更新共用 .agents/skills/ 的其中一個，而另一個也已安裝 → SH-E009（規則 15）
        if (unit.Count == 1 && InstallModes.UsesSharedAgentsFolder(unit[0].Cli, unit[0].Mode))
        {
            var other = lockFile.Find(skill, unit[0].Cli == CliTarget.Codex ? CliTarget.Antigravity : CliTarget.Codex);
            if (other is not null && InstallModes.UsesSharedAgentsFolder(other.Cli, other.Mode))
            {
                return (Fail(new InstallerIssue(
                    ErrorCodes.InstallSharedVersionMismatch,
                    $"codex 與 antigravity 共用 .agents/skills/{skill}/，必須一起更新",
                    "--target codex,antigravity"), []), lockFile);
            }
        }

        // 7. 依 lock 檔記錄的 Registry 取 index；來源不在允許清單 → SH-E004（不連網）
        var registryUrl = unit[0].Registry;
        var source = resolution.FindByIndexUrl(registryUrl);
        if (source is null)
        {
            return (Fail(new InstallerIssue(ErrorCodes.InstallSourceNotAllowed, $"{skill} 的來源 {registryUrl} 不在允許清單中", "確認組織或使用者設定的 Registry"), []), lockFile);
        }

        if (!indexes.TryGetValue(registryUrl, out var index))
        {
            index = await access.GetIndexAsync(source, cancellationToken).ConfigureAwait(false);
            indexes[registryUrl] = index;
            warnings.AddRange(index.Warnings);
        }

        if (index.Error is not null)
        {
            return (Fail(index.Error, []), lockFile);
        }

        var catalogSkill = index.Catalog!.Find(skill);
        if (catalogSkill is null)
        {
            return (Fail(new InstallerIssue(ErrorCodes.InstallSkillOrVersionNotFound, $"Registry 中找不到 Skill「{skill}」"), []), lockFile);
        }

        // 9. 選版本（規則 8–14）
        var currentVersion = unit[0].Version;
        var selection = VersionSelector.Select(skill, new VersionSelectionRequest(
            catalogSkill.Versions, unit.Select(i => i.Cli).ToList(), IsUpdate: true, Current: currentVersion, Requested: request.Version, AllowMajor: request.Major));
        if (selection.Kind == VersionSelectionKind.Failed)
        {
            return (Fail(selection.Error!, selection.Warnings), lockFile);
        }

        var prechecks = new List<CliPrecheck>();
        var version = selection.Version;
        var upToDate = selection.Kind == VersionSelectionKind.UpToDate || version!.Version.CompareTo(currentVersion) == 0;
        if (version is null)
        {
            // 目前的版本已不在 index 中、也沒有可升級的版本：維持不變
            return (unit.Select(i => new UnitResult(skill, i.Cli, i.Mode, InstallAction.Unchanged, i.Version.ToString(), i.Version.ToString(), i.MinCli, [], [], selection.Warnings)).ToList(), lockFile);
        }

        foreach (var installation in unit)
        {
            // 已是最新：完整 → unchanged；缺檔 → repaired（與 install 同一套狀態判斷）
            var check = upToDate
                ? await planner.PrecheckAsync(repo, lockFile, skill, version, installation.Cli, installation.Mode, request.Force, cancellationToken).ConfigureAwait(false)
                : await planner.PrecheckUpdateAsync(repo, skill, installation, request.Force, cancellationToken).ConfigureAwait(false);
            if (check.Error is not null)
            {
                return (Fail(check.Error, selection.Warnings, version), lockFile);
            }

            prechecks.Add(check);
        }

        // 10. 下載、驗證、交易
        return await pipeline.ApplyAsync(repo, lockFile, source, skill, version, prechecks, installedAt, request.Force, selection.Warnings, packages, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<InstallerReport> TopLevelAsync(InstallerIssue error, List<InstallerIssue> warnings, UpdateRequest request, IReadOnlyList<CliTarget> targets, AuditWriter audit, CancellationToken cancellationToken)
    {
        foreach (var cli in targets.Count == 0 ? [null] : targets.Select(t => (CliTarget?)t))
        {
            audit.AddFailure(request.Skill, cli?.ToValue(), null, request.Version?.ToString(), error.Code);
        }

        if (!await audit.FlushAsync(cancellationToken).ConfigureAwait(false))
        {
            warnings.Add(AuditWriter.FailedWarning);
        }

        return new InstallerReport(Command, null, [error], warnings, []);
    }
}

/// <summary>update、uninstall 步驟 6：從 lock 檔選出要處理的 (Skill, CLI)；指定的 Skill 或 CLI 沒有安裝 → 頂層 SH-E012（沒有任何改動）。</summary>
internal static class Selection
{
    public static (List<(string Skill, IReadOnlyList<CliTarget> Clis)> Selected, InstallerIssue? Error) Choose(LockFile lockFile, string? skill, IReadOnlyList<CliTarget> targets)
    {
        var skills = skill is null ? lockFile.Skills.Select(s => s.Name).Order(StringComparer.Ordinal).ToList() : [skill];
        var selected = new List<(string, IReadOnlyList<CliTarget>)>();
        foreach (var name in skills)
        {
            var installed = lockFile.Find(name)?.Installations.Select(i => i.Cli).Order().ToList() ?? [];
            if (installed.Count == 0)
            {
                return ([], new InstallerIssue(ErrorCodes.InstallNotInstalled, $"{name} 沒有安裝在這個專案", "用 skillhub list 查看已安裝的 Skill"));
            }

            var missing = targets.Where(t => !installed.Contains(t)).ToList();
            if (skill is not null && missing.Count > 0)
            {
                return ([], new InstallerIssue(
                    ErrorCodes.InstallNotInstalled,
                    $"{name} 沒有安裝在 {string.Join("、", missing.Select(c => c.ToValue()))}（已安裝：{string.Join("、", installed.Select(c => c.ToValue()))}）",
                    "用 skillhub list 查看已安裝的 Skill"));
            }

            var clis = targets.Count == 0 ? installed : targets.Where(installed.Contains).ToList();
            if (clis.Count > 0)
            {
                selected.Add((name, clis));
            }
        }

        // 沒有指定 Skill、但指定的 CLI 在任何 Skill 都沒有安裝
        var unused = targets.Where(t => !selected.Any(s => s.Item2.Contains(t))).ToList();
        if (skill is null && unused.Count > 0)
        {
            return ([], new InstallerIssue(ErrorCodes.InstallNotInstalled, $"沒有任何 Skill 安裝在 {string.Join("、", unused.Select(c => c.ToValue()))}", "用 skillhub list 查看已安裝的 Skill"));
        }

        return (selected, null);
    }
}
