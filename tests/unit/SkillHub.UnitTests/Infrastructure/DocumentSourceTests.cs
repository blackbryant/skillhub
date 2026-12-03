using System.Text;
using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.Infrastructure;

// 006 T008：記憶體內讀取與原始內容狀態（data-model DocumentReadResult、FR-004、Edge Cases）
public sealed class DocumentSourceTests : IDisposable
{
    private const string Valid = "---\nname: demo\nversion: 1.0.0\ndescription: 示範\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n---\n# 指令\n內容\n";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sh006-ut-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly FileSkillDocumentReader _reader = new();

    public DocumentSourceTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    public static TheoryData<string, byte[]> Samples() => new()
    {
        { "valid", Encoding.UTF8.GetBytes(Valid) },
        { "bom", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Valid)] },
        { "empty", [] },
        { "utf16", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Valid)] },
        { "big5-like", [0x2D, 0x2D, 0x2D, 0x0A, 0xA4, 0xA4, 0xA4, 0xE5, 0x0A] },
        { "no-frontmatter", Encoding.UTF8.GetBytes("# 只有指令\n") },
        { "broken-yaml", Encoding.UTF8.GetBytes("---\nname: [a\n---\n內容\n") },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task In_memory_read_matches_file_read(string label, byte[] bytes)
    {
        var path = Path.Combine(_dir, label + ".md");
        await File.WriteAllBytesAsync(path, bytes);

        var fromFile = await _reader.ReadAsync(SkillSource.ForFile(path), CancellationToken.None);
        var inMemory = _reader.Read(bytes);

        Assert.Equal(Describe(fromFile), Describe(inMemory));
        Assert.Equal(fromFile.SourceStatus, inMemory.SourceStatus);
        Assert.Equal(fromFile.SourceText, inMemory.SourceText);
        Assert.Equal(fromFile.Document is null, inMemory.Document is null);
    }

    [Fact]
    public void Utf8_text_is_kept_without_bom()
    {
        var result = _reader.Read([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Valid)]);

        Assert.Equal(SourceStatus.Ok, result.SourceStatus);
        Assert.Equal(Valid, result.SourceText);
    }

    [Fact]
    public void Failed_utf8_documents_still_keep_their_text()
    {
        var text = "# 只有指令\n";
        var result = _reader.Read(Encoding.UTF8.GetBytes(text));

        Assert.Null(result.Document);
        Assert.Equal(SourceStatus.Ok, result.SourceStatus);
        Assert.Equal(text, result.SourceText);
    }

    [Fact]
    public void Empty_file_has_empty_text_and_e101()
    {
        var result = _reader.Read([]);

        Assert.Equal(SourceStatus.Empty, result.SourceStatus);
        Assert.Equal("", result.SourceText);
        Assert.Equal(ErrorCodes.FileUnreadable, Assert.Single(result.Issues).Code);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x2D, 0x00 })]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x2D })]
    [InlineData(new byte[] { 0x2D, 0x2D, 0x2D, 0x0A, 0xA4, 0xA4 })]
    public void Non_utf8_has_no_text_and_e102(byte[] bytes)
    {
        var result = _reader.Read(bytes);

        Assert.Equal(SourceStatus.NotUtf8, result.SourceStatus);
        Assert.Null(result.SourceText);
        Assert.Equal(ErrorCodes.NotUtf8, Assert.Single(result.Issues).Code);
    }

    [Fact]
    public async Task Missing_file_is_unreadable()
    {
        var result = await _reader.ReadAsync(SkillSource.ForFile(Path.Combine(_dir, "nope.md")), CancellationToken.None);

        Assert.Equal(SourceStatus.Unreadable, result.SourceStatus);
        Assert.Null(result.SourceText);
    }

    private static string Describe(DocumentReadResult r) =>
        string.Join("; ", r.Issues.Select(i => $"{i.Code} {i.Field} L{i.Line} {i.Message}"));
}
