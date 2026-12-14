using System.Text;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Installer.Lock;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Installer;

public enum PlanAction
{
    Install,
    Repair,
    Switch,
    Unchanged,

    /// <summary>update：版本改變（升或降），寫入新版本、刪除新版本沒有的舊檔。</summary>
    Update,
}

/// <summary>步驟 8 的結果：這個 CLI 要做什麼，或為什麼不能做。</summary>
public sealed record CliPrecheck(CliTarget Cli, InstallMode Mode, PlanAction Action, Installation? Existing, InstallationState? State, InstallerIssue? Error);

/// <summary>一個 CLI 的套件：index 的紀錄與解開後的檔案。</summary>
public sealed record PackageFiles(CatalogPackage Package, IReadOnlyDictionary<string, byte[]> Files);

public sealed record PlannedCli(CliTarget Cli, InstallMode Mode, InstallAction Action, IReadOnlyList<string> Files, IReadOnlyList<InstallerIssue> Warnings);

/// <summary>一個交易的內容：變更、套用後的 lock 檔、各 CLI 的結果。<see cref="Error"/> 不為 null 時不套用。</summary>
public sealed record InstallPlan(IReadOnlyList<FileChange> Changes, LockFile NewLock, IReadOnlyList<PlannedCli> Clis, InstallerIssue? Error);

/// <summary>
/// data-model §3、§5、contracts/cli-installer.md install 步驟 8–9：依 lock 檔、磁碟狀態與套件內容算出一個選版單位的 <see cref="FileChange"/>。
/// 只讀磁碟，不寫入。共用檔案（codex 原生＋antigravity）只寫一次，lock 檔各記一筆（FR-005a）。
/// </summary>
public sealed partial class InstallPlanner(IProjectFileSystem fileSystem)
{
    /// <summary>data-model §5：比對磁碟得到狀態。</summary>
    public async Task<InstallationState> EvaluateAsync(RepoLocation repo, string skill, Installation installation, CancellationToken cancellationToken)
    {
        if (installation.Mode == InstallMode.AgentsMd)
        {
            var bytes = await fileSystem.ReadAllBytesAsync(Full(repo, ManagedScope.AgentsMdFile), cancellationToken).ConfigureAwait(false);
            var (document, error) = AgentsMdDocument.Parse(bytes);
            if (document is null)
            {
                return InstallationStateEvaluator.EvaluateAgentsMd(installation, new AgentsMdBlockStatus(true, null, error));
            }

            var lookup = document.Find(skill);
            return InstallationStateEvaluator.EvaluateAgentsMd(installation, new AgentsMdBlockStatus(document.Exists, lookup.Block?.Sha256, lookup.Error));
        }

        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var file in installation.Files)
        {
            var content = await fileSystem.ReadAllBytesAsync(Full(repo, file.Path), cancellationToken).ConfigureAwait(false);
            hashes[file.Path] = content is null ? null : Sha256Hex.Of(content);
        }

        return InstallationStateEvaluator.EvaluateNative(installation, hashes);
    }

    /// <summary>contracts/cli-installer.md install 步驟 8。版本不同 → SH-E008（即使 --force）；codex 方式不同 → SH-E010（--force → 切換）。</summary>
    public async Task<CliPrecheck> PrecheckAsync(RepoLocation repo, LockFile lockFile, string skill, CatalogVersion version, CliTarget cli, InstallMode mode, bool force, CancellationToken cancellationToken)
    {
        var existing = lockFile.Find(skill, cli);
        if (existing is null)
        {
            return new CliPrecheck(cli, mode, PlanAction.Install, null, null, null);
        }

        if (existing.Version.CompareTo(version.Version) != 0)
        {
            return Fail(new InstallerIssue(
                ErrorCodes.InstallOtherVersionInstalled,
                $"{skill} 已安裝 {existing.Version} 到 {cli.ToValue()}",
                $"改用 skillhub update {skill}@{version.Version} --target {cli.ToValue()}"));
        }

        if (existing.Mode != mode)
        {
            if (!force)
            {
                return Fail(new InstallerIssue(
                    ErrorCodes.InstallCodexModeConflict,
                    $"{skill} 已用{ModeLabel(existing.Mode)}安裝到 codex",
                    "加 --force 改用新方式（舊方式的檔案或區塊會被移除）"));
            }

            return new CliPrecheck(cli, mode, PlanAction.Switch, existing, null, null);
        }

        var state = await EvaluateAsync(repo, skill, existing, cancellationToken).ConfigureAwait(false);
        switch (state.Kind)
        {
            case InstallationStateKind.Intact:
                return new CliPrecheck(cli, mode, PlanAction.Unchanged, existing, state, null);
            case InstallationStateKind.Missing:
                return new CliPrecheck(cli, mode, PlanAction.Repair, existing, state, null);
            case InstallationStateKind.Modified when force:
                return new CliPrecheck(cli, mode, PlanAction.Repair, existing, state, null);
            case InstallationStateKind.Modified:
                return Fail(new InstallerIssue(
                    ErrorCodes.InstallFilesModified,
                    $"{state.ModifiedFiles.Count} 個檔案在安裝後被修改：{string.Join("、", state.ModifiedFiles)}",
                    "備份修改後加 --force").WithFiles(state.ModifiedFiles));
            default:
                return Fail(new InstallerIssue(ErrorCodes.InstallAgentsMdInvalid, state.CorruptReason ?? "AGENTS.md 區塊損毀"));
        }

        CliPrecheck Fail(InstallerIssue error) => new(cli, mode, PlanAction.Unchanged, existing, null, error);
    }

    public async Task<InstallPlan> PlanAsync(
        RepoLocation repo,
        LockFile lockFile,
        string skill,
        CatalogVersion version,
        IReadOnlyList<CliPrecheck> prechecks,
        IReadOnlyDictionary<CliTarget, PackageFiles> packages,
        string registryUrl,
        string installedAt,
        bool force,
        CancellationToken cancellationToken)
    {
        var state = new PlanState(lockFile);
        var planned = new List<PlannedCli>();

        foreach (var check in prechecks)
        {
            if (check.Action == PlanAction.Unchanged)
            {
                planned.Add(new PlannedCli(check.Cli, check.Mode, InstallAction.Unchanged, [], []));
                continue;
            }

            var warnings = new List<InstallerIssue>();
            var package = packages[check.Cli];
            if (check.Action == PlanAction.Switch)
            {
                var error = await PlanRemoveOldModeAsync(repo, state, skill, check.Existing!, warnings, cancellationToken).ConfigureAwait(false);
                if (error is not null)
                {
                    return Failed(lockFile, error);
                }
            }

            IReadOnlyList<string> files;
            Installation installation;
            if (check.Action == PlanAction.Update && check.Mode == InstallMode.Native)
            {
                var (updated, record, error) = await PlanNativeUpdateAsync(
                    repo, state, skill, check, package, force, warnings, records => NewInstallation(check, version, package, registryUrl, installedAt, records, null), cancellationToken).ConfigureAwait(false);
                if (error is not null)
                {
                    return Failed(lockFile, error);
                }

                files = updated;
                installation = record!;
            }
            else if (check.Mode == InstallMode.Native)
            {
                var (written, records, error) = await PlanNativeAsync(repo, state, skill, check, package, force, warnings, cancellationToken).ConfigureAwait(false);
                if (error is not null)
                {
                    return Failed(lockFile, error);
                }

                files = check.Action == PlanAction.Repair ? written : records.Select(r => r.Path).ToList();
                installation = check.Action == PlanAction.Repair
                    ? check.Existing!
                    : NewInstallation(check, version, package, registryUrl, installedAt, records, null);
            }
            else
            {
                var (block, error) = await PlanAgentsMdAsync(repo, state, skill, check, package, force, warnings, cancellationToken).ConfigureAwait(false);
                if (error is not null)
                {
                    return Failed(lockFile, error);
                }

                files = [ManagedScope.AgentsMdFile];
                installation = check.Action == PlanAction.Repair
                    ? check.Existing! with { AgentsMdBlock = block }
                    : NewInstallation(check, version, package, registryUrl, installedAt, [], block);

                var scripts = package.Files.Keys.Where(p => ManagedScope.IsScript(check.Cli, skill, p)).Order(StringComparer.Ordinal).ToList();
                if (scripts.Count > 0)
                {
                    var folder = ManagedScope.SkillFolder(check.Cli, skill);
                    var names = string.Join("、", scripts.Select(s => s[folder.Length..]));
                    warnings.Add(new InstallerIssue(ErrorCodes.InstallAgentsMdOmitsScripts, $"備援方式不包含腳本（{names} 不會安裝）", null));
                }
            }

            var minCli = version.MinCliFor(check.Cli);
            if (minCli is not null)
            {
                warnings.Add(new InstallerIssue(ErrorCodes.InstallMinCli, $"{check.Cli.ToValue()} 需要 {minCli} 以上", null));
            }

            state.Lock = state.Lock.Upsert(skill, installation);
            var action = check.Action switch
            {
                PlanAction.Repair => InstallAction.Repaired,
                PlanAction.Switch => InstallAction.Switched,
                PlanAction.Update => InstallAction.Updated,
                _ => InstallAction.Installed,
            };
            planned.Add(new PlannedCli(check.Cli, check.Mode, action, files, warnings));
        }

        return new InstallPlan(await BuildChangesAsync(repo, state, cancellationToken).ConfigureAwait(false), state.FinalLock(), planned, null);
    }

    private static InstallPlan Failed(LockFile lockFile, InstallerIssue error) => new([], lockFile, [], error);

    private static Installation NewInstallation(CliPrecheck check, CatalogVersion version, PackageFiles package, string registryUrl, string installedAt, IReadOnlyList<InstalledFile> files, AgentsMdBlockRecord? block) =>
        new(check.Cli, check.Mode, version.Version, registryUrl, package.Package.Sha256, version.MinCliFor(check.Cli), installedAt, files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList(), block);

    private async Task<(IReadOnlyList<string> Written, IReadOnlyList<InstalledFile> Records, InstallerIssue? Error)> PlanNativeAsync(
        RepoLocation repo, PlanState state, string skill, CliPrecheck check, PackageFiles package, bool force, List<InstallerIssue> warnings, CancellationToken cancellationToken)
    {
        var folder = ManagedScope.SkillFolder(check.Cli, skill);
        var desired = package.Files.Where(f => f.Key.StartsWith(folder, StringComparison.Ordinal)).OrderBy(f => f.Key, StringComparer.Ordinal).ToList();
        var records = desired.Select(f => new InstalledFile(f.Key, Sha256Hex.Of(f.Value))).ToList();
        var written = new List<string>();
        var conflicts = new List<string>();
        var modified = new List<string>();
        var forced = new List<string>();

        foreach (var (path, content) in desired)
        {
            var linkError = CheckLinks(repo, state, path);
            if (linkError is not null)
            {
                return ([], [], linkError);
            }

            if (state.Writes.TryGetValue(path, out var pending))
            {
                // 同一個交易中另一個共用 CLI 已經要寫這個檔案
                if (!pending.AsSpan().SequenceEqual(content))
                {
                    return ([], [], new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"codex 與 antigravity 套件中 {path} 的內容不同").WithFiles([path]));
                }

                written.Add(path);
                continue;
            }

            var actual = await fileSystem.ReadAllBytesAsync(Full(repo, path), cancellationToken).ConfigureAwait(false);
            var desiredHash = Sha256Hex.Of(content);
            if (actual is null)
            {
                state.Write(repo, fileSystem, path, content);
                written.Add(path);
                continue;
            }

            var actualHash = Sha256Hex.Of(actual);
            var recorded = state.Lock.Find(skill)?.Installations.SelectMany(i => i.Files).FirstOrDefault(f => f.Path == path)?.Sha256;
            if (recorded is null)
            {
                // lock 檔沒有記錄的既有檔案（FR-006）
                conflicts.Add(path);
                if (force)
                {
                    forced.Add(path);
                    state.Write(repo, fileSystem, path, content);
                    written.Add(path);
                }

                continue;
            }

            if (recorded != desiredHash)
            {
                // QA R2：同一版本的套件內容與 lock 檔記錄的不同（例如 codex 已裝、加裝 antigravity 時兩個套件的共用檔不一致）。
                // 覆寫會讓 lock 檔中共用 CLI 的檔案記錄不同（違反不變條件），--force 也不繞過完整性檢查
                return ([], [], new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"套件中 {path} 的內容與已安裝的版本記錄不同", "不要安裝這個套件，並通知 Registry 管理者").WithFiles([path]));
            }

            if (actualHash != recorded)
            {
                modified.Add(path);
                if (force)
                {
                    forced.Add(path);
                    state.Write(repo, fileSystem, path, content);
                    written.Add(path);
                }

                continue;
            }

            // 到這裡：現有檔案＝lock 檔記錄＝套件內容，不需要寫入
        }

        if (!force && conflicts.Count > 0)
        {
            return ([], [], new InstallerIssue(
                ErrorCodes.InstallFileConflict,
                $"{conflicts.Count} 個檔案已存在且不是由 SkillHub 安裝：{string.Join("、", conflicts)}",
                "移走這些檔案，或加 --force 覆蓋").WithFiles(conflicts));
        }

        if (!force && modified.Count > 0)
        {
            return ([], [], new InstallerIssue(
                ErrorCodes.InstallFilesModified,
                $"{modified.Count} 個檔案在安裝後被修改：{string.Join("、", modified)}",
                "備份修改後加 --force").WithFiles(modified));
        }

        if (forced.Count > 0)
        {
            warnings.Add(new InstallerIssue(ErrorCodes.InstallForced, $"已用 --force 覆蓋 {forced.Count} 個檔案：{string.Join("、", forced)}", null).WithFiles(forced));
        }

        return (written, records, null);
    }

    private async Task<(AgentsMdBlockRecord? Block, InstallerIssue? Error)> PlanAgentsMdAsync(
        RepoLocation repo, PlanState state, string skill, CliPrecheck check, PackageFiles package, bool force, List<InstallerIssue> warnings, CancellationToken cancellationToken)
    {
        var linkError = CheckLinks(repo, state, ManagedScope.AgentsMdFile);
        if (linkError is not null)
        {
            return (null, linkError);
        }

        if (!package.Files.TryGetValue(ManagedScope.AgentsMdBlockPath(skill), out var blockBytes))
        {
            return (null, new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"套件缺少 {ManagedScope.AgentsMdBlockPath(skill)}"));
        }

        string blockText;
        try
        {
            blockText = new UTF8Encoding(false, true).GetString(blockBytes);
        }
        catch (DecoderFallbackException)
        {
            return (null, new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"{ManagedScope.AgentsMdBlockPath(skill)} 不是 UTF-8"));
        }

        var document = await state.AgentsMdAsync(repo, fileSystem, cancellationToken).ConfigureAwait(false);
        if (document.Error is not null)
        {
            return (null, new InstallerIssue(ErrorCodes.InstallAgentsMdInvalid, document.Error).WithFiles([ManagedScope.AgentsMdFile]));
        }

        var doc = document.Document!;
        var lookup = doc.Find(skill);
        if (lookup.Error is not null)
        {
            return (null, new InstallerIssue(ErrorCodes.InstallAgentsMdInvalid, lookup.Error).WithFiles([ManagedScope.AgentsMdFile]));
        }

        AgentsMdEdit edit;
        if (lookup.Block is not null)
        {
            var owned = check.Existing is { Mode: InstallMode.AgentsMd };
            if (!owned && !force)
            {
                return (null, new InstallerIssue(
                    ErrorCodes.InstallFileConflict,
                    $"AGENTS.md 已有 {skill} 的區塊，但不是由 SkillHub 安裝",
                    "移除該區塊，或加 --force 覆蓋").WithFiles([ManagedScope.AgentsMdFile]));
            }

            if (!owned || check.State?.Kind == InstallationStateKind.Modified)
            {
                warnings.Add(new InstallerIssue(ErrorCodes.InstallForced, $"已用 --force 覆蓋 AGENTS.md 中 {skill} 的區塊", null).WithFiles([ManagedScope.AgentsMdFile]));
            }

            edit = doc.Replace(lookup.Block, blockText, check.Existing?.AgentsMdBlock?.SeparatorAdded ?? false);
        }
        else
        {
            edit = doc.Add(blockText);
        }

        state.SetAgentsMd(edit.Content, createdNow: !doc.Exists);
        return (new AgentsMdBlockRecord(AgentsMdDocument.BlockHash(blockText), edit.SeparatorAdded), null);
    }

    /// <summary>--force 切換 codex 安裝方式：同一個交易移除舊方式的檔案或區塊（FR-005b）。</summary>
    private async Task<InstallerIssue?> PlanRemoveOldModeAsync(RepoLocation repo, PlanState state, string skill, Installation old, List<InstallerIssue> warnings, CancellationToken cancellationToken)
    {
        state.Lock = state.Lock.Remove(skill, old.Cli);
        if (old.Mode == InstallMode.AgentsMd)
        {
            var document = await state.AgentsMdAsync(repo, fileSystem, cancellationToken).ConfigureAwait(false);
            if (document.Error is not null)
            {
                return new InstallerIssue(ErrorCodes.InstallAgentsMdInvalid, document.Error).WithFiles([ManagedScope.AgentsMdFile]);
            }

            var lookup = document.Document!.Find(skill);
            if (lookup.Error is not null)
            {
                return new InstallerIssue(ErrorCodes.InstallAgentsMdInvalid, lookup.Error).WithFiles([ManagedScope.AgentsMdFile]);
            }

            if (lookup.Block is not null)
            {
                var edit = document.Document.Remove(lookup.Block, old.AgentsMdBlock?.SeparatorAdded ?? false);
                var deleteFile = edit.IsBlank && state.OriginalLock.AgentsMd?.CreatedBySkillHub == true && !state.Lock.HasAgentsMdInstallations;
                state.SetAgentsMd(deleteFile ? null : edit.Content, createdNow: false);
                warnings.Add(new InstallerIssue(ErrorCodes.InstallForced, $"已用 --force 移除 AGENTS.md 中 {skill} 的區塊", null).WithFiles([ManagedScope.AgentsMdFile]));
            }

            return null;
        }

        var removed = new List<string>();
        foreach (var file in old.Files)
        {
            if (state.Lock.RefCount(file.Path) == 0 && fileSystem.FileExists(Full(repo, file.Path)))
            {
                state.Deletes.Add(file.Path);
                removed.Add(file.Path);
            }
        }

        if (removed.Count > 0)
        {
            warnings.Add(new InstallerIssue(ErrorCodes.InstallForced, $"已用 --force 移除原生方式的 {removed.Count} 個檔案", null).WithFiles(removed));
        }

        return null;
    }

    /// <summary>寫入位置不可經過符號連結或 junction（research R7）→ SH-E003。</summary>
    private InstallerIssue? CheckLinks(RepoLocation repo, PlanState state, string path)
    {
        var segments = path.Split('/');
        for (var i = 1; i <= segments.Length; i++)
        {
            var partial = string.Join('/', segments[..i]);
            if (state.PlannedDirectories.Contains(partial))
            {
                continue;
            }

            if (fileSystem.IsLink(Full(repo, partial)))
            {
                return new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"寫入位置經過符號連結：{partial}", "移除連結後重新執行").WithFiles([partial]);
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<FileChange>> BuildChangesAsync(RepoLocation repo, PlanState state, CancellationToken cancellationToken)
    {
        var changes = new List<FileChange>();
        changes.AddRange(state.NewDirectories.OrderBy(d => d.Count(c => c == '/')).ThenBy(d => d, StringComparer.Ordinal).Select(FileChange.MakeDirectory));
        changes.AddRange(state.Writes.OrderBy(w => w.Key, StringComparer.Ordinal).Select(w => FileChange.Write(w.Key, w.Value)));
        changes.AddRange(state.Deletes.Order(StringComparer.Ordinal).Select(FileChange.Delete));

        // 刪除檔案後變空、且由 SkillHub 建立的資料夾（由深到淺）
        var createdDirectories = state.Lock.CreatedDirectories.ToHashSet(StringComparer.Ordinal);
        createdDirectories.UnionWith(state.NewDirectories);
        if (state.Deletes.Count > 0)
        {
            var removedEntries = state.Deletes.ToHashSet(StringComparer.Ordinal);
            foreach (var directory in createdDirectories.OrderByDescending(d => d.Count(c => c == '/')).ThenBy(d => d, StringComparer.Ordinal).ToList())
            {
                var full = Full(repo, directory);
                if (!fileSystem.DirectoryExists(full))
                {
                    continue;
                }

                // QA P11-1：同一個交易要寫入或建立在這個資料夾之下的項目（例如改名 scripts/old.ps1 → scripts/new.ps1）也算不空
                var prefix = directory + "/";
                var willHaveEntries = state.Writes.Keys.Any(w => w.StartsWith(prefix, StringComparison.Ordinal))
                    || state.NewDirectories.Any(d => d.StartsWith(prefix, StringComparison.Ordinal));
                var remaining = fileSystem.ListEntries(full).Where(name => !removedEntries.Contains(directory + "/" + name)).ToList();
                if (remaining.Count == 0 && !willHaveEntries)
                {
                    changes.Add(FileChange.RemoveDirectory(directory));
                    removedEntries.Add(directory);
                    createdDirectories.Remove(directory);
                }
            }
        }

        state.Lock = state.Lock.WithCreatedDirectories(createdDirectories);

        if (state.AgentsMdChanged)
        {
            changes.Add(state.AgentsMdContent is null ? FileChange.Delete(ManagedScope.AgentsMdFile) : FileChange.Write(ManagedScope.AgentsMdFile, state.AgentsMdContent));
        }

        var finalLock = state.FinalLock();
        if (finalLock.IsEmpty)
        {
            if (fileSystem.FileExists(Full(repo, ManagedScope.LockFileName)))
            {
                changes.Add(FileChange.Delete(ManagedScope.LockFileName));
            }
        }
        else
        {
            changes.Add(FileChange.Write(ManagedScope.LockFileName, LockFileWriter.Write(finalLock)));
        }

        await Task.CompletedTask.ConfigureAwait(false);
        return changes;
    }

    private static string ModeLabel(InstallMode mode) => mode == InstallMode.Native ? "原生方式" : "備援方式（agents-md）";

    internal static string Full(RepoLocation repo, string relative) =>
        Path.Combine(repo.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>一個交易規劃中的累積狀態。</summary>
    private sealed class PlanState(LockFile lockFile)
    {
        private (AgentsMdDocument? Document, string? Error)? _agentsMd;
        private bool _agentsMdCreatedNow;

        public LockFile OriginalLock { get; } = lockFile;

        public LockFile Lock { get; set; } = lockFile;

        public Dictionary<string, byte[]> Writes { get; } = new(StringComparer.Ordinal);

        public List<string> Deletes { get; } = [];

        public List<string> NewDirectories { get; } = [];

        public HashSet<string> PlannedDirectories { get; } = new(StringComparer.Ordinal);

        public bool AgentsMdChanged { get; private set; }

        public byte[]? AgentsMdContent { get; private set; }

        public void Write(RepoLocation repo, IProjectFileSystem fs, string path, byte[] content)
        {
            var segments = path.Split('/');
            for (var i = 1; i < segments.Length; i++)
            {
                var directory = string.Join('/', segments[..i]);
                if (PlannedDirectories.Contains(directory) || fs.DirectoryExists(Full(repo, directory)))
                {
                    continue;
                }

                PlannedDirectories.Add(directory);
                NewDirectories.Add(directory);
            }

            Writes[path] = content;
        }

        public async Task<(AgentsMdDocument? Document, string? Error)> AgentsMdAsync(RepoLocation repo, IProjectFileSystem fs, CancellationToken cancellationToken)
        {
            if (_agentsMd is null)
            {
                var bytes = AgentsMdChanged ? AgentsMdContent : await fs.ReadAllBytesAsync(Full(repo, ManagedScope.AgentsMdFile), cancellationToken).ConfigureAwait(false);
                _agentsMd = AgentsMdDocument.Parse(bytes);
            }

            return _agentsMd.Value;
        }

        public void SetAgentsMd(byte[]? content, bool createdNow)
        {
            AgentsMdChanged = true;
            AgentsMdContent = content;
            _agentsMdCreatedNow |= createdNow;
            _agentsMd = AgentsMdDocument.Parse(content);
        }

        public LockFile FinalLock()
        {
            if (!Lock.HasAgentsMdInstallations)
            {
                return Lock with { AgentsMd = null };
            }

            var created = Lock.AgentsMd?.CreatedBySkillHub ?? _agentsMdCreatedNow;
            return Lock with { AgentsMd = new AgentsMdState(created) };
        }
    }
}
