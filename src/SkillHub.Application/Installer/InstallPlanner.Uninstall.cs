using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Lock;

namespace SkillHub.Application.Installer;

/// <summary>
/// contracts/cli-installer.md uninstall 步驟 7–8（T055，FR-014、FR-015）：只刪 lock 檔記錄、而且沒有其他 Installation 參照的檔案；
/// <c>AGENTS.md</c> 只移除這個 Skill 的區塊與安裝時加入的分隔空行，SkillHub 建立且變空時刪檔；變空的 <c>createdDirectories</c> 由深到淺刪除；
/// lock 檔沒有任何 Skill 時刪除。只移除共用檔案的其中一個 CLI 時不改動磁碟，所以不檢查修改。
/// </summary>
public sealed partial class InstallPlanner
{
    /// <param name="installations">同一個交易要移除的 Installation（codex 原生＋antigravity 同時移除時為一組）。</param>
    public async Task<InstallPlan> PlanUninstallAsync(RepoLocation repo, LockFile lockFile, string skill, IReadOnlyList<Installation> installations, bool force, CancellationToken cancellationToken)
    {
        var state = new PlanState(lockFile);
        foreach (var installation in installations)
        {
            state.Lock = state.Lock.Remove(skill, installation.Cli);
        }

        var planned = new List<PlannedCli>();
        var modified = new List<string>();
        foreach (var installation in installations.OrderBy(i => i.Cli))
        {
            var warnings = new List<InstallerIssue>();
            var forced = new List<string>();
            var files = new List<string>();
            if (installation.Mode == InstallMode.Native)
            {
                foreach (var file in installation.Files)
                {
                    // 其他 Installation 仍參照（FR-005a），或同一個交易中已規劃刪除
                    if (state.Lock.RefCount(file.Path) > 0 || state.Deletes.Contains(file.Path))
                    {
                        continue;
                    }

                    var (deleted, error) = await PlanDeleteAsync(repo, state, file, force, modified, forced, cancellationToken).ConfigureAwait(false);
                    if (error is not null)
                    {
                        return Failed(lockFile, error);
                    }

                    if (deleted)
                    {
                        files.Add(file.Path);
                    }
                }
            }
            else
            {
                var error = await PlanRemoveBlockAsync(repo, state, skill, installation, force, modified, forced, cancellationToken).ConfigureAwait(false);
                if (error is not null)
                {
                    return Failed(lockFile, error);
                }

                if (state.AgentsMdChanged)
                {
                    files.Add(ManagedScope.AgentsMdFile);
                }
            }

            AddForcedWarning(warnings, forced);
            planned.Add(new PlannedCli(installation.Cli, installation.Mode, InstallAction.Removed, files.Order(StringComparer.Ordinal).ToList(), warnings));
        }

        if (!force && modified.Count > 0)
        {
            return Failed(lockFile, ModifiedError(modified));
        }

        return new InstallPlan(await BuildChangesAsync(repo, state, cancellationToken).ConfigureAwait(false), state.FinalLock(), planned, null);
    }

    private async Task<InstallerIssue?> PlanRemoveBlockAsync(
        RepoLocation repo, PlanState state, string skill, Installation installation, bool force, List<string> modified, List<string> forced, CancellationToken cancellationToken)
    {
        var linkError = CheckLinks(repo, state, ManagedScope.AgentsMdFile);
        if (linkError is not null)
        {
            return linkError;
        }

        // AGENTS.md 損毀 → SH-E016，--force 也不能繞過（research R17）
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

        if (lookup.Block is null)
        {
            // 區塊已不存在（Missing）：視為已移除
            return null;
        }

        if (lookup.Block.Sha256 != installation.AgentsMdBlock?.Sha256)
        {
            modified.Add(ManagedScope.AgentsMdFile);
            if (!force)
            {
                return null;
            }

            forced.Add(ManagedScope.AgentsMdFile);
        }

        var edit = document.Document.Remove(lookup.Block, installation.AgentsMdBlock?.SeparatorAdded ?? false);
        var deleteFile = edit.IsBlank && state.OriginalLock.AgentsMd?.CreatedBySkillHub == true && !state.Lock.HasAgentsMdInstallations;
        state.SetAgentsMd(deleteFile ? null : edit.Content, createdNow: false);
        return null;
    }
}
