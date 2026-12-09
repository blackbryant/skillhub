using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T039：quickstart §3，不合格時拒絕且不留半成品（US2、SC-003、FR-001）。
// 「寫入途中失敗」需要注入失敗，由 UT AtomicOutputWriterTests 對每一步注入涵蓋。
public sealed class ConvertAtomicityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-atomic-" + Guid.NewGuid().ToString("N"));

    public static TheoryData<string, string[], string> RejectedCases()
    {
        var data = new TheoryData<string, string[], string>();
        foreach (var dir in Directory.EnumerateDirectories(CliRunner.Fixture("invalid")).Order(StringComparer.Ordinal))
        {
            data.Add("Fixtures/invalid/" + Path.GetFileName(dir), [], "SH-E1");
        }

        data.Add("Fixtures/seed/log-redact", ["--target", "codex"], "SH-E210");
        data.Add("Fixtures/convert/claude-shell", ["--target", "claude"], "SH-E212");
        data.Add("Fixtures/convert/claude-hooks", ["--target", "claude"], "SH-E212");
        data.Add("Fixtures/convert/marker-conflict", ["--target", "codex"], "SH-E213");
        return data;
    }

    [Theory]
    [MemberData(nameof(RejectedCases))]
    public void Rejected_skill_leaves_empty_output_missing(string source, string[] extra, string code)
    {
        var output = Path.Combine(_root, "out");

        var run = ConvertRunner.Run(source, output, extra);

        Assert.Equal(20, run.ExitCode);
        Assert.Contains("ERROR " + code, run.Stdout);
        Assert.False(Directory.Exists(output), "全部失敗時不應建立 --out");
    }

    [Theory]
    [MemberData(nameof(RejectedCases))]
    public void Rejected_skill_leaves_old_output_byte_identical(string source, string[] extra, string code)
    {
        var output = SeedOldOutput();
        var before = DirectoryHash.Of(output);

        var run = ConvertRunner.Run(source, output, extra);

        Assert.Equal(20, run.ExitCode);
        Assert.Contains("ERROR " + code, run.Stdout);
        Assert.Equal(before, DirectoryHash.Of(output));
    }

    [Fact]
    public void Mixed_batch_converts_the_valid_ones_only()
    {
        var output = Path.Combine(_root, "mixed");

        var run = ConvertRunner.Run("Fixtures/convert/mixed-batch", output);

        Assert.Equal(20, run.ExitCode);
        Assert.Contains("轉換 3 份 Skill：2 成功、1 失敗", run.Stdout);
        var files = DirectoryHash.Files(output);
        Assert.Contains(files, f => f.StartsWith(".claude/skills/batch-one/", StringComparison.Ordinal));
        Assert.Contains(files, f => f.StartsWith(".claude/skills/batch-three/", StringComparison.Ordinal));
        Assert.DoesNotContain(files, f => f.Contains("batch-two", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_names_fail_and_the_unique_one_converts()
    {
        var output = Path.Combine(_root, "dup");

        var run = ConvertRunner.Run("Fixtures/convert/duplicate-names", output);

        Assert.Equal(20, run.ExitCode);
        Assert.Equal(2, run.Stdout.Split("ERROR SH-E211").Length - 1);
        Assert.All(DirectoryHash.Files(output), f => Assert.Contains("unique-name", f));
    }

    [Fact]
    public void Output_inside_source_is_rejected_in_both_states()
    {
        var source = CopySkill("pr-check");
        var inside = Path.Combine(source, "out");

        var empty = ConvertRunner.Run(source, inside);
        Assert.Equal(20, empty.ExitCode);
        Assert.Contains("ERROR SH-E214", empty.Stdout);
        Assert.Contains("轉換 1 份 Skill：0 成功、1 失敗", empty.Stdout);
        Assert.False(Directory.Exists(inside));

        Directory.CreateDirectory(inside);
        File.WriteAllText(Path.Combine(inside, "keep.txt"), "old");
        var before = DirectoryHash.Of(source);
        var withOld = ConvertRunner.Run(source, Path.Combine(_root, "elsewhere", "..", Path.GetFileName(source), "out"));
        Assert.Equal(20, withOld.ExitCode);
        Assert.Contains("ERROR SH-E214", withOld.Stdout);
        Assert.Equal(before, DirectoryHash.Of(source));
    }

    [Fact]
    public void Output_that_is_an_existing_file_is_rejected()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "file.txt");
        File.WriteAllText(file, "keep");

        var run = ConvertRunner.Run("Fixtures/seed/pr-check", file);

        Assert.Equal(20, run.ExitCode);
        Assert.Contains("ERROR SH-E214", run.Stdout);
        Assert.Equal("keep", File.ReadAllText(file));
    }

    [SymlinkFact]
    public void Output_through_a_symlink_into_source_is_rejected()
    {
        var source = CopySkill("pr-check");
        var link = Path.Combine(_root, "link");
        Directory.CreateSymbolicLink(link, source);
        var before = DirectoryHash.Of(source);

        var run = ConvertRunner.Run(source, Path.Combine(link, "out"));

        Assert.Equal(20, run.ExitCode);
        Assert.Contains("ERROR SH-E214", run.Stdout);
        Assert.Equal(before, DirectoryHash.Of(source));
    }

    [Theory]
    [InlineData("copilot")]
    [InlineData("gemini")] // skillhub-allow-gemini: 舊名是參數錯誤
    public void Unknown_target_is_a_usage_error_and_creates_nothing(string target)
    {
        var output = Path.Combine(_root, "usage");

        var run = ConvertRunner.Run("Fixtures/seed/pr-check", output, "--target", target);

        Assert.Equal(64, run.ExitCode);
        Assert.StartsWith("SH-E190", run.Stderr);
        Assert.False(Directory.Exists(output));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string SeedOldOutput()
    {
        var output = Path.Combine(_root, "old");
        Assert.Equal(0, ConvertRunner.Run("examples/skill-format/full-example", output).ExitCode);
        Assert.Equal(0, ConvertRunner.Run("Fixtures/seed/log-redact", output).ExitCode);
        File.WriteAllText(Path.Combine(output, "README.md"), "使用者自己的檔案");
        return output;
    }

    private string CopySkill(string name)
    {
        var from = CliRunner.Fixture(Path.Combine("seed", name));
        var to = Path.Combine(_root, "src-" + name);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }
}
