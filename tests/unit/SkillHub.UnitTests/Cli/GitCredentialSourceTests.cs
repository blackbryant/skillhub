using SkillHub.Cli.Adapters;

namespace SkillHub.UnitTests.Cli;

// 004 T048：git credential fill 的輸出解析（不啟動 git，只用假值）
public class GitCredentialSourceTests
{
    [Theory]
    [InlineData("protocol=https\nhost=github.com\nusername=someone\npassword=fake-secret\n", "fake-secret")]
    [InlineData("protocol=https\r\nhost=github.com\r\npassword=fake-secret\r\n", "fake-secret")]
    [InlineData("password=a=b\n", "a=b")]
    [InlineData("protocol=https\nhost=github.com\n", null)]
    [InlineData("password=\n", null)]
    [InlineData("password=has space\n", null)]
    [InlineData("", null)]
    public void Parses_password_line(string output, string? expected) => Assert.Equal(expected, GitCredentialSource.ParsePassword(output));

    [Fact]
    public void Request_asks_only_for_github_over_https()
    {
        Assert.Equal("protocol=https\nhost=github.com\n\n", GitCredentialSource.Request);
    }
}
