using SkillHub.Application.Ports;
using SkillHub.Application.Registry.Checks;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry;

/// <summary>gate 的輸入。<see cref="Published"/> 為 null＝沒有給 <c>--index</c>（視為尚無發佈）。</summary>
public sealed record GateRequest(string Base, string Head, SecretsInput Secrets, IPublishedVersionsSource? Published);

/// <summary>
/// PR 品質閘門（contracts/registry-cli.md gate）：每個受影響 Skill 依固定順序執行 8 項檢查，前一項失敗不跳過後面；
/// 不屬於任何 Skill 的結果放在 repository 區段。
/// </summary>
public sealed class GateUseCase(IGitRepository git, ISkillDocumentReader reader, IExceptionListReader exceptionReader, IPackageRegistry packageRegistry)
{
    public const string RepositoryFile = "(repository)";

    public async Task<GateReport> RunPullRequestAsync(GateRequest request, CancellationToken cancellationToken)
    {
        var head = await git.ResolveCommitAsync(request.Head, cancellationToken).ConfigureAwait(false);
        var baseCommit = await git.ResolveCommitAsync(request.Base, cancellationToken).ConfigureAwait(false);
        var mergeBase = await git.MergeBaseAsync(baseCommit, head, cancellationToken).ConfigureAwait(false);
        var changes = await git.GetChangesAsync(mergeBase, head, cancellationToken).ConfigureAwait(false);

        var headFiles = new GitCommitRepoFilesAdapter(git, head);
        var allHeadFiles = await git.ListFilesAtAsync(head, "", cancellationToken).ConfigureAwait(false);
        var headSkillFiles = allHeadFiles.Where(f => f.StartsWith(ChangedSkillResolver.SkillsRoot + "/", StringComparison.Ordinal)).ToList();
        var baseSkillFiles = await git.ListFilesAtAsync(mergeBase, ChangedSkillResolver.SkillsRoot, cancellationToken).ConfigureAwait(false);
        var resolved = ChangedSkillResolver.Resolve(changes, headSkillFiles, baseSkillFiles);

        var policy = await RegistryPolicyLoader.LoadAsync(headFiles, cancellationToken).ConfigureAwait(false);
        var deprecationsChanged = resolved.ChangedPaths.Contains(DeprecationLedger.FilePath);
        var published = await ReadPublishedAsync(request.Published, resolved.Skills.Count > 0 || deprecationsChanged, cancellationToken).ConfigureAwait(false);
        var fileSystem = new SnapshotFileSystem(allHeadFiles);
        var headSkillSet = new HashSet<string>(headSkillFiles, StringComparer.Ordinal);
        var allNames = await ReadAllNamesAsync(headFiles, headSkillFiles, cancellationToken).ConfigureAwait(false);
        var findings = Deduplicate(request.Secrets.Findings);
        var licenseCheck = new LicenseCheck(packageRegistry);

        var results = new List<SkillGateResult>();
        foreach (var changed in resolved.Skills)
        {
            if (changed.Change == SkillChange.Deleted)
            {
                results.Add(await DeletedAsync(changed, mergeBase, published, cancellationToken).ConfigureAwait(false));
                continue;
            }

            var files = await ReadSkillFilesAsync(headFiles, changed.SkillDirectory, headSkillFiles, headSkillSet, cancellationToken).ConfigureAwait(false);
            var skill = SkillSnapshot.Create(changed.SkillDirectory, files, reader, fileSystem);
            results.Add(await CheckSkillAsync(skill, changed.Change, policy, allNames, request.Secrets, findings, published, licenseCheck, cancellationToken).ConfigureAwait(false));
        }

        var affected = resolved.Skills.Where(s => s.Change != SkillChange.Deleted).Select(s => s.SkillDirectory + "/").ToList();
        var repositoryFindings = findings.Where(f =>
            !affected.Any(d => f.File.StartsWith(d, StringComparison.Ordinal))
            && (!f.File.StartsWith(ChangedSkillResolver.SkillsRoot + "/", StringComparison.Ordinal) || resolved.ChangedPaths.Contains(f.File)));

        var repository = new List<CheckResult> { SecretsCheck.Evaluate(request.Secrets, repositoryFindings, RepositoryFile) };
        if (resolved.ProtectedFiles.Count > 0)
        {
            repository.Add(CheckResult.From(GateCheck.ProtectedFiles, resolved.ProtectedFiles.Select(f => new GateIssue(
                ErrorCodes.ProtectedFileChanged, f, 0,
                $"本 PR 修改了安全負責人保護的檔案 {f}，需安全負責人核准",
                "請安全負責人審查並核准這個 PR"))));
        }

        if (deprecationsChanged)
        {
            repository.Add(await DeprecationsCheck.RunAsync(git, mergeBase, head, published, cancellationToken).ConfigureAwait(false));
        }

        return new GateReport(GateMode.Pr, baseCommit, head, results, repository);
    }

    /// <summary>
    /// publish 步驟 5（FR-012）：對 <paramref name="commit"/> 中整個 Skill 資料夾重跑檢查 1–7（含 FR-007a 核准團隊）。
    /// 政策檔、名稱唯一性都以同一個 commit 為準；機密報告只採用這個 Skill 資料夾內的命中。
    /// </summary>
    public async Task<(SkillGateResult Result, SkillSnapshot Snapshot)> RunFullAsync(string commit, string skillDirectory, SecretsInput secrets, CancellationToken cancellationToken)
    {
        var files = new GitCommitRepoFilesAdapter(git, commit);
        var allFiles = await git.ListFilesAtAsync(commit, "", cancellationToken).ConfigureAwait(false);
        var skillFiles = allFiles.Where(f => f.StartsWith(ChangedSkillResolver.SkillsRoot + "/", StringComparison.Ordinal)).ToList();
        var policy = await RegistryPolicyLoader.LoadAsync(files, cancellationToken).ConfigureAwait(false);
        var allNames = await ReadAllNamesAsync(files, skillFiles, cancellationToken).ConfigureAwait(false);
        var content = await ReadSkillFilesAsync(files, skillDirectory, skillFiles, new HashSet<string>(skillFiles, StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);
        var skill = SkillSnapshot.Create(skillDirectory, content, reader, new SnapshotFileSystem(allFiles));
        var findings = Deduplicate(secrets.Findings);
        var (dangerous, used) = DangerousCommandCheck.Run(skill, policy, exceptionReader);
        var checks = new List<CheckResult>
        {
            EncodingCheck.Run(skill),
            FormatCheck.Run(skill),
            OwnerTeamCheck.Run(skill, policy),
            UniqueNameCheck.Run(skill, allNames),
            dangerous,
            await new LicenseCheck(packageRegistry).RunAsync(skill, policy, cancellationToken).ConfigureAwait(false),
            SecretsCheck.Run(skill.SkillDirectory, secrets, findings, skill.SkillFile),
        };

        return (new SkillGateResult(skill.SkillFile, skill.Name?.Value, SkillChange.Full, checks, used), skill);
    }

    /// <summary>某個 commit 中 Skill 的 <c>version</c> 值（publish 步驟 2）；讀不到時為 null。</summary>
    public async Task<string?> ReadSkillVersionAsync(string commit, string skillDirectory, CancellationToken cancellationToken)
    {
        var content = await git.ReadFileAtAsync(commit, skillDirectory + "/" + ChangedSkill.SkillFileName, cancellationToken).ConfigureAwait(false);
        return content is not null
            && reader.Read(content).Document?.Root is { Kind: FieldKind.Mapping } root
            && root.Entries.FirstOrDefault(e => e.Key == "version")?.Value is { Kind: FieldKind.Scalar, Scalar: { } version }
            ? version
            : null;
    }

    /// <summary>某個 commit 中 <c>name</c> 等於 <paramref name="name"/> 的 Skill 資料夾（以 SKILL.md 的 name 比對，不以資料夾名稱，FR-011）。</summary>
    public async Task<IReadOnlyList<string>> FindSkillDirectoriesAsync(string commit, string name, CancellationToken cancellationToken)
    {
        var files = new GitCommitRepoFilesAdapter(git, commit);
        var skillFiles = await git.ListFilesAtAsync(commit, ChangedSkillResolver.SkillsRoot, cancellationToken).ConfigureAwait(false);
        var named = await ReadAllNamesAsync(files, skillFiles, cancellationToken).ConfigureAwait(false);
        return named
            .Where(n => string.Equals(n.Name, name, StringComparison.Ordinal))
            .Select(n => n.SkillFile[..^(ChangedSkill.SkillFileName.Length + 1)])
            .ToList();
    }

    private async Task<SkillGateResult> CheckSkillAsync(
        SkillSnapshot skill,
        SkillChange change,
        RegistryPolicy policy,
        IReadOnlyList<NamedSkill> allNames,
        SecretsInput secrets,
        IReadOnlyList<SecretFinding> findings,
        PublishedVersionsResult published,
        LicenseCheck licenseCheck,
        CancellationToken cancellationToken)
    {
        var (dangerous, used) = DangerousCommandCheck.Run(skill, policy, exceptionReader);
        var checks = new List<CheckResult>
        {
            EncodingCheck.Run(skill),
            FormatCheck.Run(skill),
            OwnerTeamCheck.Run(skill, policy),
            UniqueNameCheck.Run(skill, allNames),
            dangerous,
            await licenseCheck.RunAsync(skill, policy, cancellationToken).ConfigureAwait(false),
            SecretsCheck.Run(skill.SkillDirectory, secrets, findings, skill.SkillFile),
            SourceDeletionCheck.Run(skill.SkillFile, change, skill.Name, skill.Version, published),
        };

        return new SkillGateResult(skill.SkillFile, skill.Name?.Value, change, checks, used);
    }

    private async Task<SkillGateResult> DeletedAsync(ChangedSkill changed, string baseCommit, PublishedVersionsResult published, CancellationToken cancellationToken)
    {
        var content = await git.ReadFileAtAsync(baseCommit, changed.SkillFile, cancellationToken).ConfigureAwait(false);
        FieldValue? name = null;
        if (content is not null && reader.Read(content).Document?.Root is { Kind: FieldKind.Mapping } root
            && root.Entries.FirstOrDefault(e => e.Key == "name")?.Value is { Kind: FieldKind.Scalar, Scalar: { } value } node)
        {
            name = new FieldValue(value, node.Line);
        }

        var check = SourceDeletionCheck.Run(changed.SkillFile, SkillChange.Deleted, name, null, published);
        return new SkillGateResult(changed.SkillFile, name?.Value, SkillChange.Deleted, [check], []);
    }

    private static async Task<PublishedVersionsResult> ReadPublishedAsync(IPublishedVersionsSource? source, bool needed, CancellationToken cancellationToken) =>
        source is null || !needed
            ? PublishedVersionsResult.Available.None
            : await source.ReadAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>skills/ 下所有 SKILL.md 的名稱（FR-007）；讀不到 name 的略過。</summary>
    private async Task<IReadOnlyList<NamedSkill>> ReadAllNamesAsync(IRepoFiles files, IReadOnlyList<string> skillFiles, CancellationToken cancellationToken)
    {
        var result = new List<NamedSkill>();
        foreach (var path in skillFiles.Where(p => p.EndsWith("/" + ChangedSkill.SkillFileName, StringComparison.Ordinal)))
        {
            var content = await files.ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
            if (content is null)
            {
                continue;
            }

            var document = reader.Read(content).Document;
            if (document?.Root is { Kind: FieldKind.Mapping } root
                && root.Entries.FirstOrDefault(e => e.Key == "name")?.Value is { Kind: FieldKind.Scalar, Scalar: { } name } node)
            {
                result.Add(new NamedSkill(path, name, node.Line));
            }
        }

        return result;
    }

    /// <summary>Skill 資料夾內的檔案（巢狀在底下的其他 Skill 資料夾除外）。</summary>
    internal static async Task<IReadOnlyDictionary<string, byte[]>> ReadSkillFilesAsync(
        IRepoFiles files, string skillDirectory, IReadOnlyList<string> skillFiles, IReadOnlySet<string> skillFileSet, CancellationToken cancellationToken)
    {
        var result = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var path in skillFiles.Where(p => p.StartsWith(skillDirectory + "/", StringComparison.Ordinal)))
        {
            if (ChangedSkillResolver.FindSkillDirectory(path, skillFileSet) != skillDirectory)
            {
                continue;
            }

            var content = await files.ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
            if (content is not null)
            {
                result[path] = content;
            }
        }

        return result;
    }

    /// <summary>兩份報告的同一命中（檔案、行號、規則）只保留一次。</summary>
    internal static IReadOnlyList<SecretFinding> Deduplicate(IEnumerable<SecretFinding> findings) =>
        findings
            .Select(f => f with { File = f.File.Replace('\\', '/') })
            .Distinct()
            .OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line).ThenBy(f => f.RuleId, StringComparer.Ordinal)
            .ToList();

    /// <summary>Application 內讀 commit 檔案（Infrastructure 的 GitCommitRepoFiles 同樣邏輯；Application 不可參考 Infrastructure）。</summary>
    private sealed class GitCommitRepoFilesAdapter(IGitRepository repository, string commit) : IRepoFiles
    {
        public Task<IReadOnlyList<string>> ListFilesAsync(string directory, CancellationToken cancellationToken) =>
            repository.ListFilesAtAsync(commit, directory, cancellationToken);

        public Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken) =>
            repository.ReadFileAtAsync(commit, path, cancellationToken);
    }
}

/// <summary>結束碼判定（contracts/error-codes.md）：通過 0；只有 SH-E312 這一類失敗 75；其他失敗 30。</summary>
public static class GateVerdict
{
    public static bool OnlyExternalServiceFailures(GateReport report)
    {
        var errors = report.AllIssues.Where(i => i.Severity == Severity.Error).ToList();
        var anySkipped = report.Skills.SelectMany(s => s.Checks).Concat(report.Repository).Any(c => c.Status == CheckStatus.Skipped);
        return !report.Passed && !anySkipped && errors.Count > 0 && errors.All(i => i.Code == ErrorCodes.ExternalServiceUnavailable);
    }
}
