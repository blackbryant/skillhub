using System.Text.RegularExpressions;
using SkillHub.Domain.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Registry;

// T023：政策檔無效 → 整份無效；contracts 表格的 id 與 JSON 相同（DangerousCommandPolicyDocTests）
public class DangerousCommandPolicyTests
{
    private static string Rule(string id = "a-b", string category = "network", string pattern = "x") =>
        $$"""{"id":"{{id}}","category":"{{category}}","description":"d","pattern":"{{pattern}}"}""";

    private static string Doc(params string[] rules) => $$"""{"schemaVersion":"1.0","rules":[{{string.Join(",", rules)}}]}""";

    [Fact]
    public void Valid_policy_compiles_case_insensitive_rules_with_timeout()
    {
        var (policy, error) = DangerousCommandPolicy.Parse(Doc(Rule()));
        Assert.Null(error);
        var rule = Assert.Single(policy!.Rules);
        Assert.True(rule.Pattern.Options.HasFlag(RegexOptions.IgnoreCase));
        Assert.True(rule.Pattern.Options.HasFlag(RegexOptions.CultureInvariant));
        Assert.Equal(TimeSpan.FromSeconds(1), rule.Pattern.MatchTimeout);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"rules":[]}""")]
    [InlineData("""{"schemaVersion":"2.0","rules":[]}""")]
    [InlineData("""{"schemaVersion":"1.0"}""")]
    public void Malformed_document_is_invalid(string json) => Assert.NotNull(DangerousCommandPolicy.Parse(json).Error);

    [Fact]
    public void Duplicate_id_is_invalid() => Assert.Contains("重複", DangerousCommandPolicy.Parse(Doc(Rule(), Rule())).Error);

    [Fact]
    public void Uncompilable_pattern_is_invalid() => Assert.Contains("無法編譯", DangerousCommandPolicy.Parse(Doc(Rule(pattern: "("))).Error);

    [Fact]
    public void Unknown_category_is_invalid() => Assert.Contains("category", DangerousCommandPolicy.Parse(Doc(Rule(category: "other"))).Error);

    [Fact]
    public void Bad_id_is_invalid() => Assert.NotNull(DangerousCommandPolicy.Parse(Doc(Rule(id: "Bad_Id"))).Error);

    [Fact]
    public void Repository_policy_file_is_valid() =>
        Assert.Null(DangerousCommandPolicy.Parse(File.ReadAllText(RepoPaths.Combine("registry", "policy", "dangerous-commands.json"))).Error);
}

public class DangerousCommandPolicyDocTests
{
    [Fact]
    public void Contract_table_ids_match_policy_json()
    {
        var contract = File.ReadAllText(RepoPaths.Combine("specs", "003-registry-ci-gate", "contracts", "dangerous-commands.md"));
        var documented = Regex.Matches(contract, @"^\| `([a-z0-9-]+)` \|", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet();
        var policy = DangerousCommandPolicy.Parse(File.ReadAllText(RepoPaths.Combine("registry", "policy", "dangerous-commands.json"))).Policy!;
        Assert.Equal(documented.Order(), policy.Rules.Select(r => r.Id).Order());
    }
}
