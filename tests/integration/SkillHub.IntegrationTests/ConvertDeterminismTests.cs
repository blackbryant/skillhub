using System.Text;
using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T045：同一來源的 LF、CRLF、BOM＋CRLF 變體各轉兩次，輸出逐位元組相同且等於快照（US3-AS1、AS2、SC-002）。
// 變體在測試中即時產生，不 commit CRLF 檔；只改 SKILL.md，腳本照原樣複製。
public sealed class ConvertDeterminismTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-determinism-" + Guid.NewGuid().ToString("N"));

    public static TheoryData<string, string, string> Variants()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var (sample, source) in new[]
        {
            ("full-example", "examples/skill-format/full-example"),
            ("pr-check", "Fixtures/seed/pr-check"),
            ("log-redact", "Fixtures/seed/log-redact"),
            ("gherkin-to-tests", "Fixtures/seed/gherkin-to-tests"),
        })
        {
            foreach (var variant in new[] { "lf", "crlf", "bom-crlf" })
            {
                data.Add(sample, source, variant);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void Every_variant_converts_to_the_snapshot_twice(string sample, string source, string variant)
    {
        var copy = CopyWithLineEndings(Path.Combine(CliRunner.BaseDirectory, source), Path.Combine(_root, "src", Path.GetFileName(source)), variant);
        var expected = DirectoryHash.Of(Path.Combine(CliRunner.BaseDirectory, "Snapshots", "convert", sample));
        Assert.NotEmpty(expected);

        for (var run = 1; run <= 2; run++)
        {
            var output = Path.Combine(_root, $"out-{run}");
            var result = ConvertRunner.Run(copy, output);
            Assert.True(result.ExitCode == 0, result.Stdout + result.Stderr);
            Assert.Equal(expected, DirectoryHash.Of(output));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string CopyWithLineEndings(string from, string to, string variant)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (Path.GetFileName(file) != "SKILL.md")
            {
                File.Copy(file, target);
                continue;
            }

            var text = File.ReadAllText(file, new UTF8Encoding(false)).Replace("\r\n", "\n");
            Assert.DoesNotContain('\r', text);
            if (variant != "lf")
            {
                text = text.Replace("\n", "\r\n");
            }

            File.WriteAllBytes(target, variant == "bom-crlf" ? [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text));
        }

        return to;
    }
}
