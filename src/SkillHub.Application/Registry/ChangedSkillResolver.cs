namespace SkillHub.Application.Registry;

/// <summary>受影響的 Skill（data-model ChangedSkill）。路徑相對 repo 根目錄、<c>/</c> 分隔。</summary>
public sealed record ChangedSkill(string SkillDirectory, SkillChange Change, IReadOnlyList<string> ChangedFiles)
{
    public string SkillFile => SkillDirectory + "/" + SkillFileName;

    public const string SkillFileName = "SKILL.md";
}

/// <summary>變更清單歸屬結果。</summary>
public sealed record ResolvedChanges(
    IReadOnlyList<ChangedSkill> Skills,
    IReadOnlyList<string> ProtectedFiles,
    IReadOnlySet<string> ChangedPaths);

/// <summary>
/// research R11：每個變更路徑往上找最近一個含 <c>SKILL.md</c> 的 <c>skills/</c> 下資料夾（先找 head，head 沒有再找 base＝被刪除）。
/// 改名在 git diff 已拆成刪除＋新增，所以舊資料夾是 Deleted、新資料夾是 Added。
/// </summary>
public static class ChangedSkillResolver
{
    public const string SkillsRoot = "skills";

    /// <summary>
    /// FR-005a 保護檔（contracts/ci-workflows.md §6 安全負責人規則）。
    /// 結尾 <c>/</c> 表示整個資料夾；<c>skillhub-exceptions.yml</c> 在 skills/ 下任何位置。
    /// </summary>
    public static IReadOnlyList<string> ProtectedPatterns { get; } =
    [
        ".gitleaks.toml",
        ".gitleaksignore",
        "registry/policy/",
        "registry/deprecations.json",
        ".github/workflows/",
        ".github/rulesets/",
        "CODEOWNERS",
        "skills/**/skillhub-exceptions.yml",
    ];

    public static bool IsProtected(string path)
    {
        if (path.StartsWith(SkillsRoot + "/", StringComparison.Ordinal) && path.EndsWith("/skillhub-exceptions.yml", StringComparison.Ordinal))
        {
            return true;
        }

        return ProtectedPatterns.Any(p => p.EndsWith('/') ? path.StartsWith(p, StringComparison.Ordinal) : string.Equals(path, p, StringComparison.Ordinal));
    }

    /// <param name="headFiles">head 中 <c>skills/</c> 下的所有檔案。</param>
    /// <param name="baseFiles">base（merge-base）中 <c>skills/</c> 下的所有檔案。</param>
    public static ResolvedChanges Resolve(IReadOnlyList<RepoChange> changes, IEnumerable<string> headFiles, IEnumerable<string> baseFiles)
    {
        var head = new HashSet<string>(headFiles, StringComparer.Ordinal);
        var @base = new HashSet<string>(baseFiles, StringComparer.Ordinal);
        var byDirectory = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var protectedFiles = new SortedSet<string>(StringComparer.Ordinal);
        var changed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            var path = change.Path.Replace('\\', '/');
            changed.Add(path);
            if (IsProtected(path))
            {
                protectedFiles.Add(path);
            }

            var directory = FindSkillDirectory(path, head) ?? FindSkillDirectory(path, @base);
            if (directory is null)
            {
                continue;
            }

            if (!byDirectory.TryGetValue(directory, out var list))
            {
                byDirectory[directory] = list = [];
            }

            list.Add(path);
        }

        var skills = new List<ChangedSkill>();
        foreach (var (directory, files) in byDirectory)
        {
            var skillFile = directory + "/" + ChangedSkill.SkillFileName;
            var inHead = head.Contains(skillFile);
            var inBase = @base.Contains(skillFile);
            var change = inHead ? (inBase ? SkillChange.Modified : SkillChange.Added) : SkillChange.Deleted;
            files.Sort(StringComparer.Ordinal);
            skills.Add(new ChangedSkill(directory, change, files));
        }

        return new ResolvedChanges(skills, protectedFiles.ToList(), changed);
    }

    /// <summary><paramref name="path"/> 往上（含所在資料夾）第一個含 SKILL.md 的 skills/ 下資料夾；沒有就回傳 null。</summary>
    public static string? FindSkillDirectory(string path, IReadOnlySet<string> files)
    {
        if (!path.StartsWith(SkillsRoot + "/", StringComparison.Ordinal))
        {
            return null;
        }

        var index = path.LastIndexOf('/');
        while (index > SkillsRoot.Length)
        {
            var directory = path[..index];
            if (files.Contains(directory + "/" + ChangedSkill.SkillFileName))
            {
                return directory;
            }

            index = directory.LastIndexOf('/');
        }

        return null;
    }
}
