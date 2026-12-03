using System.Text.Json;
using SkillHub.IntegrationTests.Support;

namespace SkillHub.IntegrationTests;

// T048：SC-003 一般模式與 CI 呼叫模式 100% 一致
public class ModeConsistencyTests
{
    [Fact]
    public void Json_normal_and_ci_differ_only_in_mode()
    {
        var normal = CliRunner.Run("validate", "Fixtures", "--format", "json");
        var ci = CliRunner.Run("validate", "Fixtures", "--ci");

        Assert.Equal(10, normal.ExitCode);
        Assert.Equal(normal.ExitCode, ci.ExitCode);
        Assert.Contains("\"mode\": \"normal\"", normal.Stdout);
        Assert.Contains("\"mode\": \"ci\"", ci.Stdout);
        Assert.Equal(ci.Stdout, normal.Stdout.Replace("\"mode\": \"normal\"", "\"mode\": \"ci\""));
    }

    [Fact]
    public void Text_issues_match_json_issues()
    {
        var text = CliRunner.Run("validate", "Fixtures");
        var json = CliRunner.Run("validate", "Fixtures", "--ci");

        Assert.Equal(text.ExitCode, json.ExitCode);

        using var document = JsonDocument.Parse(json.Stdout);
        var fromJson = new List<ParsedIssue>();
        foreach (var result in document.RootElement.GetProperty("results").EnumerateArray())
        {
            foreach (var kind in new[] { "errors", "warnings" })
            {
                foreach (var issue in result.GetProperty(kind).EnumerateArray())
                {
                    fromJson.Add(new ParsedIssue(
                        issue.GetProperty("severity").GetString()!,
                        issue.GetProperty("code").GetString()!,
                        issue.GetProperty("field").GetString()!,
                        issue.GetProperty("line").GetInt32()));
                }
            }
        }

        var fromText = TextOutputParser.Parse(text.Stdout);
        Assert.NotEmpty(fromJson);
        Assert.Equal(fromJson, fromText);
    }
}
