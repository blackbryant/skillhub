using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Index;

namespace SkillHub.Application.Registry;

/// <summary>publish／index 的一筆錯誤或警告（不屬於某個檔案的流程層級訊息）。訊息不含 Token。</summary>
public sealed record RegistryIssue(string Code, string Message, string Suggestion);

public enum IndexUpdateStatus
{
    Written,
    Unchanged,
    Failed,
}

/// <summary>index 更新結果。<see cref="Index"/>：本次產生（或與現有相同）的內容；失敗時可能為 null。</summary>
public sealed record IndexUpdateResult(IndexUpdateStatus Status, RegistryIndex? Index, IReadOnlyList<RegistryIssue> Errors)
{
    public static IndexUpdateResult Fail(string code, string message, string suggestion) =>
        new(IndexUpdateStatus.Failed, null, [new RegistryIssue(code, message, suggestion)]);
}

/// <summary>
/// 重新產生 index.json（contracts/registry-cli.md index、publish 步驟 8.2–8.3；data-model IndexStore）：
/// 取鎖（逾時 → SH-E327）→ 讀來源（公開 Release 的 record、main 上的下架紀錄）→ Build → 不變條件（SH-E328，不寫入）
/// → 與現有內容相同就結束 → WriteAsync；Conflict 從讀來源重試，共 3 次 → SH-E327。
/// </summary>
public sealed class IndexUpdateUseCase(IReleaseStore releases, IIndexStore store, Func<CancellationToken, Task<byte[]?>> readDeprecations, TimeProvider time)
{
    public const int MaxAttempts = 3;

    private const string RetrySuggestion = "這次動作沒有生效，請重新執行";

    /// <summary>取得寫入鎖後更新（<c>index</c> 指令）。</summary>
    public async Task<IndexUpdateResult> RunAsync(DateOnly? asOf, TimeSpan lockTimeout, CancellationToken cancellationToken)
    {
        IAsyncDisposable gate;
        try
        {
            gate = await store.AcquireAsync(lockTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (IndexLockTimeoutException ex)
        {
            return IndexUpdateResult.Fail(ErrorCodes.IndexWriteConflict, $"index.json 排隊逾時：{ex.Message}", RetrySuggestion);
        }

        await using (gate.ConfigureAwait(false))
        {
            return await UpdateHoldingLockAsync(asOf, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>呼叫端已持有寫入鎖（publish 的 index 區段）。</summary>
    public async Task<IndexUpdateResult> UpdateHoldingLockAsync(DateOnly? asOf, CancellationToken cancellationToken)
    {
        var day = asOf ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            IndexSnapshot current;
            RegistryIndex index;
            try
            {
                current = await store.ReadAsync(cancellationToken).ConfigureAwait(false);
                var built = await BuildAsync(day, cancellationToken).ConfigureAwait(false);
                if (built.Error is { } invalid)
                {
                    return invalid;
                }

                index = built.Index!;
            }
            catch (RegistryStoreException ex)
            {
                return IndexUpdateResult.Fail(ErrorCodes.IndexWriteConflict, $"讀取 Registry 失敗：{ex.Message}", RetrySuggestion);
            }

            var content = IndexSerializer.Serialize(index);
            if (current.Content is not null && current.Content.AsSpan().SequenceEqual(content))
            {
                return new IndexUpdateResult(IndexUpdateStatus.Unchanged, index, []);
            }

            try
            {
                if (await store.WriteAsync(content, current.VersionToken, cancellationToken).ConfigureAwait(false) == IndexWriteOutcome.Written)
                {
                    return new IndexUpdateResult(IndexUpdateStatus.Written, index, []);
                }
            }
            catch (RegistryStoreException ex)
            {
                return IndexUpdateResult.Fail(ErrorCodes.IndexWriteConflict, $"寫入 index.json 失敗：{ex.Message}", RetrySuggestion);
            }
        }

        return IndexUpdateResult.Fail(ErrorCodes.IndexWriteConflict, $"index.json 寫入衝突，重試 {MaxAttempts} 次仍失敗", RetrySuggestion);
    }

    private async Task<(RegistryIndex? Index, IndexUpdateResult? Error)> BuildAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var records = new List<ReleaseRecord>();
        foreach (var content in await releases.ReadPublishedRecordsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (ReleaseRecordSerializer.Parse(content, out var error) is not { } record)
            {
                return (null, Invalid($"release-record.json 無法讀取：{error}"));
            }

            records.Add(record);
        }

        var ledger = DeprecationLedger.Parse(await readDeprecations(cancellationToken).ConfigureAwait(false), out var ledgerIssues);
        if (ledger is null)
        {
            return (null, Invalid($"{DeprecationLedger.FilePath} 格式錯誤：{ledgerIssues[0].Message}"));
        }

        var duplicate = records.GroupBy(r => r.Tag, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            return (null, Invalid($"同一個版本有兩份發佈紀錄：{duplicate.Key}"));
        }

        var index = IndexBuilder.Build(records, ledger, asOf, releases.PackageUrlBase);
        var violations = IndexInvariants.Check(index);
        return violations.Count > 0
            ? (null, Invalid($"產生的 index.json 不合法：{string.Join("；", violations)}"))
            : (index, null);
    }

    private static IndexUpdateResult Invalid(string message) =>
        IndexUpdateResult.Fail(ErrorCodes.IndexInvalid, message, "index.json 沒有變更；請 Registry 管理者檢查發佈紀錄與下架紀錄");
}
