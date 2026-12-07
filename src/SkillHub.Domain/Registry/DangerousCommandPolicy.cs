using System.Text.Json;
using System.Text.RegularExpressions;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry;

public enum DangerousCommandCategory
{
    Network,
    RecursiveDelete,
    DynamicExecution,
}

public sealed record DangerousCommandRule(string Id, DangerousCommandCategory Category, string Description, Regex Pattern);

/// <summary>
/// <c>registry/policy/dangerous-commands.json</c>（contracts/registry-files.md §3）。
/// 任何一條規則無效 → 整份無效（呼叫端回報 SH-E313，不可預設通過）。
/// </summary>
public sealed class DangerousCommandPolicy
{
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private DangerousCommandPolicy(IReadOnlyList<DangerousCommandRule> rules) => Rules = rules;

    public IReadOnlyList<DangerousCommandRule> Rules { get; }

    public static (DangerousCommandPolicy? Policy, string? Error) Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (null, "危險指令清單不是合法的 JSON");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.String || version.GetString() != "1.0"
                || !root.TryGetProperty("rules", out var rulesElement) || rulesElement.ValueKind != JsonValueKind.Array)
            {
                return (null, "危險指令清單必須有 schemaVersion \"1.0\" 與 rules 陣列");
            }

            var rules = new List<DangerousCommandRule>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var index = 0;
            foreach (var item in rulesElement.EnumerateArray())
            {
                index++;
                if (item.ValueKind != JsonValueKind.Object)
                {
                    return (null, $"危險指令清單第 {index} 條規則不是物件");
                }

                var id = Text(item, "id");
                var category = Text(item, "category");
                var description = Text(item, "description");
                var pattern = Text(item, "pattern");
                if (id is null || !FieldPatterns.IsValidName(id))
                {
                    return (null, $"危險指令清單第 {index} 條規則的 id 缺少或格式錯誤");
                }

                if (!ids.Add(id))
                {
                    return (null, $"危險指令清單的 id「{id}」重複");
                }

                DangerousCommandCategory parsedCategory;
                switch (category)
                {
                    case "network": parsedCategory = DangerousCommandCategory.Network; break;
                    case "recursive-delete": parsedCategory = DangerousCommandCategory.RecursiveDelete; break;
                    case "dynamic-execution": parsedCategory = DangerousCommandCategory.DynamicExecution; break;
                    default: return (null, $"危險指令規則「{id}」的 category 不正確");
                }

                if (string.IsNullOrWhiteSpace(description) || string.IsNullOrEmpty(pattern))
                {
                    return (null, $"危險指令規則「{id}」缺少 description 或 pattern");
                }

                Regex regex;
                try
                {
                    regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
                }
                catch (ArgumentException)
                {
                    return (null, $"危險指令規則「{id}」的 pattern 無法編譯");
                }

                rules.Add(new DangerousCommandRule(id, parsedCategory, description, regex));
            }

            return (new DangerousCommandPolicy(rules), null);
        }
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
