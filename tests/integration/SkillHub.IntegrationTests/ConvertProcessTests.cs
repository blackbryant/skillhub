using System.Security.Cryptography;
using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T028：子程序執行 skillhub convert（US1-AS1、US1-AS6、SC-004）
public sealed class ConvertProcessTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "skillhub-convert-" + Guid.NewGuid().ToString("N"));

    private string Out(string name) => Path.Combine(_root, name);

    [Fact]
    public void Converts_full_example_to_every_declared_cli_and_lists_files()
    {
        var run = ConvertRunner.Run("examples/skill-format/full-example", Out("all"));

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("OK    examples/skill-format/full-example/SKILL.md  pr-check 1.2.0", run.Stdout);
        foreach (var line in new[]
        {
            "claude  .claude/skills/pr-check/SKILL.md",
            ".claude/skills/pr-check/scripts/check.ps1",
            "codex  .agents/skills/pr-check/SKILL.md",
            ".skillhub/agents-md/pr-check.md",
            "antigravity  .agents/skills/pr-check/SKILL.md",
            "最低版本：claude 2.0、codex 0.40、antigravity 1.2",
            "WARN SH-W213 scripts (第 8 行)",
        })
        {
            Assert.Contains(line, run.Stdout);
        }

        Assert.Equal(
            [
                ".agents/skills/pr-check/SKILL.md",
                ".agents/skills/pr-check/scripts/check.ps1",
                ".claude/skills/pr-check/SKILL.md",
                ".claude/skills/pr-check/scripts/check.ps1",
                ".skillhub/agents-md/pr-check.md",
            ],
            DirectoryHash.Files(Out("all")));
        Assert.Equal(string.Empty, run.Stderr);
    }

    [Fact]
    public void Target_claude_outputs_only_claude()
    {
        var run = ConvertRunner.Run("examples/skill-format/full-example", Out("claude"), "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.All(DirectoryHash.Files(Out("claude")), f => Assert.StartsWith(".claude/", f));
    }

    [Fact]
    public void Codex_and_antigravity_runs_produce_identical_agent_skill()
    {
        Assert.Equal(0, ConvertRunner.Run("examples/skill-format/full-example", Out("codex"), "--target", "codex").ExitCode);
        Assert.Equal(0, ConvertRunner.Run("examples/skill-format/full-example", Out("antigravity"), "--target", "antigravity").ExitCode);

        foreach (var file in new[] { "SKILL.md", "scripts/check.ps1" })
        {
            var codex = Path.Combine(Out("codex"), ".agents", "skills", "pr-check", file);
            var antigravity = Path.Combine(Out("antigravity"), ".agents", "skills", "pr-check", file);
            Assert.Equal(SHA256.HashData(File.ReadAllBytes(codex)), SHA256.HashData(File.ReadAllBytes(antigravity)));
        }

        Assert.False(Directory.Exists(Path.Combine(Out("antigravity"), ".skillhub")));
    }

    [Fact]
    public void Claude_shell_fails_for_claude_with_every_line_and_succeeds_for_others()
    {
        var claude = ConvertRunner.Run("Fixtures/convert/claude-shell", Out("shell-claude"), "--target", "claude");
        var others = ConvertRunner.Run("Fixtures/convert/claude-shell", Out("shell-others"), "--target", "codex,antigravity");

        Assert.Equal(20, claude.ExitCode);
        Assert.Contains("ERROR SH-E212 （指令內容） (第 10 行): claude：指令內容第 10、12、15 行", claude.Stdout);
        Assert.Contains("ERROR SH-E212 （指令內容） (第 18 行)", claude.Stdout);
        Assert.False(Directory.Exists(Out("shell-claude")));
        Assert.Equal(0, others.ExitCode);
    }

    [Fact]
    public void Removed_cli_name_is_a_usage_error()
    {
        var run = ConvertRunner.Run("examples/skill-format/full-example", Out("bad"), "--target", "gemini"); // skillhub-allow-gemini: 舊名是參數錯誤

        Assert.Equal(64, run.ExitCode);
        Assert.StartsWith("SH-E190", run.Stderr);
        Assert.Equal(string.Empty, run.Stdout);
        Assert.False(Directory.Exists(Out("bad")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
