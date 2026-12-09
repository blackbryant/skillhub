using System.Security.Cryptography;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry;

/// <summary>publish 的輸入。<see cref="Actor"/>：執行者（CI 的 <c>GITHUB_ACTOR</c>）。</summary>
public sealed record PublishRequest(string Tag, SecretsInput Secrets, string Actor, TimeSpan IndexLockTimeout);

public enum PublishStatus
{
    /// <summary>不是 Skill tag，略過（結束碼 0）。</summary>
    Skipped,
    Published,
    Failed,
}

/// <summary>失敗種類 → 結束碼（contracts/error-codes.md）：31 發佈失敗、32 index 衝突或排隊逾時、75 只有外部服務問題。</summary>
public enum PublishFailure
{
    None,
    Rejected,
    IndexConflict,
    ExternalUnavailable,
}

/// <summary>
/// 發佈結果（FR-021 發佈紀錄）。<see cref="CheckIssues"/>：步驟 5 重跑檢查的明細（SH-E325 底下的各項錯誤）。
/// <see cref="Record"/>：成功時的 release-record（含 tag、commit、執行者、sha256、警告）。
/// </summary>
public sealed record PublishResult(
    PublishStatus Status,
    PublishFailure Failure,
    string Tag,
    string? Commit,
    IReadOnlyList<RegistryIssue> Errors,
    IReadOnlyList<GateIssue> CheckIssues,
    IReadOnlyList<RegistryIssue> Warnings,
    ReleaseRecord? Record,
    IndexUpdateStatus? Index);

/// <summary>
/// contracts/registry-cli.md publish 步驟 1–9（research R4）：draft Release 當暫存區，全部上傳並驗證 sha256 後才公開並更新 index.json；
/// 公開前失敗刪除 draft，公開後 index 失敗改回 draft（補償，失敗 → SH-E329）。
/// </summary>
public sealed class PublishUseCase(
    IGitRepository git,
    GateUseCase gate,
    ISkillConverter converter,
    IReleaseStore releases,
    IIndexStore indexStore,
    TimeProvider time,
    string toolVersion,
    IReadOnlyList<string>? mainRefs = null)
{
    public const string ToolName = "skillhub-registry";

    private readonly IReadOnlyList<string> _mainRefs = mainRefs ?? MainBranch.DefaultRefs;

    public async Task<PublishResult> RunAsync(PublishRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 步驟 1：解析 tag
        if (SkillTag.TryParse(request.Tag) is not { } tag)
        {
            return new PublishResult(PublishStatus.Skipped, PublishFailure.None, request.Tag, null, [], [], [], null, null);
        }

        if (tag.HasBuild)
        {
            return Fail(request.Tag, null, ErrorCodes.TagHasBuildMetadata,
                $"版本 {tag.Version} 帶有建置資訊，Registry 不接受", "去掉 + 之後的建置資訊，以新的 tag 重新發佈");
        }

        var commit = await git.ResolveCommitAsync("refs/tags/" + request.Tag, cancellationToken).ConfigureAwait(false);

        // 步驟 2：以 name 找 Skill、版本一致
        var directories = await gate.FindSkillDirectoriesAsync(commit, tag.Name, cancellationToken).ConfigureAwait(false);
        if (directories.Count == 0)
        {
            return Fail(request.Tag, commit, ErrorCodes.TagSkillNotFound,
                $"找不到名稱為「{tag.Name}」的 Skill", "確認 tag 的名稱與 SKILL.md 的 name 相同");
        }

        var skillDirectory = directories[0];
        var version = await gate.ReadSkillVersionAsync(commit, skillDirectory, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(version, tag.Version.ToString(), StringComparison.Ordinal))
        {
            return Fail(request.Tag, commit, ErrorCodes.TagVersionMismatch,
                $"tag 版本 {tag.Version} 與 {skillDirectory}/SKILL.md 的版本 {version ?? "（讀不到）"} 不一致",
                "已推送的 Skill tag 不能刪除或移動；修正 SKILL.md 的版本後，以新的版本號打 tag");
        }

        // 步驟 3：tag 指向的 commit 必須在 main 上
        if (!await IsOnMainAsync(commit, cancellationToken).ConfigureAwait(false))
        {
            return Fail(request.Tag, commit, ErrorCodes.TagNotOnMain,
                $"tag 指向的 commit {commit[..Math.Min(7, commit.Length)]} 不在 main 上，只能發佈已審查的內容",
                "先把變更經 PR 合併到 main，再對 main 上的 commit 打 tag");
        }

        // 步驟 4：已有公開 Release → 拒絕；draft → 步驟 7 覆寫
        var existing = await releases.GetAsync(request.Tag, cancellationToken).ConfigureAwait(false);
        if (existing is { IsDraft: false })
        {
            return Fail(request.Tag, commit, ErrorCodes.AlreadyPublished,
                $"{request.Tag} 已發佈，不可覆蓋", "提高版本後以新的 tag 發佈");
        }

        // 步驟 5：重跑檢查 1–7（FR-012，含 FR-007a）
        var (check, snapshot) = await gate.RunFullAsync(commit, skillDirectory, request.Secrets, cancellationToken).ConfigureAwait(false);
        // --skip-secrets（只允許本機演練 --dry-run，由 CLI 把關）：機密檢查的 skipped 不算失敗，其他檢查照常
        var passed = check.Checks.All(c => c.Status == CheckStatus.Pass
            || (request.Secrets.Skipped && c.Check == GateCheck.Secrets && c.Status == CheckStatus.Skipped));
        if (!passed || snapshot.Validation.Skill is not { } metadata)
        {
            var issues = check.Checks.SelectMany(c => c.Issues).Where(i => i.Severity == Severity.Error).ToList();
            var skipped = check.Checks.Where(c => c.Status == CheckStatus.Skipped && !(request.Secrets.Skipped && c.Check == GateCheck.Secrets)).Select(c => c.Check.ToSchemaName()).ToList();
            var external = issues.Count > 0 && skipped.Count == 0 && issues.All(i => i.Code == ErrorCodes.ExternalServiceUnavailable);
            var detail = skipped.Count > 0 ? $"；略過的檢查：{string.Join("、", skipped)}" : "";
            return new PublishResult(PublishStatus.Failed, external ? PublishFailure.ExternalUnavailable : PublishFailure.Rejected, request.Tag, commit,
                [new RegistryIssue(ErrorCodes.PrePublishCheckFailed, $"發佈前檢查失敗：{issues.Count} 個錯誤{detail}", "修正後提高版本重新發佈；外部服務問題請重新執行 workflow")],
                issues, [], null, null);
        }

        // 步驟 6：轉換並打包
        var packaged = await PackageAsync(commit, skillDirectory, metadata, cancellationToken).ConfigureAwait(false);
        if (packaged.Error is { } packagingError)
        {
            return Fail(request.Tag, commit, ErrorCodes.PackagingFailed, packagingError, "查看轉換錯誤並修正後，提高版本重新發佈");
        }

        var record = new ReleaseRecord(
            metadata.Name, tag.Version, metadata.Description, metadata.Owner, metadata.Targets, metadata.MinCli,
            DeterministicJson.TruncateToSeconds(time.GetUtcNow()), new ReleaseSource(request.Tag, commit), request.Actor,
            packaged.Artifacts.Select(a => new ReleasePackage(a.Cli, a.FileName, a.Sha256, a.Content.Length)).ToList(),
            packaged.Warnings, ToolName, toolVersion);
        var warnings = packaged.Warnings.Select(w => new RegistryIssue(w.Code, w.Message, "照常發佈；警告已寫入 release-record.json")).ToList();

        // 步驟 7：draft Release，上傳並逐一下載驗證
        var uploadError = await UploadDraftAsync(record, packaged.Artifacts, cancellationToken).ConfigureAwait(false);
        if (uploadError is not null)
        {
            await TryDeleteDraftAsync(request.Tag, cancellationToken).ConfigureAwait(false);
            return Fail(request.Tag, commit, ErrorCodes.PackagingFailed, uploadError, "draft 已清除，請重新執行 workflow；再次發佈會覆寫 draft");
        }

        // 步驟 8：index 寫入區段
        IAsyncDisposable gateLock;
        try
        {
            gateLock = await indexStore.AcquireAsync(request.IndexLockTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (IndexLockTimeoutException ex)
        {
            return new PublishResult(PublishStatus.Failed, PublishFailure.IndexConflict, request.Tag, commit,
                [new RegistryIssue(ErrorCodes.IndexWriteConflict, $"index.json 排隊逾時：{ex.Message}", "Release 仍是 draft；請重新執行 workflow")],
                [], warnings, null, null);
        }

        await using (gateLock.ConfigureAwait(false))
        {
            return await PublishAndIndexAsync(request.Tag, commit, record, warnings, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<PublishResult> PublishAndIndexAsync(string tag, string commit, ReleaseRecord record, IReadOnlyList<RegistryIssue> warnings, CancellationToken cancellationToken)
    {
        try
        {
            await releases.PublishAsync(tag, cancellationToken).ConfigureAwait(false);
        }
        catch (RegistryStoreException ex)
        {
            await TryDeleteDraftAsync(tag, cancellationToken).ConfigureAwait(false);
            return Fail(tag, commit, ErrorCodes.PackagingFailed, $"無法公開 Release：{ex.Message}", "draft 已清除，請重新執行 workflow");
        }

        var mainCommit = await ResolveMainAsync(cancellationToken).ConfigureAwait(false);
        var update = new IndexUpdateUseCase(releases, indexStore,
            ct => mainCommit is null ? Task.FromResult<byte[]?>(null) : git.ReadFileAtAsync(mainCommit, DeprecationLedger.FilePath, ct), time);
        var result = await update.UpdateHoldingLockAsync(null, cancellationToken).ConfigureAwait(false);
        if (result.Status != IndexUpdateStatus.Failed)
        {
            return new PublishResult(PublishStatus.Published, PublishFailure.None, tag, commit, [], [], warnings, record, result.Status);
        }

        // 8.4 補償：改回 draft
        var errors = result.Errors.ToList();
        try
        {
            await releases.RevertToDraftAsync(tag, cancellationToken).ConfigureAwait(false);
        }
        catch (RegistryStoreException ex)
        {
            errors.Add(new RegistryIssue(ErrorCodes.CompensationFailed,
                $"補償失敗：{tag} 已公開但未寫入 index.json（{ex.Message}）",
                "請 Registry 管理者手動把這個 Release 改回 draft 後重新發佈"));
            return new PublishResult(PublishStatus.Failed, PublishFailure.Rejected, tag, commit, errors, [], warnings, record, result.Status);
        }

        var conflict = errors.All(e => e.Code == ErrorCodes.IndexWriteConflict);
        return new PublishResult(PublishStatus.Failed, conflict ? PublishFailure.IndexConflict : PublishFailure.Rejected,
            tag, commit, errors, [], warnings, record, result.Status);
    }

    private sealed record PackageArtifact(CliTarget Cli, string FileName, byte[] Content, string Sha256);

    private sealed record Packaged(IReadOnlyList<PackageArtifact> Artifacts, IReadOnlyList<ReleaseWarning> Warnings, string? Error);

    private async Task<Packaged> PackageAsync(string commit, string skillDirectory, SkillMetadata metadata, CancellationToken cancellationToken)
    {
        ConverterOutput output;
        try
        {
            output = await converter.ConvertAsync(commit, skillDirectory, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or GitCommandException)
        {
            return new Packaged([], [], $"轉換失敗：{ex.GetType().Name}");
        }

        if (output.Errors.Count > 0)
        {
            return new Packaged([], [], $"轉換失敗：{string.Join("；", output.Errors.Select(e => $"{e.Code} {e.Message}"))}");
        }

        var artifacts = new List<PackageArtifact>();
        foreach (var cli in metadata.Targets)
        {
            if (!output.Files.TryGetValue(cli, out var files) || files.Count == 0)
            {
                return new Packaged([], [], $"轉換結果缺少 {cli.ToValue()} 的檔案");
            }

            var zip = DeterministicZip.Create(files.Select(f => (f.Path, f.Content)));
            artifacts.Add(new PackageArtifact(cli, $"{metadata.Name}-{metadata.Version}-{cli.ToValue()}.zip", zip, Sha256(zip)));
        }

        var warnings = output.Warnings.Select(w => new ReleaseWarning(ErrorCodes.ConverterWarning, w.Message)).ToList();
        return new Packaged(artifacts.OrderBy(a => a.Cli.ToValue(), StringComparer.Ordinal).ToList(), warnings, null);
    }

    private async Task<string?> UploadDraftAsync(ReleaseRecord record, IReadOnlyList<PackageArtifact> artifacts, CancellationToken cancellationToken)
    {
        var assets = artifacts.Select(a => (a.FileName, a.Content)).Append((ReleaseRecord.FileName, ReleaseRecordSerializer.Serialize(record))).ToList();
        try
        {
            await releases.CreateOrResetDraftAsync(record.Tag, record.Source.Commit, record.Prerelease, cancellationToken).ConfigureAwait(false);
            foreach (var (name, content) in assets)
            {
                await releases.UploadAsync(record.Tag, name, content, cancellationToken).ConfigureAwait(false);
            }

            foreach (var (name, content) in assets)
            {
                var downloaded = await releases.DownloadAsync(record.Tag, name, cancellationToken).ConfigureAwait(false);
                if (downloaded is null || Sha256(downloaded) != Sha256(content))
                {
                    return $"套件 {name} 上傳後 sha256 不一致";
                }
            }
        }
        catch (RegistryStoreException ex)
        {
            return $"上傳失敗：{ex.Message}";
        }

        return null;
    }

    private async Task TryDeleteDraftAsync(string tag, CancellationToken cancellationToken)
    {
        try
        {
            await releases.DeleteDraftAsync(tag, cancellationToken).ConfigureAwait(false);
        }
        catch (RegistryStoreException)
        {
            // 清除失敗不影響下次：再次發佈會覆寫 draft（research R4、US2-AS5）
        }
    }

    private async Task<bool> IsOnMainAsync(string commit, CancellationToken cancellationToken)
    {
        var main = await ResolveMainAsync(cancellationToken).ConfigureAwait(false);
        return main is not null && await git.IsAncestorAsync(commit, main, cancellationToken).ConfigureAwait(false);
    }

    private Task<string?> ResolveMainAsync(CancellationToken cancellationToken) => MainBranch.ResolveAsync(git, _mainRefs, cancellationToken);

    private static PublishResult Fail(string tag, string? commit, string code, string message, string suggestion) =>
        new(PublishStatus.Failed, PublishFailure.Rejected, tag, commit, [new RegistryIssue(code, message, suggestion)], [], [], null, null);

    public static string Sha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}
