using System.Text.Json;
using SkillHub.Domain.Registry.Index;
using SkillHub.UnitTests.TestSupport;
using static SkillHub.UnitTests.TestSupport.IndexSamples;

namespace SkillHub.UnitTests.Domain.Registry;

// T067：index.schema.json 每個物件的 properties／required 與 C# 序列化後的屬性名稱完全一致（research R17）
public class IndexSchemaSyncTests
{
    private static readonly JsonElement Schema = JsonDocument.Parse(File.ReadAllBytes(
        RepoPaths.Combine("specs", "003-registry-ci-gate", "contracts", "index.schema.json"))).RootElement;

    private static readonly JsonElement Index = JsonDocument.Parse(IndexSerializer.Serialize(IndexBuilder.Build(
        [Record("pr-check", "1.2.0"), Record("pr-check", "1.3.0")],
        Ledger(Deprecated("pr-check", "1.3.0")),
        new DateOnly(2026, 12, 4),
        UrlBase))).RootElement;

    public static TheoryData<string> Objects => new() { "root", "skill", "version", "deprecation", "package" };

    [Theory]
    [MemberData(nameof(Objects))]
    public void Schema_properties_match_serialized_names(string name)
    {
        var (definition, sample) = name switch
        {
            "root" => (Schema, Index),
            "skill" => (Def("skill"), Index.GetProperty("skills")[0]),
            "version" => (Def("version"), Index.GetProperty("skills")[0].GetProperty("versions")[0]),
            "deprecation" => (Def("version").GetProperty("properties").GetProperty("deprecation").GetProperty("oneOf")[1],
                Index.GetProperty("skills")[0].GetProperty("versions")[1].GetProperty("deprecation")),
            _ => (Def("package"), Index.GetProperty("skills")[0].GetProperty("versions")[0].GetProperty("packages")[0]),
        };

        var properties = definition.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
        var required = definition.GetProperty("required").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal).ToList();
        var serialized = sample.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(properties, serialized);
        Assert.Equal(required, serialized);
        Assert.False(definition.GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public void MinCli_keys_are_schema_keys()
    {
        var keys = Def("version").GetProperty("properties").GetProperty("minCli").GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.All(Index.GetProperty("skills")[0].GetProperty("versions")[0].GetProperty("minCli").EnumerateObject(), p => Assert.Contains(p.Name, keys));
    }

    private static JsonElement Def(string name) => Schema.GetProperty("$defs").GetProperty(name);
}
