using System.Text;
using SkillHub.Application;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Conversion;

// 002 T047：ConvertInMemory 給 003 用（data-model §3）
public class ConvertInMemoryTests
{
    private static ConversionWorld World(out SkillSource source)
    {
        var world = new ConversionWorld();
        var body = "# 指令\n" + new string('長', 9000) + "\n";
        var path = world.AddSkill("pr-check", ConversionWorld.Skill("pr-check", extra: "scripts: [scripts/check.ps1]\n", body: body));
        world.AddScript("pr-check", "scripts/check.ps1", Encoding.UTF8.GetBytes("Write-Host ok\r\n"));
        source = new SkillSource(path, "/skills/pr-check");
        return world;
    }

    [Fact]
    public async Task Files_and_bytes_match_what_the_disk_path_writes()
    {
        var world = World(out var source);

        var memory = await world.UseCase().ConvertInMemoryAsync(source, null, CancellationToken.None);
        await world.RunAsync();

        var written = world.Writes.Single().Files.ToDictionary(f => f.RelativePath, f => Convert.ToBase64String(f.Content));
        var inMemory = memory.Files.Values.SelectMany(f => f).DistinctBy(f => f.RelativePath).ToDictionary(f => f.RelativePath, f => Convert.ToBase64String(f.Content));
        Assert.Equal(written.OrderBy(p => p.Key, StringComparer.Ordinal), inMemory.OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(
            written.Keys.Order(StringComparer.Ordinal),
            memory.Result.Targets.SelectMany(t => t.Files).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Codex_and_antigravity_agent_skill_bytes_are_identical()
    {
        var world = World(out var source);

        var memory = await world.UseCase().ConvertInMemoryAsync(source, null, CancellationToken.None);

        var codex = memory.Files[CliTarget.Codex].Where(f => f.RelativePath.StartsWith(".agents/", StringComparison.Ordinal)).ToList();
        var antigravity = memory.Files[CliTarget.Antigravity];
        Assert.Equal(codex.Select(f => f.RelativePath), antigravity.Select(f => f.RelativePath));
        Assert.Equal(codex.Select(f => Convert.ToBase64String(f.Content)), antigravity.Select(f => Convert.ToBase64String(f.Content)));
    }

    [Fact]
    public async Task Never_calls_the_writer_or_the_output_guard()
    {
        var world = World(out var source);
        world.GuardIssue = new ValidationIssue(ErrorCodes.ConversionOutputPathRejected, ErrorCodes.FileField, 0, "x", "y");

        var memory = await world.UseCase().ConvertInMemoryAsync(source, null, CancellationToken.None);

        Assert.True(memory.Result.Passed);
        Assert.Empty(world.Writes);
    }

    [Fact]
    public async Task Converter_warnings_start_with_the_cli_name()
    {
        var world = World(out var source);

        var memory = await world.UseCase().ConvertInMemoryAsync(source, null, CancellationToken.None);

        var converter = memory.Result.Warnings.Where(w => w.Code.StartsWith("SH-W21", StringComparison.Ordinal)).ToList();
        Assert.Equal([ErrorCodes.ConversionCodexScriptsNotInAgentsMd, ErrorCodes.ConversionAntigravityPreloadLimit], converter.Select(w => w.Code).OrderBy(c => c == ErrorCodes.ConversionAntigravityPreloadLimit));
        Assert.All(converter, w => Assert.Matches("^(claude|codex|antigravity)：", w.Message));
    }

    [Fact]
    public async Task Failure_returns_no_files()
    {
        var world = new ConversionWorld();
        var path = world.AddSkill("shell", ConversionWorld.Skill("shell", body: "# 指令\n!`ls`\n"));

        var memory = await world.UseCase().ConvertInMemoryAsync(new SkillSource(path, "/skills/shell"), [CliTarget.Claude], CancellationToken.None);

        Assert.False(memory.Result.Passed);
        Assert.All(memory.Files.Values, f => Assert.Empty(f));
    }
}
