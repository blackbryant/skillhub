using System.Text;
using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Registry;

// T063：contracts/registry-files.md §7 序列化與反序列化往返；publishedAt 只到秒、UTC Z；packages 依 cli 排序
public class ReleaseRecordTests
{
    [Fact]
    public void Serializes_fields_in_contract_order()
    {
        var json = Encoding.UTF8.GetString(ReleaseRecordSerializer.Serialize(IndexSamples.Record("pr-check", "1.3.0")));
        using var document = JsonDocument.Parse(json);
        Assert.Equal(
            ["schemaVersion", "name", "version", "prerelease", "description", "owner", "targets", "minCli", "publishedAt", "source", "publishedBy", "packages", "warnings", "tool"],
            document.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("1.0", document.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal(["tag", "commit"], document.RootElement.GetProperty("source").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["cli", "file", "sha256", "size"], document.RootElement.GetProperty("packages")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void Round_trips()
    {
        var record = IndexSamples.Record("pr-check", "2.0.0-rc.1") with
        {
            Warnings = [new ReleaseWarning("SH-W304", "codex 的 AGENTS.md 備援方式不提供腳本")],
        };
        var bytes = ReleaseRecordSerializer.Serialize(record);
        var parsed = ReleaseRecordSerializer.Parse(bytes, out var error);

        Assert.Null(error);
        Assert.NotNull(parsed);
        Assert.Equal(bytes, ReleaseRecordSerializer.Serialize(parsed));
        Assert.True(parsed.Prerelease);
        Assert.Equal("pr-check@2.0.0-rc.1", parsed.Tag);
        Assert.Equal("SH-W304", Assert.Single(parsed.Warnings).Code);
    }

    [Fact]
    public void PublishedAt_is_utc_to_the_second()
    {
        var at = new DateTimeOffset(2026, 12, 4, 16, 15, 7, 987, TimeSpan.FromHours(8));
        var record = IndexSamples.Record("pr-check", "1.3.0") with { PublishedAt = DeterministicJson.TruncateToSeconds(at) };
        var json = Encoding.UTF8.GetString(ReleaseRecordSerializer.Serialize(record));
        Assert.Contains("\"publishedAt\": \"2026-12-04T08:15:07Z\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Packages_are_sorted_by_cli()
    {
        var record = IndexSamples.Record("pr-check", "1.3.0");
        record = record with { Packages = record.Packages.Reverse().ToList() };
        using var document = JsonDocument.Parse(ReleaseRecordSerializer.Serialize(record));
        Assert.Equal(["antigravity", "claude", "codex"], document.RootElement.GetProperty("packages").EnumerateArray().Select(p => p.GetProperty("cli").GetString()));
    }

    [Fact]
    public void Output_is_utf8_without_bom_lf_and_keeps_chinese()
    {
        var bytes = ReleaseRecordSerializer.Serialize(IndexSamples.Record("pr-check", "1.3.0", description: "提交 PR 前檢查"));
        Assert.False(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.EndsWith("}\n", text, StringComparison.Ordinal);
        Assert.Contains("提交 PR 前檢查", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"schemaVersion\":\"2.0\"}")]
    public void Invalid_documents_are_rejected(string text)
    {
        Assert.Null(ReleaseRecordSerializer.Parse(Encoding.UTF8.GetBytes(text), out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Bad_sha256_is_rejected()
    {
        var json = Encoding.UTF8.GetString(ReleaseRecordSerializer.Serialize(IndexSamples.Record("pr-check", "1.3.0", targets: [CliTarget.Claude])));
        var sha = IndexSamples.Sha("pr-check@1.3.0/claude");
        var broken = json.Replace(sha, sha.ToUpperInvariant(), StringComparison.Ordinal);
        Assert.Null(ReleaseRecordSerializer.Parse(Encoding.UTF8.GetBytes(broken), out _));
    }

    [Fact]
    public void PublishedAt_with_offset_is_rejected()
    {
        var json = Encoding.UTF8.GetString(ReleaseRecordSerializer.Serialize(IndexSamples.Record("pr-check", "1.3.0")))
            .Replace("2026-12-04T08:15:00Z", "2026-12-04T16:15:00+08:00", StringComparison.Ordinal);
        Assert.Null(ReleaseRecordSerializer.Parse(Encoding.UTF8.GetBytes(json), out _));
    }
}
