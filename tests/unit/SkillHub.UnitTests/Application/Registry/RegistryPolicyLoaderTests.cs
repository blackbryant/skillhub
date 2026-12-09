using SkillHub.Application.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Registry;

// T030：政策檔任一缺少或無效 → 受影響檢查回 SH-E313（FR-010）
public class RegistryPolicyLoaderTests
{
    private static async Task<RegistryPolicy> Load(Action<FakeGitRepository>? change = null)
    {
        var git = new FakeGitRepository().WithRepositoryPolicy();
        change?.Invoke(git);
        return await RegistryPolicyLoader.LoadAsync(new FakeRepoFiles(git.Head), CancellationToken.None);
    }

    [Fact]
    public async Task Repository_policy_files_load()
    {
        var policy = await Load();
        Assert.NotNull(policy.Commands);
        Assert.Contains("mit", policy.ApprovedLicenses!);
        Assert.Contains("@example-org/qa-team", policy.ApprovedTeams!);
        Assert.Null(policy.CommandsError ?? policy.LicensesError ?? policy.TeamsError);
    }

    [Theory]
    [InlineData(RegistryPolicy.DangerousCommandsFile)]
    [InlineData(RegistryPolicy.ApprovedLicensesFile)]
    [InlineData(RegistryPolicy.ApprovedTeamsFile)]
    public async Task Missing_file_makes_only_that_policy_invalid(string file)
    {
        var policy = await Load(g => g.Head.Remove(file));
        var errors = new[] { policy.CommandsError, policy.LicensesError, policy.TeamsError };
        Assert.Single(errors, e => e is not null);
        Assert.Contains("不存在", errors.Single(e => e is not null));
    }

    [Theory]
    [InlineData(RegistryPolicy.DangerousCommandsFile, "{")]
    [InlineData(RegistryPolicy.ApprovedLicensesFile, """{"schemaVersion":"1.0","licenses":[1]}""")]
    [InlineData(RegistryPolicy.ApprovedLicensesFile, """{"licenses":["MIT"]}""")]
    [InlineData(RegistryPolicy.ApprovedTeamsFile, "not-a-team")]
    public async Task Malformed_file_is_invalid(string file, string content)
    {
        var policy = await Load(g => g.AddHead(file, content));
        Assert.NotNull(policy.CommandsError ?? policy.LicensesError ?? policy.TeamsError);
    }

    [Fact]
    public async Task Non_utf8_policy_file_is_invalid()
    {
        var policy = await Load(g => g.AddHead(RegistryPolicy.ApprovedTeamsFile, [0xFF, 0xFE, 0x40, 0x00]));
        Assert.Contains("UTF-8", policy.TeamsError);
    }
}
