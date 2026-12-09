using System.Text;
using System.Text.Json;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Registry.Index;
using static SkillHub.UnitTests.TestSupport.IndexSamples;

namespace SkillHub.UnitTests.Domain.Registry;

// T066：同一輸入序列化兩次位元組相同、UTF-8 無 BOM、LF、2 格縮排、中文原樣
public class IndexSerializerTests
{
    private static RegistryIndex Sample() =>
        IndexBuilder.Build(
            [Record("pr-check", "1.2.0", "2026-11-20T02:00:00Z", description: "提交 PR 前執行編譯"), Record("pr-check", "1.3.0")],
            Ledger(Deprecated("pr-check", "1.3.0", reason: "腳本會刪除錯誤的暫存資料夾，請改用 1.3.1")),
            new DateOnly(2026, 12, 4),
            UrlBase);

    [Fact]
    public void Same_input_gives_identical_bytes() =>
        Assert.Equal(IndexSerializer.Serialize(Sample()), IndexSerializer.Serialize(Sample()));

    [Fact]
    public void Encoding_and_layout()
    {
        var bytes = IndexSerializer.Serialize(Sample());
        Assert.False(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.EndsWith("}\n", text, StringComparison.Ordinal);
        Assert.False(text.EndsWith("\n\n", StringComparison.Ordinal));
        Assert.StartsWith("{\n  \"schemaVersion\": \"1.0\",\n  \"asOf\": \"2026-12-04\",\n  \"staleAfterDays\": 180,\n", text, StringComparison.Ordinal);
        Assert.Contains("腳本會刪除錯誤的暫存資料夾", text, StringComparison.Ordinal);
        Assert.Contains("pr-check%401.3.0", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Version_fields_follow_contract_order()
    {
        using var document = JsonDocument.Parse(IndexSerializer.Serialize(Sample()));
        var skill = document.RootElement.GetProperty("skills")[0];
        Assert.Equal(["name", "description", "owner", "stale", "allDeprecated", "lastPublishedAt", "versions"], skill.EnumerateObject().Select(p => p.Name));
        var versions = skill.GetProperty("versions");
        Assert.Equal(["version", "prerelease", "deprecated", "deprecation", "targets", "minCli", "publishedAt", "packages"], versions[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonValueKind.Null, versions[0].GetProperty("deprecation").ValueKind);
        Assert.Equal("2026-12-20T03:00:00Z", versions[1].GetProperty("deprecation").GetProperty("deprecatedAt").GetString());
        Assert.Equal(["claude", "codex", "antigravity"], versions[0].GetProperty("targets").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal("提交 PR 前執行編譯", skill.GetProperty("description").GetString());
    }

    [Fact]
    public void Empty_registry()
    {
        var text = Encoding.UTF8.GetString(IndexSerializer.Serialize(new RegistryIndex(new DateOnly(2026, 12, 4), [])));
        Assert.Equal("{\n  \"schemaVersion\": \"1.0\",\n  \"asOf\": \"2026-12-04\",\n  \"staleAfterDays\": 180,\n  \"skills\": []\n}\n", text);
    }
}
