using System.Text;
using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Registry;

// T064：reason 空白、指向未發佈版本、刪除既有紀錄、修改既有紀錄、重複 → SH-E314（FR-019 不可撤銷）；只新增 → 通過
public class DeprecationLedgerTests
{
    private static readonly Func<string, string, bool> Published = (name, version) => name == "pr-check" && version is "1.2.0" or "1.3.0";

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static byte[] File(params Deprecation[] entries) => DeprecationLedger.Serialize(entries);

    [Fact]
    public void Missing_file_is_empty_ledger()
    {
        var ledger = DeprecationLedger.Parse(null, out var issues);
        Assert.Empty(issues);
        Assert.Same(DeprecationLedger.Empty, ledger);
    }

    [Fact]
    public void Parses_entries_with_line_numbers()
    {
        var text = "{\n  \"schemaVersion\": \"1.0\",\n  \"deprecations\": [\n    {\n      \"name\": \"pr-check\",\n      \"version\": \"1.3.0\",\n      \"reason\": \"請改用 1.3.1\",\n      \"deprecatedAt\": \"2026-12-20T03:00:00Z\"\n    }\n  ]\n}\n";
        var ledger = DeprecationLedger.Parse(Utf8(text), out var issues);
        Assert.Empty(issues);
        var entry = Assert.Single(ledger!.Entries);
        Assert.Equal("pr-check@1.3.0", entry.Key);
        Assert.Equal(4, entry.Line);
        Assert.NotNull(ledger.Find("pr-check", "1.3.0"));
    }

    [Fact]
    public void Adding_an_entry_passes() =>
        Assert.Empty(DeprecationLedger.ValidateChange(
            File(IndexSamples.Deprecated("pr-check", "1.2.0")),
            File(IndexSamples.Deprecated("pr-check", "1.2.0"), IndexSamples.Deprecated("pr-check", "1.3.0")),
            Published));

    [Fact]
    public void Creating_the_file_passes() =>
        Assert.Empty(DeprecationLedger.ValidateChange(null, File(IndexSamples.Deprecated("pr-check", "1.3.0")), Published));

    [Fact]
    public void Blank_reason_fails()
    {
        var issue = Assert.Single(DeprecationLedger.ValidateChange(null, File(IndexSamples.Deprecated("pr-check", "1.3.0", reason: "   ")), Published));
        Assert.Equal(ErrorCodes.InvalidDeprecation, issue.Code);
        Assert.Equal(DeprecationLedger.FilePath, issue.File);
        Assert.True(issue.Line > 0);
    }

    [Fact]
    public void Unpublished_version_fails()
    {
        var issue = Assert.Single(DeprecationLedger.ValidateChange(null, File(IndexSamples.Deprecated("pr-check", "9.9.9")), Published));
        Assert.Equal(ErrorCodes.InvalidDeprecation, issue.Code);
        Assert.Contains("pr-check@9.9.9", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Removing_an_entry_fails()
    {
        var issue = Assert.Single(DeprecationLedger.ValidateChange(
            File(IndexSamples.Deprecated("pr-check", "1.2.0")),
            File(),
            Published));
        Assert.Equal(ErrorCodes.InvalidDeprecation, issue.Code);
        Assert.Contains("不可撤銷", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Deleting_the_file_fails() =>
        Assert.Equal(ErrorCodes.InvalidDeprecation, Assert.Single(DeprecationLedger.ValidateChange(File(IndexSamples.Deprecated("pr-check", "1.2.0")), null, Published)).Code);

    [Fact]
    public void Modifying_an_entry_fails()
    {
        var issue = Assert.Single(DeprecationLedger.ValidateChange(
            File(IndexSamples.Deprecated("pr-check", "1.2.0", reason: "原因 A")),
            File(IndexSamples.Deprecated("pr-check", "1.2.0", reason: "原因 B")),
            Published));
        Assert.Contains("不可修改", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_entry_fails()
    {
        var issue = Assert.Single(DeprecationLedger.ValidateChange(null, File(IndexSamples.Deprecated("pr-check", "1.3.0"), IndexSamples.Deprecated("pr-check", "1.3.0")), Published));
        Assert.Contains("重複", issue.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"deprecations\": []}")]
    [InlineData("{\"schemaVersion\": \"1.0\"}")]
    [InlineData("{\"schemaVersion\": \"1.0\", \"deprecations\": [{\"name\": \"pr-check\", \"version\": \"1.3.0\", \"reason\": \"r\", \"deprecatedAt\": \"2026-12-20\"}]}")]
    [InlineData("{\"schemaVersion\": \"1.0\", \"deprecations\": [{\"name\": \"PR\", \"version\": \"1.3.0\", \"reason\": \"r\", \"deprecatedAt\": \"2026-12-20T03:00:00Z\"}]}")]
    public void Malformed_file_fails(string text)
    {
        var issues = DeprecationLedger.ValidateChange(null, Utf8(text), Published);
        Assert.NotEmpty(issues);
        Assert.All(issues, i => Assert.Equal(ErrorCodes.InvalidDeprecation, i.Code));
    }
}
