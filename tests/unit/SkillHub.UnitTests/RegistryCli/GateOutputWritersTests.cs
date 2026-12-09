using System.Text;
using System.Text.Json;
using SkillHub.Application.Registry;
using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.Registry.Cli.Output;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.RegistryCli;

// T035：JSON（schema）、Markdown、annotations
public class GateOutputWritersTests
{
    private static GateReport Report()
    {
        var failing = new SkillGateResult(
            "skills/a/SKILL.md", "a", SkillChange.Added,
            [
                CheckResult.From(GateCheck.Encoding, []),
                CheckResult.Skipped(GateCheck.OwnerTeam, "format 檢查失敗，讀不到 owner"),
                CheckResult.From(GateCheck.DangerousCommands,
                [
                    new GateIssue(ErrorCodes.DangerousCommand, "skills/a/x.ps1", 3, "危險指令 100% | <b>注入</b>\n::warning::x", "移除") { Rule = "del-rm-rf" },
                    new GateIssue(ErrorCodes.ExceptionUsed, "skills/a/y.ps1", 1, "使用例外", "確認核准") { Rule = "net-curl-wget" },
                ]),
                CheckResult.From(GateCheck.Licenses,
                [
                    new GateIssue(ErrorCodes.LicenseUnknown, "skills/a/package.json", 2, "查不到授權", "改用") { Package = new GatePackage(PackageEcosystem.Npm, "x", "1.0.0", null) },
                ]),
                CheckResult.From(GateCheck.UniqueName,
                [
                    new GateIssue(ErrorCodes.DuplicateSkillName, "skills/a/SKILL.md", 2, "重複", "改名") { Field = "name", Related = ["skills/b/SKILL.md"] },
                ]),
            ],
            [new UsedException("y.ps1", "curl https://x", 1, ["net-curl-wget"], "下載工具")]);
        var deleted = new SkillGateResult("skills/old/SKILL.md", null, SkillChange.Deleted, [CheckResult.From(GateCheck.SourceDeletion, [])], []);
        return new GateReport(GateMode.Pr, null, "abc123", [failing, deleted], [CheckResult.From(GateCheck.Secrets, [])]);
    }

    private static JsonElement Json(GateReport report) => JsonDocument.Parse(GateJsonWriter.Serialize(report)).RootElement;

    private static JsonElement Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("specs", "003-registry-ci-gate", "contracts", "gate-report.schema.json"))).RootElement;

    /// <summary>手寫結構檢查（research R17）：必要欄位都在、沒有 schema 以外的屬性。</summary>
    private static void AssertMatches(JsonElement value, JsonElement schema)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            schema = Schema.GetProperty("$defs").GetProperty(reference.GetString()!.Split('/')[^1]);
        }

        if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties))
        {
            if (schema.TryGetProperty("required", out var required))
            {
                foreach (var name in required.EnumerateArray())
                {
                    Assert.True(value.TryGetProperty(name.GetString()!, out _), $"缺少必要屬性 {name}");
                }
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
    }

    [Fact]
    public void Json_matches_schema_property_names_and_required_fields() => AssertMatches(Json(Report()), Schema);

    [Fact]
    public void Json_is_utf8_without_bom_lf_and_trailing_newline_and_deterministic()
    {
        var first = GateJsonWriter.Serialize(Report());
        var second = GateJsonWriter.Serialize(Report());
        Assert.Equal(first, second);
        Assert.False(first.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        var text = Encoding.UTF8.GetString(first);
        Assert.DoesNotContain("\r", text);
        Assert.EndsWith("}\n", text);
        Assert.Contains("  \"schemaVersion\": \"1.0\"", text);
        Assert.Contains("危險指令", text);
    }

    [Fact]
    public void Optional_properties_are_omitted_and_nullable_ones_are_null()
    {
        var root = Json(Report());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("base").ValueKind);
        var deleted = root.GetProperty("skills")[1];
        Assert.Equal(JsonValueKind.Null, deleted.GetProperty("name").ValueKind);
        Assert.Equal("deleted", deleted.GetProperty("change").GetString());

        var checks = root.GetProperty("skills")[0].GetProperty("checks");
        Assert.False(checks[0].TryGetProperty("skippedReason", out _));
        Assert.Equal("skipped", checks[1].GetProperty("status").GetString());
        Assert.Equal("format 檢查失敗，讀不到 owner", checks[1].GetProperty("skippedReason").GetString());

        var dangerous = checks[2].GetProperty("issues")[0];
        Assert.Equal("del-rm-rf", dangerous.GetProperty("rule").GetString());
        Assert.False(dangerous.TryGetProperty("field", out _));
        Assert.False(dangerous.TryGetProperty("package", out _));
        Assert.False(dangerous.TryGetProperty("related", out _));

        var license = checks[3].GetProperty("issues")[0].GetProperty("package");
        Assert.Equal("npm", license.GetProperty("ecosystem").GetString());
        Assert.Equal(JsonValueKind.Null, license.GetProperty("license").ValueKind);
    }

    [Fact]
    public void Summary_counts_errors_and_warnings()
    {
        var summary = Json(Report()).GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("skills").GetInt32());
        Assert.Equal(1, summary.GetProperty("passedSkills").GetInt32());
        Assert.Equal(3, summary.GetProperty("errors").GetInt32());
        Assert.Equal(1, summary.GetProperty("warnings").GetInt32());
    }

    [Fact]
    public void Markdown_has_a_table_per_skill_and_lists_exceptions_for_security_approval()
    {
        var md = GateMarkdownWriter.Render(Report());
        Assert.Contains("### skills/a/SKILL.md（a）：失敗", md);
        Assert.Contains("### skills/old/SKILL.md", md);
        Assert.Contains("須安全負責人核准", md);
        Assert.Contains("| y.ps1 | 1 | net-curl-wget | 下載工具 |", md);
        Assert.Contains("100% \\| &lt;b&gt;注入&lt;/b&gt; ::warning::x", md);
        Assert.DoesNotContain("<b>", md);
    }

    [Fact]
    public void Annotations_are_single_lines_with_escaping()
    {
        var text = GitHubAnnotationWriter.Render(Report());
        var lines = text.TrimEnd('\n').Split('\n');
        Assert.All(lines, l => Assert.StartsWith("::", l));
        Assert.Contains(lines, l => l.StartsWith("::error file=skills/a/x.ps1,line=3,title=SH-E302::危險指令 100%25 | <b>注入</b>%0A::warning::x", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("::warning file=skills/a/y.ps1,line=1,title=SH-W301::", StringComparison.Ordinal));
        Assert.Equal(lines.Length, Report().AllIssues.Count());
    }

    [Fact]
    public void Annotation_properties_escape_commas_and_colons() =>
        Assert.Equal("a%2Cb%3Ac%25", GitHubAnnotationWriter.Property("a,b:c%"));

    [Fact]
    public void Text_report_lists_every_issue_with_suggestion()
    {
        var text = GateTextWriter.Render(Report());
        Assert.Contains("SH-E302 skills/a/x.ps1:3", text);
        Assert.Contains("略過（format 檢查失敗，讀不到 owner）", text);
        Assert.Contains("結果：失敗", text);
    }
}
