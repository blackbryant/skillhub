using System.Text.Json;
using SkillHub.Application.Conversion;
using SkillHub.Application.Conversion.Ports;
using SkillHub.Cli;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Cli;

// 002 T046：contracts/conversion-result.schema.json（US3-AS3、F5）
public class ConvertJsonWriterTests
{
    private static JsonElement Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("specs", "002-format-converter", "contracts", "conversion-result.schema.json"))).RootElement;

    private static async Task<ConversionReport> MixedReport()
    {
        var world = new ConversionWorld();
        world.AddSkill("a-ok", ConversionWorld.Skill("a-ok", extra: "min_cli: { codex: \"0.40\" }\n"));
        world.AddSkill("b-bad", "---\nname: Bad_Name\nversion: 1.0.0\ndescription: x\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n---\n# 指令\n");
        world.AddSkill("c-dup", ConversionWorld.Skill("dup", extra: "min_cli: { claude: \"2.0\" }\n"));
        world.AddSkill("d-dup", ConversionWorld.Skill("dup"));
        world.AddSkill("e-claude-only", ConversionWorld.Skill("e-claude-only", targets: "[claude]"));
        return await world.RunAsync([CliTarget.Claude, CliTarget.Codex]);
    }

    private static string Serialize(ConversionReport report, string mode = "ci")
    {
        var writer = new StringWriter();
        ConvertJsonWriter.Write(report, writer, Path.GetPathRoot(Path.GetFullPath(ConversionWorld.Root))!, mode);
        return writer.ToString();
    }

    private static JsonElement Result(JsonElement root, string suffix) =>
        root.GetProperty("results").EnumerateArray().Single(r => r.GetProperty("path").GetString()!.EndsWith(suffix, StringComparison.Ordinal));

    [Fact]
    public async Task Json_matches_schema_property_names_and_required_fields() =>
        AssertMatches(JsonDocument.Parse(Serialize(await MixedReport())).RootElement, Schema);

    [Fact]
    public async Task Json_is_lf_with_trailing_newline_and_unescaped_chinese()
    {
        var json = Serialize(await MixedReport());

        Assert.DoesNotContain('\r', json);
        Assert.EndsWith("}\n", json, StringComparison.Ordinal);
        Assert.NotEqual((char)0xFEFF, json[0]);
        Assert.Contains("名稱「dup」重複", json);
        Assert.DoesNotContain("\\u", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ci_and_json_differ_only_in_mode()
    {
        var report = await MixedReport();

        var ci = Serialize(report, "ci");
        var normal = Serialize(report, "normal");

        Assert.Equal(ci.Replace("\"mode\": \"ci\"", "\"mode\": \"normal\""), normal);
    }

    [Fact]
    public async Task Paths_use_forward_slashes_and_results_are_sorted()
    {
        var root = JsonDocument.Parse(Serialize(await MixedReport())).RootElement;
        var paths = root.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("path").GetString()!).ToList();

        Assert.All(paths, p => Assert.DoesNotContain('\\', p));
        Assert.Equal(paths.Order(StringComparer.Ordinal), paths);
        Assert.DoesNotContain('\\', root.GetProperty("outputDirectory").GetString()!);
    }

    [Fact]
    public async Task Success_lists_files_and_min_cli()
    {
        var ok = Result(JsonDocument.Parse(Serialize(await MixedReport())).RootElement, "a-ok/SKILL.md");

        Assert.True(ok.GetProperty("passed").GetBoolean());
        var targets = ok.GetProperty("targets").EnumerateArray().ToList();
        Assert.Equal(["claude", "codex"], targets.Select(t => t.GetProperty("cli").GetString()));
        Assert.Equal(JsonValueKind.Null, targets[0].GetProperty("minCli").ValueKind);
        Assert.Equal("0.40", targets[1].GetProperty("minCli").GetString());
        Assert.Equal([".agents/skills/a-ok/SKILL.md", ".skillhub/agents-md/a-ok.md"], targets[1].GetProperty("files").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task Failed_001_has_null_identity_and_empty_targets()
    {
        var bad = Result(JsonDocument.Parse(Serialize(await MixedReport())).RootElement, "b-bad/SKILL.md");

        Assert.Equal(JsonValueKind.Null, bad.GetProperty("name").ValueKind);
        Assert.Equal(JsonValueKind.Null, bad.GetProperty("version").ValueKind);
        Assert.Equal(0, bad.GetProperty("targets").GetArrayLength());
    }

    [Fact]
    public async Task Unsupported_target_has_empty_targets()
    {
        var claudeOnly = Result(JsonDocument.Parse(Serialize(await MixedReport())).RootElement, "e-claude-only/SKILL.md");

        Assert.Equal(ErrorCodes.ConversionTargetUnsupported, claudeOnly.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Equal("e-claude-only", claudeOnly.GetProperty("name").GetString());
        Assert.Equal(0, claudeOnly.GetProperty("targets").GetArrayLength());
    }

    [Fact]
    public async Task Failure_after_target_check_lists_every_cli_with_min_cli_and_no_files()
    {
        var dup = Result(JsonDocument.Parse(Serialize(await MixedReport())).RootElement, "c-dup/SKILL.md");

        var targets = dup.GetProperty("targets").EnumerateArray().ToList();
        Assert.Equal(["claude", "codex"], targets.Select(t => t.GetProperty("cli").GetString()));
        Assert.Equal("2.0", targets[0].GetProperty("minCli").GetString());
        Assert.All(targets, t => Assert.Equal(0, t.GetProperty("files").GetArrayLength()));
    }

    [Fact]
    public async Task Write_failure_lists_targets_without_files()
    {
        var world = new ConversionWorld { NextOutcome = WriteOutcome.Failed("IOException") };
        world.AddSkill("x", ConversionWorld.Skill("x"));

        var result = JsonDocument.Parse(Serialize(await world.RunAsync())).RootElement.GetProperty("results")[0];

        Assert.Equal(ErrorCodes.ConversionWriteFailed, result.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Equal(3, result.GetProperty("targets").GetArrayLength());
        Assert.All(result.GetProperty("targets").EnumerateArray(), t => Assert.Equal(0, t.GetProperty("files").GetArrayLength()));
    }

    [Fact]
    public async Task Rejected_output_has_one_result_with_empty_targets()
    {
        var world = new ConversionWorld
        {
            GuardIssue = new ValidationIssue(ErrorCodes.ConversionOutputPathRejected, ErrorCodes.FileField, 0, "在來源內", "換位置"),
        };
        world.AddSkill("x", ConversionWorld.Skill("x"));

        var root = JsonDocument.Parse(Serialize(await world.RunAsync())).RootElement;

        var result = Assert.Single(root.GetProperty("results").EnumerateArray());
        Assert.Equal(0, result.GetProperty("targets").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("name").ValueKind);
        Assert.False(root.GetProperty("passed").GetBoolean());
    }

    /// <summary>手寫結構檢查（同 003 research R17）：必要欄位都在、沒有 schema 以外的屬性、enum 值合法。</summary>
    private static void AssertMatches(JsonElement value, JsonElement schema)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            schema = Schema.GetProperty("$defs").GetProperty(reference.GetString()!.Split('/')[^1]);
        }

        if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties))
        {
            foreach (var name in schema.GetProperty("required").EnumerateArray())
            {
                Assert.True(value.TryGetProperty(name.GetString()!, out _), $"缺少必要屬性 {name}");
            }

            foreach (var property in value.EnumerateObject())
            {
                Assert.True(properties.TryGetProperty(property.Name, out var sub), $"schema 沒有屬性 {property.Name}");
                AssertMatches(property.Value, sub);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            foreach (var item in value.EnumerateArray())
            {
                AssertMatches(item, items);
            }
        }
        else if (schema.TryGetProperty("enum", out var values))
        {
            Assert.Contains(value.GetString(), values.EnumerateArray().Select(v => v.GetString()));
        }
        else if (schema.TryGetProperty("const", out var constant))
        {
            Assert.Equal(constant.GetString(), value.GetString());
        }
    }
}
