using System.Text.Json;
using System.Text.RegularExpressions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry;

/// <summary>Release 中的一個套件（contracts/registry-files.md §7 <c>packages[]</c>）。</summary>
public sealed record ReleasePackage(CliTarget Cli, string File, string Sha256, long Size);

/// <summary>發佈時的轉換警告（SH-W304），原樣保存。</summary>
public sealed record ReleaseWarning(string Code, string Message);

/// <summary>發佈來源：tag 與 commit SHA。</summary>
public sealed record ReleaseSource(string Tag, string Commit);

/// <summary>
/// <c>release-record.json</c>（contracts/registry-files.md §7，data-model ReleaseRecord）。
/// 每個 Skill Release 一份，是重新產生 index.json 的唯一資料來源（FR-017）。不含任何機密或 Skill 指令內容。
/// </summary>
public sealed record ReleaseRecord(
    string Name,
    SemVersion Version,
    string Description,
    string Owner,
    IReadOnlyList<CliTarget> Targets,
    IReadOnlyList<KeyValuePair<CliTarget, string>> MinCli,
    DateTimeOffset PublishedAt,
    ReleaseSource Source,
    string PublishedBy,
    IReadOnlyList<ReleasePackage> Packages,
    IReadOnlyList<ReleaseWarning> Warnings,
    string ToolName,
    string ToolVersion)
{
    public const string FileName = "release-record.json";

    public const string SchemaVersion = "1.0";

    public bool Prerelease => Version.IsPreRelease;

    public string Tag => $"{Name}@{Version}";
}

/// <summary>release-record.json 的確定性序列化與解析。</summary>
public static partial class ReleaseRecordSerializer
{
    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    public static bool IsSha256(string? value) => value is not null && Sha256Pattern().IsMatch(value);

    public static byte[] Serialize(ReleaseRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", ReleaseRecord.SchemaVersion);
            json.WriteString("name", record.Name);
            json.WriteString("version", record.Version.ToString());
            json.WriteBoolean("prerelease", record.Prerelease);
            json.WriteString("description", record.Description);
            json.WriteString("owner", record.Owner);
            json.WriteStartArray("targets");
            foreach (var target in record.Targets)
            {
                json.WriteStringValue(target.ToValue());
            }

            json.WriteEndArray();
            WriteMinCli(json, record.MinCli);
            json.WriteString("publishedAt", DeterministicJson.Utc(record.PublishedAt));
            json.WriteStartObject("source");
            json.WriteString("tag", record.Source.Tag);
            json.WriteString("commit", record.Source.Commit);
            json.WriteEndObject();
            json.WriteString("publishedBy", record.PublishedBy);
            json.WriteStartArray("packages");
            foreach (var package in SortPackages(record.Packages))
            {
                json.WriteStartObject();
                json.WriteString("cli", package.Cli.ToValue());
                json.WriteString("file", package.File);
                json.WriteString("sha256", package.Sha256);
                json.WriteNumber("size", package.Size);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("warnings");
            foreach (var warning in record.Warnings)
            {
                json.WriteStartObject();
                json.WriteString("code", warning.Code);
                json.WriteString("message", warning.Message);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartObject("tool");
            json.WriteString("name", record.ToolName);
            json.WriteString("version", record.ToolVersion);
            json.WriteEndObject();
            json.WriteEndObject();
        });
    }

    /// <summary><c>minCli</c>：鍵依 claude、codex、antigravity 順序（003 index.md）。</summary>
    internal static void WriteMinCli(Utf8JsonWriter json, IReadOnlyList<KeyValuePair<CliTarget, string>> minCli)
    {
        json.WriteStartObject("minCli");
        foreach (var (cli, version) in minCli.OrderBy(p => p.Key))
        {
            json.WriteString(cli.ToValue(), version);
        }

        json.WriteEndObject();
    }

    /// <summary>依 <c>cli</c> 字串序數排序（registry-files §7、index.md）。</summary>
    public static IReadOnlyList<ReleasePackage> SortPackages(IEnumerable<ReleasePackage> packages) =>
        packages.OrderBy(p => p.Cli.ToValue(), StringComparer.Ordinal).ToList();

    /// <summary>解析；任何欄位缺少或不合規 → 回傳 null 與原因（呼叫端回報 SH-E328）。</summary>
    public static ReleaseRecord? Parse(byte[] content, out string? error)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            error = null;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "schemaVersion") is not { } schema || !schema.StartsWith("1.", StringComparison.Ordinal))
            {
                error = "schemaVersion 不是 1.x";
                return null;
            }

            var name = Text(root, "name");
            var version = SemVersion.TryParse(Text(root, "version"));
            var description = Text(root, "description");
            var owner = Text(root, "owner");
            var publishedAt = DeterministicJson.ParseUtc(Text(root, "publishedAt"));
            var publishedBy = Text(root, "publishedBy");
            if (name is null || !FieldPatterns.IsValidName(name) || version is null || version.HasBuild
                || string.IsNullOrWhiteSpace(description) || owner is null || !FieldPatterns.IsValidOwner(owner)
                || publishedAt is null || publishedBy is null)
            {
                error = "name、version、description、owner、publishedAt 或 publishedBy 缺少或格式錯誤";
                return null;
            }

            var targets = new List<CliTarget>();
            if (!root.TryGetProperty("targets", out var targetsElement) || targetsElement.ValueKind != JsonValueKind.Array)
            {
                error = "targets 缺少";
                return null;
            }

            foreach (var item in targetsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !CliTargets.TryParse(item.GetString(), out var target) || targets.Contains(target))
                {
                    error = "targets 含不支援或重複的 CLI";
                    return null;
                }

                targets.Add(target);
            }

            var minCli = new List<KeyValuePair<CliTarget, string>>();
            if (root.TryGetProperty("minCli", out var minCliElement) && minCliElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in minCliElement.EnumerateObject())
                {
                    if (!CliTargets.TryParse(property.Name, out var cli) || property.Value.ValueKind != JsonValueKind.String)
                    {
                        error = "minCli 格式錯誤";
                        return null;
                    }

                    minCli.Add(new(cli, property.Value.GetString()!));
                }
            }

            if (!root.TryGetProperty("source", out var source) || Text(source, "tag") is not { } tag || Text(source, "commit") is not { } commit)
            {
                error = "source 缺少";
                return null;
            }

            var packages = new List<ReleasePackage>();
            if (!root.TryGetProperty("packages", out var packagesElement) || packagesElement.ValueKind != JsonValueKind.Array)
            {
                error = "packages 缺少";
                return null;
            }

            foreach (var item in packagesElement.EnumerateArray())
            {
                if (!CliTargets.TryParse(Text(item, "cli"), out var cli) || Text(item, "file") is not { } file || Text(item, "sha256") is not { } sha
                    || !IsSha256(sha) || !item.TryGetProperty("size", out var size) || !size.TryGetInt64(out var bytes) || bytes < 0)
                {
                    error = "packages 項目格式錯誤";
                    return null;
                }

                packages.Add(new ReleasePackage(cli, file, sha, bytes));
            }

            var warnings = new List<ReleaseWarning>();
            if (root.TryGetProperty("warnings", out var warningsElement) && warningsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in warningsElement.EnumerateArray())
                {
                    warnings.Add(new ReleaseWarning(Text(item, "code") ?? "", Text(item, "message") ?? ""));
                }
            }

            var toolName = "";
            var toolVersion = "";
            if (root.TryGetProperty("tool", out var tool) && tool.ValueKind == JsonValueKind.Object)
            {
                toolName = Text(tool, "name") ?? "";
                toolVersion = Text(tool, "version") ?? "";
            }

            return new ReleaseRecord(name, version, description, owner, targets, minCli, publishedAt.Value, new ReleaseSource(tag, commit),
                publishedBy, SortPackages(packages), warnings, toolName, toolVersion);
        }
        catch (JsonException)
        {
            error = "不是合法的 JSON";
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
