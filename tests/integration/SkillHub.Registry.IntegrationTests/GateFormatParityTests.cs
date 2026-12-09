using SkillHub.Application;
using SkillHub.Infrastructure;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T038：同一份 Skill，gate format 檢查的 (code, field, line) 與 skillhub validate --ci（ValidateSkillsUseCase）完全相同（FR-002、US1-AS1）
public class GateFormatParityTests
{
    private const string ManyErrors =
        "---\nname: Bad_Name\nversion: 1.0\ndescription: \"\"\nowner: \"@someone\"\ntargets: [claude, vscode]\nmin_cli:\n  claude: latest\nscripts:\n  - ../outside.ps1\n  - scripts/missing.ps1\n  - scripts/dir\nextra_field: 1\n---\n指令內容。\n";

    public static TheoryData<string> Samples => new() { "valid", "missing-owner", "owner-not-approved", "unregistered-command" };

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task Fixture_format_results_match_validate(string sample)
    {
        using var repo = GateSampleRepo.FromFixture("gate", sample);
        await AssertParity(repo);
    }

    [Fact]
    public async Task Many_errors_match_validate()
    {
        using var repo = GateSampleRepo.Empty();
        repo.Repo.Write("skills/team-a/bad/SKILL.md", ManyErrors).Write("skills/team-a/bad/scripts/dir/keep.txt", "x\n");
        repo.CommitHead();
        await AssertParity(repo);
    }

    private static async Task AssertParity(GateSampleRepo repo)
    {
        var (_, report) = await GateSampleSetTests.RunAsync(repo, null, "--skip-secrets");
        var gate = GateSampleSetTests.Issues(report)
            .Where(i => i.Check == "format")
            .Select(i => (i.File, i.Code, i.Field, i.Line))
            .Order()
            .ToList();

        var validate = new ValidateSkillsUseCase(new FileSystemSkillLocator(), new FileSkillDocumentReader(), new PhysicalSkillFileSystem());
        var local = await validate.ExecuteAsync(Path.Combine(repo.Repo.Root, "skills"), CancellationToken.None);
        var expected = local.Results
            .SelectMany(r => r.Errors.Concat(r.Warnings).Select(i =>
                (Path.GetRelativePath(repo.Repo.Root, r.Path).Replace('\\', '/'), i.Code, (string?)i.Field, i.Line)))
            .Order()
            .ToList();

        Assert.Equal(expected, gate);
    }
}
