using SkillHub.Application;
using SkillHub.Application.Conversion;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Conversion;
using SkillHub.Infrastructure.Registry;
using SkillHub.Registry.Cli.Adapters;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T084：ConverterAdapter 從 git commit 匯出 Skill 後呼叫 002，輸出與 002 審查過的快照一致；警告原樣帶出
public sealed class ConverterAdapterTests : IDisposable
{
    private static readonly string Snapshots = Path.Combine(GateSampleRepo.RepoRoot, "tests", "integration", "SkillHub.IntegrationTests", "Snapshots", "convert");

    private readonly TempGitRepo _repo = new();

    public static TheoryData<string, string> Samples => new()
    {
        { "full-example", Path.Combine(GateSampleRepo.RepoRoot, "examples", "skill-format", "full-example") },
        { "pr-check", Path.Combine(PublishRepo.SeedRoot, "pr-check") },
        { "log-redact", Path.Combine(PublishRepo.SeedRoot, "log-redact") },
        { "gherkin-to-tests", Path.Combine(PublishRepo.SeedRoot, "gherkin-to-tests") },
    };

    public void Dispose() => _repo.Dispose();

    private string CommitSkill(string folder, string source)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            _repo.WriteBytes($"skills/{folder}/" + Path.GetRelativePath(source, file).Replace('\\', '/'), File.ReadAllBytes(file));
        }

        return _repo.Commit("skill");
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task Output_matches_002_snapshot(string sample, string source)
    {
        var commit = CommitSkill(sample, source);
        var output = await new ConverterAdapter(new GitCli(_repo.Root)).ConvertAsync(commit, $"skills/{sample}", CancellationToken.None);

        Assert.Empty(output.Errors);
        var snapshot = Path.Combine(Snapshots, sample);
        foreach (var (cli, files) in output.Files)
        {
            var roots = cli switch
            {
                CliTarget.Claude => new[] { ".claude/" },
                CliTarget.Codex => [".agents/", ".skillhub/"],
                _ => [".agents/"],
            };
            var expected = Directory.EnumerateFiles(snapshot, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(snapshot, f).Replace('\\', '/'))
                .Where(p => roots.Any(r => p.StartsWith(r, StringComparison.Ordinal)))
                .Order(StringComparer.Ordinal)
                .ToList();
            Assert.Equal(expected, files.Select(f => f.Path).Order(StringComparer.Ordinal));
            foreach (var file in files)
            {
                Assert.Equal(File.ReadAllBytes(Path.Combine(snapshot, file.Path)), file.Content);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task Warnings_are_the_converter_warnings(string sample, string source)
    {
        var commit = CommitSkill(sample, source);
        var output = await new ConverterAdapter(new GitCli(_repo.Root)).ConvertAsync(commit, $"skills/{sample}", CancellationToken.None);

        var fileSystem = new PhysicalSkillFileSystem();
        var direct = await new ConvertSkillsUseCase(new FileSystemSkillLocator(), new FileSkillDocumentReader(), fileSystem, new ScriptContentReader(), new AtomicOutputWriter(), new OutputPathGuard(fileSystem))
            .ConvertInMemoryAsync(new SkillSource(Path.Combine(source, "SKILL.md"), source), null, CancellationToken.None);
        Assert.Equal(direct.Result.Warnings.Select(w => (w.Code, w.Message)), output.Warnings.Select(w => (w.Code, w.Message)));
    }
}
