using System.Text.Json;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;

namespace SkillHub.Infrastructure.Registry;

/// <summary>
/// 本機演練與測試用的 Release 存放處（data-model：<c>&lt;store&gt;/releases/&lt;tag&gt;/</c>＋<c>release.json</c> 記錄 draft 狀態）。
/// </summary>
public sealed class FileReleaseStore : IReleaseStore
{
    /// <summary>沒有 <c>--github</c> 時的下載網址前綴（只用於本機演練；網址不可下載，但符合 index.schema.json 的格式）。</summary>
    public const string LocalUrlBase = "https://github.com/local/registry-store/releases/download/";

    private const string StateFile = "release.json";

    private readonly string _releases;

    public FileReleaseStore(string storeDirectory, string? packageUrlBase = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(storeDirectory);
        _releases = Path.Combine(Path.GetFullPath(storeDirectory), "releases");
        PackageUrlBase = packageUrlBase ?? LocalUrlBase;
    }

    public string PackageUrlBase { get; }

    public string ReleaseDirectory(string tag) => Path.Combine(_releases, tag);

    public Task<StoredRelease?> GetAsync(string tag, CancellationToken cancellationToken)
    {
        var directory = ReleaseDirectory(tag);
        if (!Directory.Exists(directory))
        {
            return Task.FromResult<StoredRelease?>(null);
        }

        var assets = Directory.GetFiles(directory)
            .Select(Path.GetFileName)
            .Where(n => n is not null && n != StateFile)
            .Select(n => n!)
            .Order(StringComparer.Ordinal)
            .ToList();
        return Task.FromResult<StoredRelease?>(new StoredRelease(tag, ReadDraft(directory), assets));
    }

    public Task<IReadOnlyList<byte[]>> ReadPublishedRecordsAsync(CancellationToken cancellationToken)
    {
        var records = new List<byte[]>();
        if (Directory.Exists(_releases))
        {
            foreach (var directory in Directory.GetDirectories(_releases).Order(StringComparer.Ordinal))
            {
                var tag = Path.GetFileName(directory);
                var record = Path.Combine(directory, ReleaseRecord.FileName);
                if (SkillTag.TryParse(tag) is null || ReadDraft(directory) || !File.Exists(record))
                {
                    continue;
                }

                records.Add(File.ReadAllBytes(record));
            }
        }

        return Task.FromResult<IReadOnlyList<byte[]>>(records);
    }

    public Task CreateOrResetDraftAsync(string tag, string commit, bool prerelease, CancellationToken cancellationToken)
    {
        var directory = ReleaseDirectory(tag);
        if (Directory.Exists(directory))
        {
            if (!ReadDraft(directory))
            {
                throw new RegistryStoreException($"{tag} 已是公開 Release");
            }

            Directory.Delete(directory, recursive: true);
        }

        Directory.CreateDirectory(directory);
        WriteState(directory, draft: true, commit, prerelease);
        return Task.CompletedTask;
    }

    public async Task UploadAsync(string tag, string assetName, byte[] content, CancellationToken cancellationToken)
    {
        var directory = RequireDirectory(tag);
        if (assetName == StateFile || assetName.Contains('/', StringComparison.Ordinal) || assetName.Contains('\\', StringComparison.Ordinal))
        {
            throw new RegistryStoreException($"不合法的資產名稱：{assetName}");
        }

        await File.WriteAllBytesAsync(Path.Combine(directory, assetName), content, cancellationToken).ConfigureAwait(false);
    }

    public async Task<byte[]?> DownloadAsync(string tag, string assetName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(ReleaseDirectory(tag), assetName);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;
    }

    public Task PublishAsync(string tag, CancellationToken cancellationToken) => SetDraft(tag, draft: false);

    public Task RevertToDraftAsync(string tag, CancellationToken cancellationToken) => SetDraft(tag, draft: true);

    public Task DeleteDraftAsync(string tag, CancellationToken cancellationToken)
    {
        var directory = ReleaseDirectory(tag);
        if (Directory.Exists(directory))
        {
            if (!ReadDraft(directory))
            {
                throw new RegistryStoreException($"{tag} 是公開 Release，不可刪除");
            }

            Directory.Delete(directory, recursive: true);
        }

        return Task.CompletedTask;
    }

    private Task SetDraft(string tag, bool draft)
    {
        var directory = RequireDirectory(tag);
        var (_, commit, prerelease) = ReadState(directory);
        WriteState(directory, draft, commit, prerelease);
        return Task.CompletedTask;
    }

    private string RequireDirectory(string tag)
    {
        var directory = ReleaseDirectory(tag);
        return Directory.Exists(directory) ? directory : throw new RegistryStoreException($"找不到 Release {tag}");
    }

    private static bool ReadDraft(string directory) => ReadState(directory).Draft;

    private static (bool Draft, string Commit, bool Prerelease) ReadState(string directory)
    {
        var path = Path.Combine(directory, StateFile);
        if (!File.Exists(path))
        {
            return (false, "", false);
        }

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = document.RootElement;
        return (
            root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True,
            root.TryGetProperty("commit", out var commit) ? commit.GetString() ?? "" : "",
            root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True);
    }

    private static void WriteState(string directory, bool draft, string commit, bool prerelease) =>
        File.WriteAllBytes(Path.Combine(directory, StateFile), DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteBoolean("draft", draft);
            json.WriteString("commit", commit);
            json.WriteBoolean("prerelease", prerelease);
            json.WriteEndObject();
        }));
}
