using SkillHub.Cli;
using SkillHub.Domain;

namespace SkillHub.UnitTests.Cli;

// T007：contracts/cli-validate.md
public class CommandLineParserTests
{
    [Fact]
    public void Parses_validate_with_defaults()
    {
        var result = CommandLineParser.Parse(["validate", "skills"]);

        Assert.Null(result.Error);
        Assert.Equal(CliCommand.Validate, result.Options!.Command);
        Assert.Equal("skills", result.Options.Path);
        Assert.Equal(OutputFormat.Text, result.Options.Format);
        Assert.False(result.Options.Ci);
        Assert.False(result.Options.Verbose);
    }

    [Theory]
    [InlineData("text", OutputFormat.Text)]
    [InlineData("json", OutputFormat.Json)]
    public void Parses_format(string value, OutputFormat expected)
    {
        var result = CommandLineParser.Parse(["validate", "x", "--format", value]);

        Assert.Equal(expected, result.Options!.Format);
    }

    [Fact]
    public void Ci_forces_json_even_with_format_text()
    {
        var result = CommandLineParser.Parse(["validate", "--format", "text", "x", "--ci"]);

        Assert.True(result.Options!.Ci);
        Assert.Equal(OutputFormat.Json, result.Options.Format);
    }

    [Fact]
    public void Parses_verbose()
    {
        Assert.True(CommandLineParser.Parse(["validate", "x", "--verbose"]).Options!.Verbose);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Parses_help(string arg)
    {
        Assert.Equal(CliCommand.Help, CommandLineParser.Parse([arg]).Options!.Command);
    }

    [Fact]
    public void Parses_version()
    {
        Assert.Equal(CliCommand.Version, CommandLineParser.Parse(["--version"]).Options!.Command);
    }

    [Theory]
    [InlineData("")]
    [InlineData("validate")]
    [InlineData("validate|a|b")]
    [InlineData("validate|a|--unknown")]
    [InlineData("validate|a|--format|xml")]
    [InlineData("validate|a|--format")]
    [InlineData("install|a")]
    public void Invalid_arguments_return_SH_E190(string joined)
    {
        var args = joined.Length == 0 ? [] : joined.Split('|');
        var result = CommandLineParser.Parse(args);

        Assert.Null(result.Options);
        Assert.NotNull(result.Error);
        Assert.StartsWith(ErrorCodes.UsageError, result.Error);
    }
}
