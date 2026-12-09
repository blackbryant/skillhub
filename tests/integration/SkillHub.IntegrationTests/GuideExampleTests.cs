using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// 002 T055：guide/full-example-output/ 必須與審查過的快照逐位元組相同，避免文件過期（FR-014）
public class GuideExampleTests
{
    [Fact]
    public void Guide_full_example_output_matches_the_snapshot()
    {
        var guide = DirectoryHash.Of(Path.Combine(CliRunner.BaseDirectory, "guide", "full-example-output"));
        var snapshot = DirectoryHash.Of(Path.Combine(CliRunner.BaseDirectory, "Snapshots", "convert", "full-example"));

        Assert.NotEmpty(snapshot);
        Assert.Equal(snapshot, guide);
    }
}
