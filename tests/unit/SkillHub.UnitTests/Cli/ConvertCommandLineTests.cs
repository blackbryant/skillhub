using SkillHub.Cli;
using SkillHub.Domain;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.Cli;

// 002 T007：contracts/cli-convert.md 參數
public class ConvertCommandLineTests
{
    [Fact]
    public void Parses_convert_with_defaults()
    {
        var result = CommandLineParser.Parse(["convert", "skills", "--out", "out"]);

        Assert.Null(result.Error);
        var options = result.Options!;
        Assert.Equal(CliCommand.Convert, options.Command);
        Assert.Equal("skills", options.Path);
        Assert.Equal("out", options.Out);
        Assert.Null(options.Targets);
        Assert.Equal(OutputFormat.Text, options.Format);
        Assert.False(options.Ci);
        Assert.False(options.Verbose);
    }

    [Theory]
    [InlineData("convert|--out|out")]
    [InlineData("convert|skills")]
    [InlineData("convert|skills|--out")]
    [InlineData("convert|skills|--out|")]
    [InlineData("convert|a|b|--out|out")]
    [InlineData("convert|a|--out|x|--out|y")]
    [InlineData("convert|a|--out|out|--target")]
    [InlineData("convert|a|--out|out|--target|")]
    [InlineData("convert|a|--out|out|--target|claude,")]
    [InlineData("convert|a|--out|out|--bogus")]
    public void Missing_or_bad_arguments_report_E190(string joined)
    {
        var result = CommandLineParser.Parse(joined.Split('|'));

        Assert.Null(result.Options);
        Assert.StartsWith(ErrorCodes.UsageError, result.Error);
    }

    [Fact]
    public void Target_can_repeat_and_use_commas_and_is_deduplicated_and_ordered()
    {
        var result = CommandLineParser.Parse(["convert", "a", "--out", "o", "--target", "antigravity,claude", "--target", "codex", "--target", "claude"]);

        Assert.Equal([CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity], result.Options!.Targets);
    }

    [Theory]
    [InlineData("copilot")]
    [InlineData("gemini")] // skillhub-allow-gemini: 舊名視為不認識的 CLI
    [InlineData("Claude")]
    public void Unknown_target_reports_E190_listing_allowed_values(string value)
    {
        var result = CommandLineParser.Parse(["convert", "a", "--out", "o", "--target", value]);

        Assert.Null(result.Options);
        Assert.StartsWith(ErrorCodes.UsageError, result.Error);
        Assert.Contains(value, result.Error);
        Assert.Contains("claude、codex、antigravity", result.Error);
    }

    [Fact]
    public void Ci_implies_json()
    {
        var result = CommandLineParser.Parse(["convert", "a", "--out", "o", "--ci", "--format", "text", "--verbose"]);

        Assert.Equal(OutputFormat.Json, result.Options!.Format);
        Assert.True(result.Options.Ci);
        Assert.True(result.Options.Verbose);
    }

    [Fact]
    public void Validate_does_not_accept_convert_options()
    {
        Assert.StartsWith(ErrorCodes.UsageError, CommandLineParser.Parse(["validate", "a", "--out", "o"]).Error);
        Assert.StartsWith(ErrorCodes.UsageError, CommandLineParser.Parse(["validate", "a", "--target", "claude"]).Error);
    }

    [Fact]
    public void Usage_mentions_convert() => Assert.Contains("skillhub convert <path> --out <dir>", CommandLineParser.Usage);
}
