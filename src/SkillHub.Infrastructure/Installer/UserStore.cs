using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// 使用者層級儲存（research R13、contracts/config-and-network.md §5、§6）：<c>$SKILLHUB_HOME/cache/&lt;key&gt;/</c> 與 <c>audit/</c>。
/// 快取寫入失敗不影響操作；稽核寫入失敗回傳 false（SH-W006）。
/// </summary>
public sealed class UserStore(string home) : IIndexCache, IPackageCache, IAuditLog
{
    private static readonly JsonWriterOptions AuditOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Home { get; } = home;

    public string CacheDirectory(RegistrySource source) => Path.Combine(Home, "cache", source.CacheKey);

    public async Task<CachedIndex?> LoadAsync(RegistrySource source, CancellationToken cancellationToken)
    {
        var directory = CacheDirectory(source);
        var indexPath = Path.Combine(directory, "index.json");
        var metaPath = Path.Combine(directory, "index.meta.json");
        try
        {
            if (!File.Exists(indexPath) || !File.Exists(metaPath))
            {
                return null;
            }

            var content = await File.ReadAllBytesAsync(indexPath, cancellationToken).ConfigureAwait(false);
            using var meta = JsonDocument.Parse(await File.ReadAllBytesAsync(metaPath, cancellationToken).ConfigureAwait(false));
            var fetchedAt = DateTimeOffset.Parse(meta.RootElement.GetProperty("fetchedAt").GetString()!, CultureInfo.InvariantCulture);
            var sha = meta.RootElement.GetProperty("sha256").GetString();
            var url = meta.RootElement.GetProperty("indexUrl").GetString();
            if (sha != Sha256Hex.Of(content) || url != source.IndexUrl.AbsoluteUri)
            {
                return null;
            }

            return new CachedIndex(content, fetchedAt);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>暫存檔＋<see cref="File.Move(string, string, bool)"/> 取代（只在新 index 通過檢查後呼叫）。</summary>
    public async Task SaveAsync(RegistrySource source, byte[] content, DateTimeOffset fetchedAt, CancellationToken cancellationToken)
    {
        if (RegistryIndexReader.Read(content).Catalog is null)
        {
            return;
        }

        var directory = CacheDirectory(source);
        try
        {
            Directory.CreateDirectory(directory);
            var meta = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            {
                indexUrl = source.IndexUrl.AbsoluteUri,
                fetchedAt = fetchedAt.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
                sha256 = Sha256Hex.Of(content),
            }));
            await ReplaceAsync(Path.Combine(directory, "index.json"), content, cancellationToken).ConfigureAwait(false);
            await ReplaceAsync(Path.Combine(directory, "index.meta.json"), meta, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 快取寫入失敗不影響操作
        }
    }

    public async Task<byte[]?> LoadAsync(RegistrySource source, string sha256, CancellationToken cancellationToken)
    {
        if (!Sha256Hex.IsValid(sha256))
        {
            return null;
        }

        var path = PackagePath(source, sha256);
        try
        {
            return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task SaveAsync(RegistrySource source, string sha256, byte[] content, CancellationToken cancellationToken)
    {
        if (!Sha256Hex.IsValid(sha256) || Sha256Hex.Of(content) != sha256)
        {
            return;
        }

        try
        {
            var path = PackagePath(source, sha256);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await ReplaceAsync(path, content, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public Task DeleteAsync(RegistrySource source, string sha256, CancellationToken cancellationToken)
    {
        try
        {
            if (Sha256Hex.IsValid(sha256))
            {
                File.Delete(PackagePath(source, sha256));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return Task.CompletedTask;
    }

    /// <summary><c>audit/audit-&lt;yyyy-MM&gt;.jsonl</c>（本機時間的年月），每行一筆。</summary>
    public async Task<bool> AppendAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return true;
        }

        try
        {
            var directory = Path.Combine(Home, "audit");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"audit-{entries[0].Time.ToString("yyyy-MM", CultureInfo.InvariantCulture)}.jsonl");
            var text = new StringBuilder();
            foreach (var entry in entries)
            {
                text.Append(Serialize(entry)).Append('\n');
            }

            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, FileOptions.Asynchronous);
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(new UTF8Encoding(false).GetBytes(text.ToString()), cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>contracts/config-and-network.md §6 的欄位與順序。不含 Token 與檔案內容。</summary>
    public static string Serialize(AuditEntry entry)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, AuditOptions))
        {
            json.WriteStartObject();
            json.WriteString("time", entry.Time.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture));
            json.WriteString("command", entry.Command);
            WriteNullable(json, "repo", entry.Repo?.Replace('\\', '/'));
            WriteNullable(json, "skill", entry.Skill);
            WriteNullable(json, "cli", entry.Cli);
            WriteNullable(json, "mode", entry.Mode);
            WriteNullable(json, "fromVersion", entry.FromVersion);
            WriteNullable(json, "toVersion", entry.ToVersion);
            WriteNullable(json, "registry", entry.Registry);
            WriteNullable(json, "packageSha256", entry.PackageSha256);
            json.WriteString("result", entry.Result);
            WriteNullable(json, "code", entry.Code);
            json.WriteBoolean("force", entry.Force);
            json.WriteString("tool", entry.Tool);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteNullable(Utf8JsonWriter json, string name, string? value)
    {
        if (value is null)
        {
            json.WriteNull(name);
        }
        else
        {
            json.WriteString(name, value);
        }
    }

    private string PackagePath(RegistrySource source, string sha256) => Path.Combine(CacheDirectory(source), "packages", sha256 + ".zip");

    private static async Task ReplaceAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(temp, content, cancellationToken).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }
}
