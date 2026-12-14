using System.Text.Json;
using System.Text.RegularExpressions;

namespace SkillHub.Installer.IntegrationTests.Support;

/// <summary>
/// 測試用的 JSON Schema（draft 2020-12）子集驗證：type、required、properties、additionalProperties:false、items、enum、const、
/// pattern、minItems、maxItems、$ref（#/$defs/...）、oneOf、anyOf、allOf、if/then/else、not。涵蓋 004 contracts 的兩份 schema（不新增套件）。
/// </summary>
public sealed class MiniJsonSchema
{
    private readonly JsonElement _root;

    private MiniJsonSchema(JsonElement root) => _root = root;

    public static MiniJsonSchema Load(params string[] relativeToRepo) =>
        new(JsonDocument.Parse(File.ReadAllText(Path.Combine([PackageBuilder.FindRepoRoot(), .. relativeToRepo]))).RootElement);

    public static MiniJsonSchema InstallerResult { get; } = Load("specs", "004-cli-installer", "contracts", "installer-result.schema.json");

    public static MiniJsonSchema LockFile { get; } = Load("specs", "004-cli-installer", "contracts", "lock-file.schema.json");

    public IReadOnlyList<string> Validate(JsonElement instance)
    {
        var errors = new List<string>();
        Check(_root, instance, "$", errors);
        return errors;
    }

    public void AssertValid(string json)
    {
        var errors = Validate(JsonDocument.Parse(json).RootElement);
        Assert.True(errors.Count == 0, "JSON 不符合 schema：\n" + string.Join("\n", errors) + "\n" + json);
    }

    private bool IsValid(JsonElement schema, JsonElement instance)
    {
        var errors = new List<string>();
        Check(schema, instance, "$", errors);
        return errors.Count == 0;
    }

    private void Check(JsonElement schema, JsonElement value, string at, List<string> errors)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.TryGetProperty("$ref", out var reference))
        {
            var name = reference.GetString()!.Replace("#/$defs/", "", StringComparison.Ordinal);
            Check(_root.GetProperty("$defs").GetProperty(name), value, at, errors);
        }

        if (schema.TryGetProperty("type", out var type))
        {
            var types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToList() : [type.GetString()!];
            if (!types.Any(t => Matches(t, value)))
            {
                errors.Add($"{at}: 型別應為 {string.Join("/", types)}，實際 {value.ValueKind}");
                return;
            }
        }

        if (schema.TryGetProperty("const", out var constant) && !JsonEquals(constant, value))
        {
            errors.Add($"{at}: 應為 {constant.GetRawText()}");
        }

        if (schema.TryGetProperty("enum", out var enumeration) && !enumeration.EnumerateArray().Any(e => JsonEquals(e, value)))
        {
            errors.Add($"{at}: {value.GetRawText()} 不在 enum 中");
        }

        if (schema.TryGetProperty("pattern", out var pattern) && value.ValueKind == JsonValueKind.String && !Regex.IsMatch(value.GetString()!, pattern.GetString()!))
        {
            errors.Add($"{at}: 「{value.GetString()}」不符合 pattern");
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required))
            {
                foreach (var r in required.EnumerateArray().Select(r => r.GetString()!).Where(r => !value.TryGetProperty(r, out _)))
                {
                    errors.Add($"{at}: 缺少 {r}");
                }
            }

            var properties = schema.TryGetProperty("properties", out var p) ? p : default;
            foreach (var member in value.EnumerateObject())
            {
                if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(member.Name, out var sub))
                {
                    Check(sub, member.Value, $"{at}.{member.Name}", errors);
                }
                else if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False)
                {
                    errors.Add($"{at}: 不允許的欄位 {member.Name}");
                }
            }
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            var items = value.EnumerateArray().ToList();
            if (schema.TryGetProperty("items", out var itemSchema))
            {
                for (var i = 0; i < items.Count; i++)
                {
                    Check(itemSchema, items[i], $"{at}[{i}]", errors);
                }
            }

            if (schema.TryGetProperty("minItems", out var min) && items.Count < min.GetInt32())
            {
                errors.Add($"{at}: 至少 {min.GetInt32()} 項");
            }

            if (schema.TryGetProperty("maxItems", out var max) && items.Count > max.GetInt32())
            {
                errors.Add($"{at}: 最多 {max.GetInt32()} 項");
            }
        }

        if (schema.TryGetProperty("oneOf", out var oneOf) && oneOf.EnumerateArray().Count(s => IsValid(s, value)) != 1)
        {
            errors.Add($"{at}: oneOf 不是剛好一個成立");
        }

        if (schema.TryGetProperty("anyOf", out var anyOf) && !anyOf.EnumerateArray().Any(s => IsValid(s, value)))
        {
            errors.Add($"{at}: anyOf 都不成立");
        }

        if (schema.TryGetProperty("allOf", out var allOf))
        {
            foreach (var s in allOf.EnumerateArray())
            {
                Check(s, value, at, errors);
            }
        }

        if (schema.TryGetProperty("if", out var condition))
        {
            if (IsValid(condition, value))
            {
                if (schema.TryGetProperty("then", out var then))
                {
                    Check(then, value, at, errors);
                }
            }
            else if (schema.TryGetProperty("else", out var otherwise))
            {
                Check(otherwise, value, at, errors);
            }
        }

        if (schema.TryGetProperty("not", out var not) && IsValid(not, value))
        {
            errors.Add($"{at}: not 條件成立");
        }
    }

    private static bool Matches(string type, JsonElement value) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        _ => false,
    };

    private static bool JsonEquals(JsonElement a, JsonElement b) => a.ValueKind == b.ValueKind && a.GetRawText() == b.GetRawText();
}
