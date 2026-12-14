using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;

namespace SkillHub.Application.Installer;

/// <summary>
/// contracts/cli-installer.md update 步驟 10（T054）：版本改變時的規劃。寫入新版本的檔案，刪除新版本沒有的舊檔（FR-013）；
/// 共用檔案以參照計數保護（FR-005a）；被修改的檔案依 FR-014 停止，<c>--force</c> 才覆寫或刪除並列在 SH-W010。
/// </summary>
public sealed partial class InstallPlanner
{
    /// <summary>update 的修改檢查（data-model §5）：<c>Modified</c> → SH-E011（<c>--force</c> 才繼續）；<c>Corrupt</c> → SH-E016（<c>--force</c> 不能繞過）。</summary>
    public async Task<CliPrecheck> PrecheckUpdateAsync(RepoLocation repo, string skill, Installation existing, bool force, CancellationToken cancellationToken)
    {
        var state = await EvaluateAsync(repo, skill, existing, cancellationToken).ConfigureAwait(false);
        return state.Kind switch
        {
            InstallationStateKind.Modified when !force => Fail(new InstallerIssue(
                ErrorCodes.InstallFilesModified,
                $"{state.ModifiedFiles.Count} 個檔案在安裝後被修改：{string.Join("、", state.ModifiedFiles)}",
                "備份修改後加 --force").WithFiles(state.ModifiedFiles)),
            InstallationStateKind.Corrupt => Fail(new InstallerIssue(ErrorCodes.InstallAgentsMdInvalid, state.CorruptReason ?? "AGENTS.md 區塊損毀").WithFiles([ManagedScope.AgentsMdFile])),
            _ => new CliPrecheck(existing.Cli, existing.Mode, PlanAction.Update, existing, state, null),
        };

        CliPrecheck Fail(InstallerIssue error) => new(existing.Cli, existing.Mode, PlanAction.Unchanged, existing, state, error);
    }

    /// <returns>結果的 <c>files</c>（新版本的檔案＋刪除的舊檔）與新的 Installation。</returns>
    private async Task<(IReadOnlyList<string> Files, Installation? Installation, InstallerIssue? Error)> PlanNativeUpdateAsync(
        RepoLocation repo,
        PlanState state,
        string skill,
        CliPrecheck check,
        PackageFiles package,
        bool force,
        List<InstallerIssue> warnings,
        Func<IReadOnlyList<InstalledFile>, Installation> newInstallation,
        CancellationToken cancellationToken)
    {
        var folder = ManagedScope.SkillFolder(check.Cli, skill);
        var desired = package.Files.Where(f => f.Key.StartsWith(folder, StringComparison.Ordinal)).OrderBy(f => f.Key, StringComparer.Ordinal).ToList();
        var records = desired.Select(f => new InstalledFile(f.Key, Sha256Hex.Of(f.Value))).ToList();
        var conflicts = new List<string>();
        var modified = new List<string>();
        var forced = new List<string>();

        // 1. 新版本的檔案：比對的是操作前 lock 檔的記錄（成對更新時另一個 CLI 已在 state 中換成新記錄）
        var recordedBefore = (state.OriginalLock.Find(skill)?.Installations ?? []).SelectMany(i => i.Files)
            .GroupBy(f => f.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Sha256, StringComparer.Ordinal);
        foreach (var (path, content) in desired)
        {
            var linkError = CheckLinks(repo, state, path);
            if (linkError is not null)
            {
                return ([], null, linkError);
            }

            if (state.Writes.TryGetValue(path, out var pending))
            {
                if (!pending.AsSpan().SequenceEqual(content))
                {
                    return ([], null, new InstallerIssue(ErrorCodes.InstallIntegrityFailed, $"codex 與 antigravity 套件中 {path} 的內容不同").WithFiles([path]));
                }

                continue;
            }

            var actual = await fileSystem.ReadAllBytesAsync(Full(repo, path), cancellationToken).ConfigureAwait(false);
            if (actual is null)
            {
                state.Write(repo, fileSystem, path, content);
                continue;
            }

            var actualHash = Sha256Hex.Of(actual);
            if (!recordedBefore.TryGetValue(path, out var recorded))
            {
                // 新版本要寫的位置已有 lock 檔沒有記錄的檔案（FR-006）
                conflicts.Add(path);
            }
            else if (actualHash != recorded)
            {
                modified.Add(path);
            }
            else
            {
                if (actualHash != Sha256Hex.Of(content))
                {
                    state.Write(repo, fileSystem, path, content);
                }

                continue;
            }

            if (force)
            {
                forced.Add(path);
                state.Write(repo, fileSystem, path, content);
            }
        }

        // 2. 換上新記錄後，刪除新版本沒有、也沒有其他 Installation 參照的舊檔
        var installation = newInstallation(records);
        state.Lock = state.Lock.Upsert(skill, installation);
        var newPaths = records.Select(r => r.Path).ToHashSet(StringComparer.Ordinal);
        var removed = new List<string>();
        foreach (var old in check.Existing!.Files.Where(f => !newPaths.Contains(f.Path)))
        {
            if (state.Lock.RefCount(old.Path) > 0 || state.Deletes.Contains(old.Path))
            {
                continue;
            }

            var (deleted, error) = await PlanDeleteAsync(repo, state, old, force, modified, forced, cancellationToken).ConfigureAwait(false);
            if (error is not null)
            {
                return ([], null, error);
            }

            if (deleted)
            {
                removed.Add(old.Path);
            }
        }

        if (!force && conflicts.Count > 0)
        {
            return ([], null, new InstallerIssue(
                ErrorCodes.InstallFileConflict,
                $"{conflicts.Count} 個檔案已存在且不是由 SkillHub 安裝：{string.Join("、", conflicts)}",
                "移走這些檔案，或加 --force 覆蓋").WithFiles(conflicts));
        }

        if (!force && modified.Count > 0)
        {
            return ([], null, ModifiedError(modified));
        }

        AddForcedWarning(warnings, forced);
        return (records.Select(r => r.Path).Concat(removed).Order(StringComparer.Ordinal).ToList(), installation, null);
    }

    /// <summary>
    /// 規劃刪除一個記錄的檔案：不存在＝已刪除；內容與記錄不同 → 加入 <paramref name="modified"/>，<c>--force</c> 時仍刪除並加入 <paramref name="forced"/>。
    /// 經過符號連結的位置 → SH-E003（不可刪到 repo 外）。
    /// </summary>
    private async Task<(bool Deleted, InstallerIssue? Error)> PlanDeleteAsync(
        RepoLocation repo, PlanState state, InstalledFile file, bool force, List<string> modified, List<string> forced, CancellationToken cancellationToken)
    {
        var linkError = CheckLinks(repo, state, file.Path);
        if (linkError is not null)
        {
            return (false, linkError);
        }

        var actual = await fileSystem.ReadAllBytesAsync(Full(repo, file.Path), cancellationToken).ConfigureAwait(false);
        if (actual is null)
        {
            return (false, null);
        }

        if (Sha256Hex.Of(actual) != file.Sha256)
        {
            modified.Add(file.Path);
            if (!force)
            {
                return (false, null);
            }

            forced.Add(file.Path);
        }

        state.Deletes.Add(file.Path);
        return (true, null);
    }

    private static InstallerIssue ModifiedError(IReadOnlyList<string> modified) => new InstallerIssue(
        ErrorCodes.InstallFilesModified,
        $"{modified.Count} 個檔案在安裝後被修改：{string.Join("、", modified)}",
        "備份修改後加 --force").WithFiles(modified.Order(StringComparer.Ordinal).ToList());

    private static void AddForcedWarning(List<InstallerIssue> warnings, List<string> forced)
    {
        if (forced.Count > 0)
        {
            var files = forced.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            warnings.Add(new InstallerIssue(ErrorCodes.InstallForced, $"已用 --force 覆蓋或刪除 {files.Count} 個檔案：{string.Join("、", files)}", null).WithFiles(files));
        }
    }
}
