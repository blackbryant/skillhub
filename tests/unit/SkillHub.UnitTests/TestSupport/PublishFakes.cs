using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>記憶體中的 Release 存放處；可注入失敗。記錄每次呼叫。</summary>
public sealed class MemoryReleaseStore : IReleaseStore
{
    public sealed class Release
    {
        public bool Draft { get; set; } = true;

        public bool Prerelease { get; set; }

        public Dictionary<string, byte[]> Assets { get; } = new(StringComparer.Ordinal);
    }

    public Dictionary<string, Release> Releases { get; } = new(StringComparer.Ordinal);

    public List<string> Calls { get; } = [];

    public string PackageUrlBase => IndexSamples.UrlBase;

    public bool FailUpload { get; set; }

    public bool CorruptDownload { get; set; }

    public bool FailDeleteDraft { get; set; }

    public bool FailRevert { get; set; }

    public bool FailPublish { get; set; }

    /// <summary>加入一個已公開的 Release（含 release-record.json）。</summary>
    public MemoryReleaseStore WithPublished(ReleaseRecord record)
    {
        var release = new Release { Draft = false, Prerelease = record.Prerelease };
        release.Assets[ReleaseRecord.FileName] = ReleaseRecordSerializer.Serialize(record);
        Releases[record.Tag] = release;
        return this;
    }

    public Task<StoredRelease?> GetAsync(string tag, CancellationToken cancellationToken) =>
        Task.FromResult(Releases.TryGetValue(tag, out var r) ? new StoredRelease(tag, r.Draft, r.Assets.Keys.Order(StringComparer.Ordinal).ToList()) : null);

    public Task<IReadOnlyList<byte[]>> ReadPublishedRecordsAsync(CancellationToken cancellationToken)
    {
        lock (Releases)
        {
            IReadOnlyList<byte[]> records = Releases
                .Where(p => !p.Value.Draft && p.Value.Assets.ContainsKey(ReleaseRecord.FileName))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Value.Assets[ReleaseRecord.FileName])
                .ToList();
            return Task.FromResult(records);
        }
    }

    public Task CreateOrResetDraftAsync(string tag, string commit, bool prerelease, CancellationToken cancellationToken)
    {
        Calls.Add("create " + tag);
        if (Releases.TryGetValue(tag, out var existing) && !existing.Draft)
        {
            throw new RegistryStoreException("已公開");
        }

        Releases[tag] = new Release { Prerelease = prerelease };
        return Task.CompletedTask;
    }

    public Task UploadAsync(string tag, string assetName, byte[] content, CancellationToken cancellationToken)
    {
        Calls.Add("upload " + assetName);
        if (FailUpload)
        {
            throw new RegistryStoreException("上傳失敗（測試注入）");
        }

        Releases[tag].Assets[assetName] = content;
        return Task.CompletedTask;
    }

    public Task<byte[]?> DownloadAsync(string tag, string assetName, CancellationToken cancellationToken)
    {
        if (!Releases.TryGetValue(tag, out var r) || !r.Assets.TryGetValue(assetName, out var content))
        {
            return Task.FromResult<byte[]?>(null);
        }

        return Task.FromResult<byte[]?>(CorruptDownload ? [.. content, 0] : content);
    }

    public Task PublishAsync(string tag, CancellationToken cancellationToken)
    {
        Calls.Add("publish " + tag);
        if (FailPublish)
        {
            throw new RegistryStoreException("公開失敗（測試注入）");
        }

        lock (Releases)
        {
            Releases[tag].Draft = false;
        }

        return Task.CompletedTask;
    }

    public Task RevertToDraftAsync(string tag, CancellationToken cancellationToken)
    {
        Calls.Add("revert " + tag);
        if (FailRevert)
        {
            throw new RegistryStoreException("改回 draft 失敗（測試注入）");
        }

        Releases[tag].Draft = true;
        return Task.CompletedTask;
    }

    public Task DeleteDraftAsync(string tag, CancellationToken cancellationToken)
    {
        Calls.Add("delete " + tag);
        if (FailDeleteDraft)
        {
            throw new RegistryStoreException("刪除失敗（測試注入）");
        }

        Releases.Remove(tag);
        return Task.CompletedTask;
    }
}

/// <summary>記憶體中的 index.json；版本標記＝寫入次數。可注入「讀取後被別人改掉」與鎖逾時。</summary>
public sealed class MemoryIndexStore : IIndexStore
{
    private int _version;

    public byte[]? Content { get; set; }

    public int Writes { get; private set; }

    /// <summary>接下來幾次 WriteAsync 之前先模擬別人寫入（造成 Conflict）。</summary>
    public int ConflictsToInject { get; set; }

    public bool LockTimesOut { get; set; }

    public bool FailWrite { get; set; }

    public Task<IndexSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Content is null ? IndexSnapshot.Missing : new IndexSnapshot(Content, _version.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    public Task<IndexWriteOutcome> WriteAsync(byte[] content, string? expectedToken, CancellationToken cancellationToken)
    {
        if (FailWrite)
        {
            throw new RegistryStoreException("寫入失敗（測試注入）");
        }

        if (ConflictsToInject > 0)
        {
            ConflictsToInject--;
            _version++;
            Content ??= [];
            return Task.FromResult(IndexWriteOutcome.Conflict);
        }

        var current = Content is null ? null : _version.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (current != expectedToken)
        {
            return Task.FromResult(IndexWriteOutcome.Conflict);
        }

        _version++;
        Content = content;
        Writes++;
        return Task.FromResult(IndexWriteOutcome.Written);
    }

    public Task<IAsyncDisposable> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        LockTimesOut ? throw new IndexLockTimeoutException(timeout) : Task.FromResult<IAsyncDisposable>(new Nothing());

    private sealed class Nothing : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>假轉換器：每個 target 產生固定檔案；可設定警告與錯誤。</summary>
public sealed class FakeConverter : ISkillConverter
{
    public List<ConverterMessage> Warnings { get; } = [];

    public List<ConverterMessage> Errors { get; } = [];

    public int Calls { get; private set; }

    public Task<ConverterOutput> ConvertAsync(string commit, string skillDirectory, CancellationToken cancellationToken)
    {
        Calls++;
        var files = new Dictionary<CliTarget, IReadOnlyList<ConvertedFile>>();
        foreach (var cli in new[] { CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity })
        {
            files[cli] = [new ConvertedFile($".{cli.ToValue()}/skills/x/SKILL.md", FakeGitRepository.Utf8($"{commit}:{skillDirectory}:{cli.ToValue()}"))];
        }

        return Task.FromResult(new ConverterOutput(files, Warnings, Errors));
    }
}

/// <summary>publish 用的 git：tag commit＝"head"，main＝"main"（內容同 head）；可設定 tag 不在 main 上。</summary>
public sealed class PublishGit(FakeGitRepository inner) : IGitRepository
{
    public bool OnMain { get; set; } = true;

    public HashSet<string> MissingRefs { get; } = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<RepoChange>> GetChangesAsync(string baseCommit, string headCommit, CancellationToken cancellationToken) =>
        inner.GetChangesAsync(baseCommit, headCommit, cancellationToken);

    public Task<string> MergeBaseAsync(string a, string b, CancellationToken cancellationToken) => inner.MergeBaseAsync(a, b, cancellationToken);

    public Task<bool> IsAncestorAsync(string ancestor, string descendant, CancellationToken cancellationToken) => Task.FromResult(OnMain);

    public Task<string> ResolveCommitAsync(string reference, CancellationToken cancellationToken) =>
        MissingRefs.Contains(reference) ? throw new GitCommandException("rev-parse", 128, "unknown ref")
        : Task.FromResult(reference.StartsWith("refs/tags/", StringComparison.Ordinal) ? "head" : "main");

    public Task<byte[]?> ReadFileAtAsync(string commit, string path, CancellationToken cancellationToken) =>
        inner.ReadFileAtAsync(commit == "main" ? "head" : commit, path, cancellationToken);

    public Task<IReadOnlyList<string>> ListFilesAtAsync(string commit, string directory, CancellationToken cancellationToken) =>
        inner.ListFilesAtAsync(commit == "main" ? "head" : commit, directory, cancellationToken);
}
