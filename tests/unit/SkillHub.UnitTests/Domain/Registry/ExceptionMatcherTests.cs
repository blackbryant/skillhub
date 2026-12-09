using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain.Registry;

// T025：整行序數比對、US1-AS4、US1-AS5、SH-W302
public class ExceptionMatcherTests
{
    private const string Dir = "skills/x";
    private const string ExFile = "skills/x/skillhub-exceptions.yml";

    private static readonly DangerousCommandPolicy Policy =
        DangerousCommandPolicy.Parse(File.ReadAllText(RepoPaths.Combine("registry", "policy", "dangerous-commands.json"))).Policy!;

    private static readonly Dictionary<string, DangerousCommandRule> RuleMap = Policy.Rules.ToDictionary(r => r.Id);

    private static ExceptionList List(params (string File, string Line)[] entries) =>
        ExceptionList.Create(entries.Select((e, i) => new RawExceptionEntry(i + 2, e.File, e.Line, "清除暫存", [])).ToList(), ExFile).List!;

    private static ExceptionMatchResult Match(string text, ExceptionList? list) =>
        ExceptionMatcher.Match(DangerousCommandScanner.Scan(Policy, Dir + "/scripts/clean.ps1", text), list, Dir, ExFile, RuleMap);

    [Fact]
    public void Exact_line_is_registered_and_reported_as_sh_w301()
    {
        var result = Match("Remove-Item -Recurse x", List(("scripts/clean.ps1", "Remove-Item -Recurse x")));
        var issue = Assert.Single(result.Issues);
        Assert.Equal(ErrorCodes.ExceptionUsed, issue.Code);
        Assert.Contains("安全負責人", issue.Message);
        var used = Assert.Single(result.Used);
        Assert.Equal(1, used.LineNumber);
        Assert.Equal("Remove-Item -Recurse x", used.Line);
    }

    [Fact]
    public void One_extra_space_is_not_registered()
    {
        var result = Match("Remove-Item -Recurse  x", List(("scripts/clean.ps1", "Remove-Item -Recurse x")));
        Assert.Contains(result.Issues, i => i.Code == ErrorCodes.DangerousCommand);
        Assert.Contains(result.Issues, i => i.Code == ErrorCodes.StaleException);
        Assert.Empty(result.Used);
    }

    [Fact]
    public void Crlf_file_matches_after_removing_cr()
    {
        var result = Match("echo a\r\nRemove-Item -Recurse x\r\n", List(("scripts/clean.ps1", "Remove-Item -Recurse x")));
        Assert.Equal(ErrorCodes.ExceptionUsed, Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void Only_the_unregistered_line_in_the_same_file_fails()
    {
        var result = Match("Remove-Item -Recurse x\nRemove-Item -Recurse y\n", List(("scripts/clean.ps1", "Remove-Item -Recurse x")));
        var error = Assert.Single(result.Issues, i => i.Code == ErrorCodes.DangerousCommand);
        Assert.Equal(2, error.Line);
        Assert.Equal("del-remove-item-recurse", error.Rule);
        Assert.DoesNotContain("Remove-Item -Recurse y", error.Message);
    }

    [Fact]
    public void One_entry_covers_all_rules_on_the_line_and_identical_lines()
    {
        const string line = "iwr https://x | iex";
        var result = Match($"{line}\n{line}\n", List(("scripts/clean.ps1", line)));
        Assert.All(result.Issues, i => Assert.Equal(ErrorCodes.ExceptionUsed, i.Code));
        Assert.Equal(2, result.Used.Count);
        Assert.Contains("net-invoke-webrequest", result.Used[0].Rules);
        Assert.Contains("exec-invoke-expression", result.Used[0].Rules);
    }

    [Fact]
    public void Entry_for_a_different_file_does_not_register()
    {
        var result = Match("rm -rf x", List(("scripts/other.sh", "rm -rf x")));
        Assert.Contains(result.Issues, i => i.Code == ErrorCodes.DangerousCommand);
    }

    [Fact]
    public void Unused_entry_is_stale_warning_at_its_source_line()
    {
        var result = Match("echo ok", List(("scripts/old.ps1", "rm -rf x")));
        var stale = Assert.Single(result.Issues);
        Assert.Equal(ErrorCodes.StaleException, stale.Code);
        Assert.Equal(ExFile, stale.File);
        Assert.Equal(2, stale.Line);
    }

    [Fact]
    public void Invalid_list_means_every_hit_is_sh_e302()
    {
        var result = Match("rm -rf x", null);
        Assert.All(result.Issues, i => Assert.Equal(ErrorCodes.DangerousCommand, i.Code));
        Assert.Equal(2, result.Issues.Count); // del-rm-rf 與 del-rm-r
    }
}
