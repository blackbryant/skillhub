using System.Text.Json;
using SkillHub.Domain.Registry.Dependencies;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry;

/// <summary>一筆下架紀錄（contracts/registry-files.md §6）。<see cref="Line"/> 是該筆在檔案中的行號（錯誤位置）。</summary>
public sealed record Deprecation(string Name, string Version, string Reason, DateTimeOffset DeprecatedAt, int Line = 0)
{
    public string Key => $"{Name}@{Version}";
}

/// <summary>
/// <c>registry/deprecations.json</c>（data-model Deprecation / DeprecationLedger）。檔案不存在＝沒有任何下架。
/// 規則：格式正確、<c>reason</c> 非空白、<c>deprecatedAt</c> 為 UTC ISO 8601、不重複、指向已發佈版本；
/// 與 base 比較只能新增，不可刪除或修改（FR-019 不可撤銷）。違反一律 SH-E314。
/// </summary>
public sealed class DeprecationLedger
{
    public const string FilePath = "registry/deprecations.json";

    private const string Suggestion = "依發佈指南的格式修正；下架不可撤銷，需要恢復時請發佈新版本";

    private DeprecationLedger(IReadOnlyList<Deprecation> entries)
    {
        Entries = entries;
    }

    public static DeprecationLedger Empty { get; } = new([]);

    public IReadOnlyList<Deprecation> Entries { get; }

    public Deprecation? Find(string name, string version) =>
        Entries.FirstOrDefault(e => e.Name == name && e.Version == version);

    /// <summary>解析檔案內容；<paramref name="content"/> 為 null＝檔案不存在。格式錯誤時 ledger 為 null，錯誤列在 <paramref name="issues"/>。</summary>
    public static DeprecationLedger? Parse(byte[]? content, out IReadOnlyList<GateIssue> issues)
    {
        var errors = new List<GateIssue>();
        issues = errors;
        if (content is null)
        {
            return Empty;
        }

        if (TextEncodingRules.TryDecode(content) is not { } text)
        {
            errors.Add(Issue(1, "下架紀錄不是 UTF-8 文字檔"));
            return null;
        }

        var root = JsonLineTree.Parse(text, out var errorLine);
        if (root is null)
        {
            errors.Add(Issue(Math.Max(errorLine, 1), "下架紀錄不是合法的 JSON"));
            return null;
        }

        if (root.Kind != JsonValueKind.Object || root["schemaVersion"] is not { Kind: JsonValueKind.String, Text: { } schema } || !schema.StartsWith("1.", StringComparison.Ordinal))
        {
            errors.Add(Issue(root.Line, "下架紀錄缺少 schemaVersion 或版本不支援（需要 1.x）"));
            return null;
        }

        if (root["deprecations"] is not { Kind: JsonValueKind.Array } list)
        {
            errors.Add(Issue(root.Line, "下架紀錄缺少 deprecations 清單"));
            return null;
        }

        var entries = new List<Deprecation>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in list.Items)
        {
            var name = item["name"]?.Text;
            var version = item["version"]?.Text;
            var reason = item["reason"]?.Text;
            var at = DeterministicJson.ParseUtc(item["deprecatedAt"]?.Text);
            if (item.Kind != JsonValueKind.Object || name is null || !FieldPatterns.IsValidName(name) || version is null || SemVersion.TryParse(version) is null)
            {
                errors.Add(Issue(item.Line, "下架紀錄缺少 name 或 version，或格式錯誤"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                errors.Add(Issue(item.Line, $"下架紀錄 {name}@{version} 的原因不可空白"));
                continue;
            }

            if (at is null)
            {
                errors.Add(Issue(item.Line, $"下架紀錄 {name}@{version} 的 deprecatedAt 必須是 UTC 時間（例如 2026-12-20T03:00:00Z）"));
                continue;
            }

            if (!seen.Add($"{name}@{version}"))
            {
                errors.Add(Issue(item.Line, $"下架紀錄 {name}@{version} 重複"));
                continue;
            }

            entries.Add(new Deprecation(name, version, reason, at.Value, item.Line));
        }

        return errors.Count == 0 ? new DeprecationLedger(entries) : null;
    }

    /// <summary>
    /// PR 修改下架紀錄時的檢查（gate 的 <c>deprecations</c>）：head 格式正確、每筆都指向已發佈版本、base 的紀錄沒有被刪除或修改。
    /// <paramref name="isPublished"/>：name、version → 是否在 index.json 中。
    /// </summary>
    public static IReadOnlyList<GateIssue> ValidateChange(byte[]? baseContent, byte[]? headContent, Func<string, string, bool> isPublished)
    {
        ArgumentNullException.ThrowIfNull(isPublished);
        var head = Parse(headContent, out var headIssues);
        if (head is null)
        {
            return headIssues;
        }

        var errors = new List<GateIssue>();
        foreach (var entry in head.Entries.Where(e => !isPublished(e.Name, e.Version)))
        {
            errors.Add(Issue(entry.Line, $"下架紀錄 {entry.Key} 指向不存在或未發佈的版本"));
        }

        // base 無法解析時不比較（base 已在當時的 PR 檢查過）
        var @base = Parse(baseContent, out _);
        if (@base is not null)
        {
            foreach (var old in @base.Entries)
            {
                var now = head.Find(old.Name, old.Version);
                if (now is null)
                {
                    errors.Add(Issue(1, $"下架紀錄 {old.Key} 被刪除；下架不可撤銷"));
                }
                else if (now.Reason != old.Reason || now.DeprecatedAt != old.DeprecatedAt)
                {
                    errors.Add(Issue(now.Line, $"下架紀錄 {old.Key} 被修改；既有紀錄不可修改"));
                }
            }
        }

        return errors;
    }

    /// <summary>確定性序列化（測試與工具產生檔案用）。</summary>
    public static byte[] Serialize(IEnumerable<Deprecation> entries) =>
        DeterministicJson.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", "1.0");
            json.WriteStartArray("deprecations");
            foreach (var entry in entries)
            {
                json.WriteStartObject();
                json.WriteString("name", entry.Name);
                json.WriteString("version", entry.Version);
                json.WriteString("reason", entry.Reason);
                json.WriteString("deprecatedAt", DeterministicJson.Utc(entry.DeprecatedAt));
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        });

    private static GateIssue Issue(int line, string message) =>
        new(ErrorCodes.InvalidDeprecation, FilePath, Math.Max(line, 0), message, Suggestion);
}
