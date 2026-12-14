using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Domain.Installer.Lock;

/// <summary><c>skillhub.lock.json</c>（contracts/lock-file.md、data-model §3）。不可變；修改以 <c>with</c> 產生新物件。</summary>
public sealed record LockFile(
    string LockVersion,
    IReadOnlyList<string> CreatedDirectories,
    AgentsMdState? AgentsMd,
    IReadOnlyList<LockedSkill> Skills)
{
    public const string CurrentVersion = "1.0";

    public static LockFile Empty { get; } = new(CurrentVersion, [], null, []);

    public bool IsEmpty => Skills.Count == 0;

    public LockedSkill? Find(string skill) => Skills.FirstOrDefault(s => s.Name == skill);

    public Installation? Find(string skill, CliTarget cli) => Find(skill)?.Find(cli);

    /// <summary>新增或替換一筆 Installation（依名稱、CLI 排序）。</summary>
    public LockFile Upsert(string skill, Installation installation)
    {
        var existing = Find(skill);
        var installations = (existing?.Installations ?? []).Where(i => i.Cli != installation.Cli).Append(installation).OrderBy(i => i.Cli).ToList();
        var skills = Skills.Where(s => s.Name != skill).Append(new LockedSkill(skill, installations)).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        return this with { Skills = skills };
    }

    /// <summary>移除一筆 Installation；Skill 沒有任何 Installation 時一併移除。</summary>
    public LockFile Remove(string skill, CliTarget cli)
    {
        var skills = new List<LockedSkill>();
        foreach (var s in Skills)
        {
            if (s.Name != skill)
            {
                skills.Add(s);
                continue;
            }

            var rest = s.Installations.Where(i => i.Cli != cli).ToList();
            if (rest.Count > 0)
            {
                skills.Add(s with { Installations = rest });
            }
        }

        return this with { Skills = skills };
    }

    public LockFile WithCreatedDirectories(IEnumerable<string> directories) =>
        this with { CreatedDirectories = directories.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList() };

    /// <summary>所有 Installation 中列出 <paramref name="path"/> 的數量（FR-005a 參照計數）。</summary>
    public int RefCount(string path) =>
        Skills.SelectMany(s => s.Installations).Count(i => i.Files.Any(f => f.Path == path));

    public bool HasAgentsMdInstallations => Skills.SelectMany(s => s.Installations).Any(i => i.Mode == InstallMode.AgentsMd);
}

public sealed record AgentsMdState(bool CreatedBySkillHub);

public sealed record LockedSkill(string Name, IReadOnlyList<Installation> Installations)
{
    public Installation? Find(CliTarget cli) => Installations.FirstOrDefault(i => i.Cli == cli);
}

public sealed record InstalledFile(string Path, string Sha256);

public sealed record AgentsMdBlockRecord(string Sha256, bool SeparatorAdded);

/// <summary>一個 CLI 的安裝紀錄。<see cref="InstalledAt"/> 保留原文（ISO 8601 含時區，到秒）。</summary>
public sealed record Installation(
    CliTarget Cli,
    InstallMode Mode,
    SemVersion Version,
    string Registry,
    string PackageSha256,
    string? MinCli,
    string InstalledAt,
    IReadOnlyList<InstalledFile> Files,
    AgentsMdBlockRecord? AgentsMdBlock);
