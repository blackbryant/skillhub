using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Installer;

/// <summary>安裝器用到的 port 與時間（組合根 <c>skillhub</c> 建立）。</summary>
public sealed record InstallerDependencies(
    IRepoLocator RepoLocator,
    IProjectFileSystem FileSystem,
    IConfigSource Config,
    IWriteLock WriteLock,
    IRegistryClient Registry,
    IIndexCache IndexCache,
    IPackageCache PackageCache,
    IPackageArchiveReader Archives,
    IAuditLog Audit,
    TimeProvider Time,
    string ToolVersion);

/// <summary>contracts/cli-installer.md install 的參數（已通過 SH-E190 檢查）。</summary>
public sealed record InstallRequest(string Skill, SemVersion? Version, IReadOnlyList<CliTarget> Targets, InstallMode CodexMode, bool Force, string? RegistryName);

/// <summary>
/// contracts/cli-installer.md install 步驟 2–10。每個選版單位一個交易；同一 Skill 的 codex（原生）＋antigravity 同一個交易（FR-010）。
/// 每個單位寫一筆稽核（成功與失敗，FR-019）。
/// </summary>
public sealed class InstallUseCase(InstallerDependencies deps)
{
    private const string Command = "install";

    public async Task<InstallerReport> ExecuteAsync(InstallRequest request, string workingDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var targets = request.Targets.Distinct().Order().ToList();
        var warnings = new List<InstallerIssue>();
        var audit = new AuditWriter(deps, Command, request.Force);

        // 2. repo 根目錄
        var repo = deps.RepoLocator.Locate(workingDirectory);
        if (repo is null)
        {
            var error = new InstallerIssue(ErrorCodes.InstallNotGitRepo, "不在 Git repo 內；project 範圍安裝需要 Git repo");
            return await TopLevelAsync(null, null, error, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        audit.Repo = repo.Root;

        // 3. 設定與允許清單
        var resolution = await InstallerConfiguration.ResolveAsync(deps.Config, repo.Root, request.RegistryName, cancellationToken).ConfigureAwait(false);
        warnings.AddRange(resolution.Warnings);
        if (resolution.Error is not null)
        {
            return await TopLevelAsync(repo, null, resolution.Error, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        var source = resolution.Selected!;
        audit.Registry = source.IndexUrl.AbsoluteUri;

        // 4. lock 檔
        var (_, lockError) = await LockFiles.ReadForWriteAsync(deps.FileSystem, repo, cancellationToken).ConfigureAwait(false);
        if (lockError is not null)
        {
            return await TopLevelAsync(repo, null, lockError, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        // 5. 寫入鎖 → 復原殘留交易 → 重新讀 lock 檔
        using var writeLock = await deps.WriteLock.TryAcquireAsync(repo.GitDir, cancellationToken).ConfigureAwait(false);
        if (writeLock is null)
        {
            var error = new InstallerIssue(ErrorCodes.InstallWriteLockTimeout, "這個專案正在執行另一個 SkillHub 指令");
            return await TopLevelAsync(repo, null, error, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        var runner = new TransactionRunner(deps.FileSystem);
        var recovered = await runner.RecoverAsync(repo, cancellationToken).ConfigureAwait(false);
        if (recovered > 0)
        {
            warnings.Add(new InstallerIssue(ErrorCodes.InstallRecoveredInterrupted, $"上次的操作沒有完成，已依日誌復原 {recovered} 個交易", null));
        }

        var (lockFile, lockError2) = await LockFiles.ReadForWriteAsync(deps.FileSystem, repo, cancellationToken).ConfigureAwait(false);
        if (lockError2 is not null)
        {
            return await TopLevelAsync(repo, null, lockError2, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        // 6. index
        var access = new RegistryAccess(deps.Registry, deps.IndexCache, deps.PackageCache, deps.Time);
        var index = await access.GetIndexAsync(source, cancellationToken).ConfigureAwait(false);
        warnings.AddRange(index.Warnings);
        if (index.Error is not null)
        {
            return await TopLevelAsync(repo, RegistryInfoOf(source, null), index.Error, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        var registryInfo = RegistryInfoOf(source, index);

        // 7. Skill
        var skill = index.Catalog!.Find(request.Skill);
        if (skill is null)
        {
            var error = new InstallerIssue(ErrorCodes.InstallSkillOrVersionNotFound, $"找不到 Skill「{request.Skill}」", "用 skillhub search 確認名稱");
            return await TopLevelAsync(repo, registryInfo, error, warnings, request, targets, audit, cancellationToken).ConfigureAwait(false);
        }

        var planner = new InstallPlanner(deps.FileSystem);
        var installedAt = LockFileWriter.FormatInstalledAt(deps.Time.GetLocalNow());
        var results = new List<UnitResult>();
        var current = lockFile!;
        foreach (var unit in Units(targets, request.CodexMode))
        {
            var (unitResults, newLock) = await RunUnitAsync(repo, current, source, access, planner, runner, skill, unit, request, installedAt, cancellationToken).ConfigureAwait(false);
            current = newLock;
            results.AddRange(unitResults);
            foreach (var r in unitResults)
            {
                audit.Add(r, unit.Packages.TryGetValue(r.Cli, out var sha) ? sha : null);
            }
        }

        results = results.OrderBy(r => r.Cli).ToList();
        if (!await audit.FlushAsync(cancellationToken).ConfigureAwait(false))
        {
            warnings.Add(AuditWriter.FailedWarning);
        }

        return new InstallerReport(Command, registryInfo, [], warnings, results);
    }

    private sealed class Unit(IReadOnlyList<CliTarget> clis, InstallMode codexMode)
    {
        public IReadOnlyList<CliTarget> Clis { get; } = clis;

        public InstallMode ModeOf(CliTarget cli) => cli == CliTarget.Codex ? codexMode : InstallMode.Native;

        /// <summary>每個 CLI 實際取得的套件 sha256（稽核用）。</summary>
        public Dictionary<CliTarget, string> Packages { get; } = [];
    }

    /// <summary>選版單位（data-model §4）：codex（原生）＋antigravity 同時要處理時合成一個成對單位，其他各自獨立。</summary>
    private static List<Unit> Units(IReadOnlyList<CliTarget> targets, InstallMode codexMode)
    {
        var paired = codexMode == InstallMode.Native && targets.Contains(CliTarget.Codex) && targets.Contains(CliTarget.Antigravity);
        var units = new List<Unit>();
        foreach (var cli in targets)
        {
            if (paired && cli == CliTarget.Antigravity)
            {
                continue;
            }

            units.Add(paired && cli == CliTarget.Codex ? new Unit([CliTarget.Codex, CliTarget.Antigravity], codexMode) : new Unit([cli], codexMode));
        }

        return units;
    }

    private async Task<(List<UnitResult> Results, LockFile Lock)> RunUnitAsync(
        RepoLocation repo, LockFile lockFile, RegistrySource source, RegistryAccess access, InstallPlanner planner, TransactionRunner runner,
        CatalogSkill skill, Unit unit, InstallRequest request, string installedAt, CancellationToken cancellationToken)
    {
        // 7. 選版本（規則 15：只處理共用的其中一個而另一個已安裝）
        SemVersion? mustEqual = null;
        if (unit.Clis.Count == 1 && InstallModes.UsesSharedAgentsFolder(unit.Clis[0], unit.ModeOf(unit.Clis[0])))
        {
            var other = unit.Clis[0] == CliTarget.Codex ? CliTarget.Antigravity : CliTarget.Codex;
            var otherInstallation = lockFile.Find(skill.Name, other);
            if (otherInstallation is not null && InstallModes.UsesSharedAgentsFolder(other, otherInstallation.Mode))
            {
                mustEqual = otherInstallation.Version;
            }
        }

        var selection = VersionSelector.Select(skill.Name, new VersionSelectionRequest(skill.Versions, unit.Clis, Requested: request.Version, MustEqual: mustEqual));
        if (selection.Kind != VersionSelectionKind.Selected)
        {
            return (FailAll(unit, skill.Name, lockFile, null, selection.Error!, selection.Warnings), lockFile);
        }

        var version = selection.Version!;

        // 8. 已安裝的狀態
        var prechecks = new List<CliPrecheck>();
        foreach (var cli in unit.Clis)
        {
            var check = await planner.PrecheckAsync(repo, lockFile, skill.Name, version, cli, unit.ModeOf(cli), request.Force, cancellationToken).ConfigureAwait(false);
            if (check.Error is not null)
            {
                return (FailAll(unit, skill.Name, lockFile, version, check.Error, []), lockFile);
            }

            prechecks.Add(check);
        }

        var fetchWarnings = new Dictionary<CliTarget, List<InstallerIssue>>();
        if (prechecks.All(c => c.Action == PlanAction.Unchanged))
        {
            return (prechecks.Select(c => Result(skill.Name, c.Cli, c.Mode, InstallAction.Unchanged, c.Existing, version, [], MinCliWarning(version, c.Cli))).ToList(), lockFile);
        }

        // 9. 下載、驗證、解開
        var packages = new Dictionary<CliTarget, PackageFiles>();
        foreach (var check in prechecks.Where(c => c.Action != PlanAction.Unchanged))
        {
            var package = version.Package(check.Cli)!;
            var fileName = $"{skill.Name}-{version.Version}-{check.Cli.ToValue()}.zip";
            var fetch = await access.GetPackageAsync(source, package, fileName, cancellationToken).ConfigureAwait(false);
            fetchWarnings[check.Cli] = [.. fetch.Warnings];
            if (fetch.Error is not null)
            {
                return (FailAll(unit, skill.Name, lockFile, version, fetch.Error, []), lockFile);
            }

            unit.Packages[check.Cli] = package.Sha256;
            var (archive, archiveError) = deps.Archives.Read(fetch.Content!);
            var entryError = archiveError ?? PackageEntryRules.Check(archive!.Entries, check.Cli, skill.Name);
            if (entryError is not null)
            {
                var error = new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"{fileName}：{entryError}");
                return (FailAll(unit, skill.Name, lockFile, version, error, []), lockFile);
            }

            packages[check.Cli] = new PackageFiles(package, archive!.Files);
        }

        var plan = await planner.PlanAsync(repo, lockFile, skill.Name, version, prechecks, packages, source.IndexUrl.AbsoluteUri, installedAt, request.Force, cancellationToken).ConfigureAwait(false);
        if (plan.Error is not null)
        {
            return (FailAll(unit, skill.Name, lockFile, version, plan.Error, []), lockFile);
        }

        // 10. 交易
        var applied = await runner.ApplyAsync(repo, plan.Changes, cancellationToken).ConfigureAwait(false);
        if (!applied.Succeeded)
        {
            var where = applied.FailedPath is null ? "交易資料夾" : applied.FailedPath;
            var error = new InstallerIssue(ErrorCodes.InstallWriteFailed, $"無法寫入 {where}（{applied.Reason}），已恢復到操作前的狀態").WithFiles(applied.FailedPath is null ? [] : [applied.FailedPath]);
            return (FailAll(unit, skill.Name, lockFile, version, error, []), lockFile);
        }

        var results = plan.Clis.Select(p =>
        {
            var existing = prechecks.First(c => c.Cli == p.Cli).Existing;
            var w = (fetchWarnings.TryGetValue(p.Cli, out var fw) ? fw : []).Concat(p.Warnings);
            if (p.Action == InstallAction.Unchanged)
            {
                w = w.Concat(MinCliWarning(version, p.Cli));
            }

            return Result(skill.Name, p.Cli, p.Mode, p.Action, existing, version, p.Files, w.ToList());
        }).ToList();
        return (results, plan.NewLock);
    }

    private static IReadOnlyList<InstallerIssue> MinCliWarning(CatalogVersion version, CliTarget cli)
    {
        var min = version.MinCliFor(cli);
        return min is null ? [] : [new InstallerIssue(ErrorCodes.InstallMinCli, $"{cli.ToValue()} 需要 {min} 以上", null)];
    }

    private static UnitResult Result(string skill, CliTarget cli, InstallMode mode, InstallAction action, Installation? existing, CatalogVersion version, IReadOnlyList<string> files, IReadOnlyList<InstallerIssue> warnings) =>
        new(skill, cli, mode, action, existing?.Version.ToString(), version.Version.ToString(), version.MinCliFor(cli), files.Order(StringComparer.Ordinal).ToList(), [], warnings);

    private static List<UnitResult> FailAll(Unit unit, string skill, LockFile lockFile, CatalogVersion? version, InstallerIssue error, IReadOnlyList<InstallerIssue> warnings) =>
        unit.Clis.Select(cli => new UnitResult(
            skill,
            cli,
            unit.ModeOf(cli),
            InstallAction.Failed,
            lockFile.Find(skill, cli)?.Version.ToString(),
            version?.Version.ToString(),
            version?.MinCliFor(cli),
            [],
            [error],
            warnings)).ToList();

    private static RegistryInfo RegistryInfoOf(RegistrySource source, IndexFetchResult? index) =>
        new(
            source.Name,
            source.IndexUrl.AbsoluteUri,
            index is null ? "none" : index.Source == IndexSource.Cache ? "cache" : "network",
            index?.CachedAt?.ToLocalTime().ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>頂層錯誤：沒有任何單位成立（contracts/error-codes.md §2）；每個由參數可確定的單位各寫一筆稽核。</summary>
    private static async Task<InstallerReport> TopLevelAsync(
        RepoLocation? repo, RegistryInfo? registry, InstallerIssue error, List<InstallerIssue> warnings, InstallRequest request, IReadOnlyList<CliTarget> targets, AuditWriter audit, CancellationToken cancellationToken)
    {
        foreach (var cli in targets)
        {
            audit.AddFailure(request.Skill, cli.ToValue(), cli == CliTarget.Codex ? request.CodexMode.ToValue() : InstallMode.Native.ToValue(), request.Version?.ToString(), error.Code);
        }

        if (!await audit.FlushAsync(cancellationToken).ConfigureAwait(false))
        {
            warnings.Add(AuditWriter.FailedWarning);
        }

        _ = repo;
        return new InstallerReport(Command, registry, [error], warnings, []);
    }
}

/// <summary>讀 lock 檔（contracts/lock-file.md）。</summary>
public static class LockFiles
{
    /// <summary>寫入指令用：不存在＝空；損毀或較新的次版號 → SH-E015。</summary>
    public static async Task<(LockFile? Lock, InstallerIssue? Error)> ReadForWriteAsync(IProjectFileSystem fileSystem, RepoLocation repo, CancellationToken cancellationToken)
    {
        var (lockFile, error, newer) = await ReadAsync(fileSystem, repo, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return (null, error);
        }

        if (newer)
        {
            return (null, new InstallerIssue(ErrorCodes.InstallLockFileInvalid, "lock 檔由較新版本的 SkillHub 產生，請更新安裝器", "更新 SkillHub 安裝器後重新執行").WithFiles([ManagedScope.LockFileName]));
        }

        return (lockFile, null);
    }

    public static async Task<(LockFile? Lock, InstallerIssue? Error, bool NewerMinor)> ReadAsync(IProjectFileSystem fileSystem, RepoLocation repo, CancellationToken cancellationToken)
    {
        var bytes = await fileSystem.ReadAllBytesAsync(Path.Combine(repo.Root, ManagedScope.LockFileName), cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            return (LockFile.Empty, null, false);
        }

        var read = LockFileReader.Read(bytes);
        return read.IsValid
            ? (read.Lock, null, read.IsNewerMinor)
            : (null, new InstallerIssue(ErrorCodes.InstallLockFileInvalid, read.Error!).WithFiles([ManagedScope.LockFileName]), false);
    }
}

/// <summary>讀三層設定並解析允許清單（contracts/config-and-network.md §1）。</summary>
public static class InstallerConfiguration
{
    public static async Task<RegistryResolution> ResolveAsync(IConfigSource config, string? repoRoot, string? registryName, CancellationToken cancellationToken)
    {
        var files = await config.ReadAsync(repoRoot, cancellationToken).ConfigureAwait(false);
        var org = AllowlistResolver.Parse(ConfigLevel.Org, files.Org.DisplayPath, files.Org.Content);
        var user = AllowlistResolver.Parse(ConfigLevel.User, files.User.DisplayPath, files.User.Content);
        var project = files.Project is null ? null : AllowlistResolver.Parse(ConfigLevel.Project, files.Project.DisplayPath, files.Project.Content);
        return AllowlistResolver.Resolve(org, user, project, registryName);
    }
}

/// <summary>收集一次指令的稽核紀錄，最後一次寫入（FR-019）。</summary>
internal sealed class AuditWriter(InstallerDependencies deps, string command, bool force)
{
    private readonly List<AuditEntry> _entries = [];

    public static InstallerIssue FailedWarning { get; } = new(ErrorCodes.InstallAuditWriteFailed, "無法寫入稽核紀錄（操作結果不變）", null);

    public string? Repo { get; set; }

    public string? Registry { get; set; }

    public void Add(UnitResult result, string? packageSha256) =>
        _entries.Add(new AuditEntry(
            deps.Time.GetLocalNow(), command, Repo, result.Skill, result.Cli.ToValue(), result.Mode?.ToValue(),
            result.FromVersion, result.ToVersion, Registry, packageSha256, result.Action.ToValue(), result.Code, force, deps.ToolVersion));

    public void AddFailure(string? skill, string? cli, string? mode, string? toVersion, string code) =>
        _entries.Add(new AuditEntry(deps.Time.GetLocalNow(), command, Repo, skill, cli, mode, null, toVersion, Registry, null, InstallAction.Failed.ToValue(), code, force, deps.ToolVersion));

    public async Task<bool> FlushAsync(CancellationToken cancellationToken)
    {
        if (_entries.Count == 0)
        {
            return true;
        }

        var ok = await deps.Audit.AppendAsync(_entries.ToList(), cancellationToken).ConfigureAwait(false);
        _entries.Clear();
        return ok;
    }
}
