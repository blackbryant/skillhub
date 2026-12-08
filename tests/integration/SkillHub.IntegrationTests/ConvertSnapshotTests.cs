using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T027：每種 CLI 的輸出與人工審查過的快照逐位元組相同（FR-012、SC-001）。快照不會被測試自動接受。
public sealed class ConvertSnapshotTests : IDisposable
{
    private readonly string _output = Path.Combine(Path.GetTempPath(), "skillhub-convert-" + Guid.NewGuid().ToString("N"));

    public static TheoryData<string, string> Samples => new()
    {
        { "full-example", "examples/skill-format/full-example" },
        { "pr-check", "Fixtures/seed/pr-check" },
        { "log-redact", "Fixtures/seed/log-redact" },
        { "gherkin-to-tests", "Fixtures/seed/gherkin-to-tests" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void Output_matches_reviewed_snapshot(string sample, string source)
    {
        var run = ConvertRunner.Run(source, _output);
        Assert.True(run.ExitCode == 0, run.Stdout + run.Stderr);

        var snapshot = Path.Combine(CliRunner.BaseDirectory, "Snapshots", "convert", sample);
        var actual = DirectoryHash.Of(_output);
        var expected = DirectoryHash.Of(snapshot);
        if (!expected.SequenceEqual(actual))
        {
            // 供人工審查：不覆寫快照（FR-012）
            var review = Path.Combine(CliRunner.BaseDirectory, "SnapshotReview", "convert", sample);
            if (Directory.Exists(review))
            {
                Directory.Delete(review, recursive: true);
            }

            CopyDirectory(_output, review);
            Assert.Fail($"輸出與快照不同（實際輸出已寫到 {review}，審查後再手動更新 Snapshots/convert/{sample}）\n預期：\n{string.Join('\n', expected)}\n實際：\n{string.Join('\n', actual)}");
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_output))
        {
            Directory.Delete(_output, recursive: true);
        }
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
