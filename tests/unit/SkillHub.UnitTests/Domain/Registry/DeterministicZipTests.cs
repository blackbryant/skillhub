using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T081：固定輸入（中文檔名、子資料夾、空檔）的 zip sha256 等於寫死的期望值（Windows／Linux CI 都跑，SC-004）
public class DeterministicZipTests
{
    /// <summary>
    /// 由這個測試第一次在 Windows 產生後寫死；Linux CI 必須得到相同的值。
    /// 改動 zip 格式（等同改變所有已發佈套件的 sha256）時才更新。
    /// </summary>
    private const string ExpectedSha256 = "6908d097afb6994927e3a54df2ae8a78b21cd69c7d289d4fbbd72b530d69be97";

    private static (string, byte[])[] Fixture() =>
    [
        (".claude/skills/pr-check/SKILL.md", Encoding.UTF8.GetBytes("---\nname: pr-check\n---\n提交 PR 前檢查\n")),
        (".claude/skills/pr-check/scripts/check.ps1", Encoding.UTF8.GetBytes("Write-Output 'ok'\n")),
        (".claude/skills/pr-check/說明/空檔.txt", []),
    ];

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public void Sha256_is_fixed_across_platforms() => Assert.Equal(ExpectedSha256, Sha(DeterministicZip.Create(Fixture())));

    [Fact]
    public void Input_order_does_not_matter() =>
        Assert.Equal(DeterministicZip.Create(Fixture()), DeterministicZip.Create(Fixture().Reverse()));

    [Fact]
    public void Archive_is_readable_and_follows_rules()
    {
        using var archive = new ZipArchive(new MemoryStream(DeterministicZip.Create(Fixture())), ZipArchiveMode.Read);
        Assert.Equal(
            [".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1", ".claude/skills/pr-check/說明/空檔.txt"],
            archive.Entries.Select(e => e.FullName));
        Assert.Equal("", archive.Comment);
        foreach (var entry in archive.Entries)
        {
            Assert.False(entry.FullName.EndsWith('/'));
            Assert.Equal(new DateTime(1980, 1, 1, 0, 0, 0), entry.LastWriteTime.DateTime);
            Assert.Equal(0, entry.ExternalAttributes);
            Assert.Equal(entry.Length, entry.CompressedLength);
            Assert.Equal("", entry.Comment);
        }

        using var reader = new StreamReader(archive.GetEntry(".claude/skills/pr-check/SKILL.md")!.Open(), Encoding.UTF8);
        Assert.Equal("---\nname: pr-check\n---\n提交 PR 前檢查\n", reader.ReadToEnd());
    }

    [Theory]
    [InlineData("")]
    [InlineData("/abs.txt")]
    [InlineData("a/../b.txt")]
    [InlineData("a\\b.txt")]
    [InlineData("dir/")]
    public void Rejects_bad_paths(string path) =>
        Assert.Throws<ArgumentException>(() => DeterministicZip.Create([(path, [1])]));

    [Fact]
    public void Rejects_duplicate_paths() =>
        Assert.Throws<ArgumentException>(() => DeterministicZip.Create([("a.txt", [1]), ("a.txt", [2])]));

    [Fact]
    public void Crc32_matches_known_value() =>
        Assert.Equal(0xCBF43926u, DeterministicZip.Crc32(Encoding.ASCII.GetBytes("123456789")));
}
