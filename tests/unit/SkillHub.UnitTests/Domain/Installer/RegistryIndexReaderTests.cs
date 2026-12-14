using System.Text;
using System.Text.RegularExpressions;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Installer;

// 004 T010：003 index.md 範例可讀；結構錯誤 → SH-E017 的原因；schemaVersion 1.1 與未知欄位接受
public class RegistryIndexReaderTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static string Valid(string schemaVersion = "1.0", string extraRoot = "", string extraVersion = "", string targets = "\"claude\"", string packages = "") => $$"""
        {
          "schemaVersion": "{{schemaVersion}}", {{extraRoot}}
          "asOf": "2026-12-04",
          "staleAfterDays": 180,
          "skills": [
            {
              "name": "pr-check",
              "description": "說明",
              "owner": "@example-org/dev-team-a",
              "stale": false,
              "allDeprecated": false,
              "lastPublishedAt": "2026-12-04T08:15:00Z",
              "versions": [
                {
                  "version": "1.2.0", {{extraVersion}}
                  "prerelease": false,
                  "deprecated": false,
                  "deprecation": null,
                  "targets": [{{targets}}],
                  "minCli": { "claude": "2.0" },
                  "publishedAt": "2026-11-20T02:00:00Z",
                  "packages": [
                    { "cli": "claude", "url": "https://github.com/o/r/releases/download/pr-check%401.2.0/pr-check-1.2.0-claude.zip", "sha256": "{{Sha}}", "size": 2048 }{{packages}}
                  ]
                },
                {
                  "version": "1.3.0",
                  "prerelease": false,
                  "deprecated": true,
                  "deprecation": { "reason": "請改用 1.3.1", "deprecatedAt": "2026-12-20T03:00:00Z" },
                  "targets": ["claude"],
                  "minCli": {},
                  "publishedAt": "2026-12-04T08:15:00Z",
                  "packages": [
                    { "cli": "claude", "url": "https://github.com/o/r/releases/download/pr-check%401.3.0/pr-check-1.3.0-claude.zip", "sha256": "{{Sha}}", "size": 2112 }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static IndexReadResult Read(string json) => RegistryIndexReader.Read(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Reads_a_valid_index()
    {
        var result = Read(Valid());

        Assert.Null(result.Error);
        var skill = result.Catalog!.Find("pr-check")!;
        Assert.Equal("@example-org/dev-team-a", skill.Owner);
        Assert.Equal(2, skill.Versions.Count);
        var v = skill.Versions[0];
        Assert.Equal("2.0", v.MinCliFor(CliTarget.Claude));
        Assert.Null(v.MinCliFor(CliTarget.Codex));
        Assert.True(v.IsGa);
        Assert.Equal(2048, v.Package(CliTarget.Claude)!.Size);
        Assert.True(skill.Versions[1].Deprecated);
        Assert.Equal("請改用 1.3.1", skill.Versions[1].Deprecation!.Reason);
        Assert.Null(result.Catalog.Find("other"));
        Assert.NotNull(skill.Find(Catalogs.S("1.3.0")));
    }

    [Fact]
    public void Reads_the_003_contract_example_structure()
    {
        // 003 index.md 範例的 sha256 以「…」省略；換成合法值後必須可讀
        var md = File.ReadAllText(RepoPaths.Combine("specs", "003-registry-ci-gate", "contracts", "index.md"));
        var json = Regex.Match(md, "```json\\s*(\\{.*?\\})\\s*```", RegexOptions.Singleline).Groups[1].Value.Replace("\"…\"", $"\"{Sha}\"", StringComparison.Ordinal);
        // 範例每個版本只列 claude 一筆 packages（見 index.md 的說明），targets 改成只有 claude 以符合不變條件
        json = json.Replace("\"targets\": [\"claude\", \"codex\", \"antigravity\"]", "\"targets\": [\"claude\"]", StringComparison.Ordinal);

        Assert.Null(Read(json).Error);
    }

    [Fact]
    public void Newer_minor_schema_and_unknown_fields_are_accepted() =>
        Assert.Null(Read(Valid("1.1", "\"future\": { \"x\": 1 },", "\"signature\": \"abc\",")).Error);

    [Theory]
    [InlineData("2.0")]
    [InlineData("0.9")]
    [InlineData("1")]
    [InlineData("1.")]
    [InlineData("1.abc")]
    [InlineData("1.01")]
    [InlineData("01.0")]
    [InlineData("1.0.0")]
    [InlineData("1.-1")]
    public void Unsupported_major_is_rejected(string schemaVersion) =>
        Assert.Contains("不支援", Read(Valid(schemaVersion)).Error, StringComparison.Ordinal);

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{ \"schemaVersion\": 1 }")]
    public void Malformed_documents_are_rejected(string json) => Assert.NotNull(Read(json).Error);

    [Fact]
    public void Non_utf8_is_rejected() => Assert.NotNull(RegistryIndexReader.Read([0xFF, 0xFE, 0x00]).Error);

    [Theory]
    [InlineData("\"sha256\": \"" + Sha + "\"", "\"sha256\": \"ABC\"")]
    [InlineData("\"size\": 2048", "\"size\": 0")]
    [InlineData("\"size\": 2048", "\"size\": \"2048\"")]
    [InlineData("\"version\": \"1.2.0\"", "\"version\": \"1.2\"")]
    [InlineData("\"version\": \"1.2.0\"", "\"version\": \"1.2.0+build\"")]
    [InlineData("\"name\": \"pr-check\"", "\"name\": \"PR Check\"")]
    [InlineData("\"stale\": false", "\"stale\": \"no\"")]
    [InlineData("\"owner\": \"@example-org/dev-team-a\",", "")]
    [InlineData("\"deprecation\": null,", "\"deprecation\": 1,")]
    [InlineData("\"minCli\": { \"claude\": \"2.0\" }", "\"minCli\": { \"claude\": 2 }")]
    [InlineData("\"minCli\": { \"claude\": \"2.0\" }", "\"minCli\": []")]
    [InlineData("\"publishedAt\": \"2026-11-20T02:00:00Z\",", "")]
    public void Missing_or_wrongly_typed_fields_are_rejected(string from, string to)
    {
        var json = Valid();
        var index = json.IndexOf(from, StringComparison.Ordinal);
        Assert.True(index >= 0, from);

        Assert.NotNull(Read(json[..index] + to + json[(index + from.Length)..]).Error);
    }

    [Fact]
    public void Packages_must_match_targets() =>
        Assert.Contains("packages 與 targets 不一致", Read(Valid(targets: "\"claude\", \"codex\"")).Error, StringComparison.Ordinal);

    [Fact]
    public void Duplicate_package_cli_is_rejected() =>
        Assert.NotNull(Read(Valid(packages: $$""", { "cli": "claude", "url": "https://x/y.zip", "sha256": "{{Sha}}", "size": 1 }""")).Error);

    [Fact]
    public void Unknown_cli_is_rejected() => Assert.NotNull(Read(Valid(targets: "\"claude\", \"cursor\"")).Error);
}
