using SkillHub.Domain.Installer.Lock;

namespace SkillHub.Domain.Installer;

public enum InstallationStateKind
{
    Intact,
    Missing,
    Modified,
    Corrupt,
}

/// <summary>data-model §5：一個 Installation 與磁碟比對的結果。</summary>
public sealed record InstallationState(InstallationStateKind Kind, IReadOnlyList<string> ModifiedFiles, IReadOnlyList<string> MissingFiles, string? CorruptReason)
{
    public static InstallationState Intact { get; } = new(InstallationStateKind.Intact, [], [], null);
}

/// <summary>備援方式：AGENTS.md 中這個 Skill 區塊的現況。</summary>
public sealed record AgentsMdBlockStatus(bool FileExists, string? BlockSha256, string? CorruptReason);

/// <summary>data-model §5 的判斷規則。修改優先於缺少。</summary>
public static class InstallationStateEvaluator
{
    /// <param name="actualHashes">每個記錄檔案目前的 sha256；不存在為 null。</param>
    public static InstallationState EvaluateNative(Installation installation, IReadOnlyDictionary<string, string?> actualHashes)
    {
        var modified = new List<string>();
        var missing = new List<string>();
        foreach (var file in installation.Files)
        {
            var actual = actualHashes.TryGetValue(file.Path, out var h) ? h : null;
            if (actual is null)
            {
                missing.Add(file.Path);
            }
            else if (actual != file.Sha256)
            {
                modified.Add(file.Path);
            }
        }

        var kind = modified.Count > 0 ? InstallationStateKind.Modified : missing.Count > 0 ? InstallationStateKind.Missing : InstallationStateKind.Intact;
        return new InstallationState(kind, modified, missing, null);
    }

    public static InstallationState EvaluateAgentsMd(Installation installation, AgentsMdBlockStatus status)
    {
        if (status.CorruptReason is not null)
        {
            return new InstallationState(InstallationStateKind.Corrupt, [], [], status.CorruptReason);
        }

        if (!status.FileExists || status.BlockSha256 is null)
        {
            return new InstallationState(InstallationStateKind.Missing, [], [ManagedScope.AgentsMdFile], null);
        }

        return status.BlockSha256 == installation.AgentsMdBlock?.Sha256
            ? InstallationState.Intact
            : new InstallationState(InstallationStateKind.Modified, [ManagedScope.AgentsMdFile], [], null);
    }
}
