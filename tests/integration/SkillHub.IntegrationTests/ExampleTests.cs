using System.Text.Json;
using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// T052：FR-010 完整範例（含全部選填欄位）必須通過
public class ExampleTests
{
    [Fact]
    public void Full_example_passes_with_all_optional_fields()
    {
        var run = CliRunner.Run("validate", "examples/skill-format/full-example", "--ci");

        Assert.Equal(0, run.ExitCode);
        using var json = JsonDocument.Parse(run.Stdout);
        var result = json.RootElement.GetProperty("results")[0];
        Assert.Empty(result.GetProperty("warnings").EnumerateArray());
        var skill = result.GetProperty("skill");
        Assert.Equal("pr-check", skill.GetProperty("name").GetString());
        Assert.Equal(new[] { "claude", "codex", "antigravity" }, skill.GetProperty("minCli").EnumerateObject().Select(p => p.Name));
        Assert.Equal(new[] { "scripts/check.ps1" }, skill.GetProperty("scripts").EnumerateArray().Select(s => s.GetString()));
    }
}
