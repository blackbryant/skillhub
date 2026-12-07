using System.Text.RegularExpressions;
using SkillHub.UnitTests.TestSupport;
using YamlDotNet.RepresentationModel;

namespace SkillHub.UnitTests.Workflows;

/// <summary>讀 workflow YAML 的小工具（只讀節點樹）。</summary>
internal static class WorkflowYaml
{
    public static YamlMappingNode Load(string name)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(File.ReadAllText(RepoPaths.Combine(".github", "workflows", name))));
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }

    public static YamlNode? Get(this YamlMappingNode node, string key) =>
        node.Children.TryGetValue(new YamlScalarNode(key), out var value) ? value : null;

    public static YamlMappingNode Map(this YamlMappingNode node, string key) => (YamlMappingNode)node.Get(key)!;

    public static IEnumerable<string> Keys(this YamlMappingNode node) => node.Children.Keys.Cast<YamlScalarNode>().Select(k => k.Value!);

    public static IEnumerable<YamlMappingNode> Steps(this YamlMappingNode job) => ((YamlSequenceNode)job.Get("steps")!).Children.Cast<YamlMappingNode>();

    public static IEnumerable<string> Runs(this YamlMappingNode job) =>
        job.Steps().Select(s => (s.Get("run") as YamlScalarNode)?.Value).OfType<string>();

    public static IEnumerable<string> Uses(this YamlMappingNode workflow) =>
        workflow.Map("jobs").Children.Values.Cast<YamlMappingNode>()
            .SelectMany(Steps).Select(s => (s.Get("uses") as YamlScalarNode)?.Value).OfType<string>();

    public static string Scalar(this YamlMappingNode node, string key) => ((YamlScalarNode)node.Get(key)!).Value!;
}

// T040（gate 部分）：contracts/ci-workflows.md 共通規則與 §2；CODEOWNERS 與核准團隊清單一致（FR-007a、§6）
public class WorkflowContractTests
{
    private static readonly YamlMappingNode Gate = WorkflowYaml.Load("registry-gate.yml");

    private static YamlMappingNode GateJob => Gate.Map("jobs").Map("gate");

    private static string GateRuns => string.Join("\n", GateJob.Runs());

    [Fact]
    public void Gate_triggers_only_on_pull_request_to_main()
    {
        var on = Gate.Map("on");
        Assert.Equal(["pull_request"], on.Keys());
        Assert.Contains("main", ((YamlSequenceNode)on.Map("pull_request").Get("branches")!).Children.Select(c => ((YamlScalarNode)c).Value));
        Assert.DoesNotContain("pull_request_target", File.ReadAllText(RepoPaths.Combine(".github", "workflows", "registry-gate.yml")));
    }

    [Fact]
    public void Top_level_permissions_are_empty_and_job_only_reads_contents()
    {
        Assert.Empty(Gate.Map("permissions").Children);
        var permissions = GateJob.Map("permissions");
        Assert.Equal(["contents"], permissions.Keys());
        Assert.Equal("read", permissions.Scalar("contents"));
    }

    [Fact]
    public void Gate_has_exactly_one_job_named_gate() => Assert.Equal(["gate"], Gate.Map("jobs").Keys());

    [Fact]
    public void Gitleaks_download_is_checksum_verified_and_every_scan_is_redacted()
    {
        Assert.Contains("sha256sum --check", GateRuns);
        Assert.Contains("checksums.txt", GateRuns);
        var scans = GateRuns.Split('\n').Where(l => Regex.IsMatch(l, @"^\s*gitleaks (git|dir)\b")).ToList();
        Assert.Equal(2, scans.Count);
        Assert.All(scans, s => Assert.Contains("--redact=100", s));
        Assert.All(scans, s => Assert.Contains("--exit-code 0", s));
        Assert.All(scans, s => Assert.Contains("--config .gitleaks.toml", s));
    }

    [Fact]
    public void Skills_are_scanned_by_a_single_command_into_a_single_report()
    {
        Assert.Single(Regex.Matches(GateRuns, @"gitleaks dir skills\b"));
        Assert.Contains("--report-path gitleaks-skills.json", GateRuns);
        Assert.DoesNotMatch(@"\bfor\b[^\n]*skills", GateRuns);
        Assert.DoesNotContain("find skills", GateRuns);
    }

    [Fact]
    public void Gate_command_uses_two_secrets_reports_and_all_outputs()
    {
        var gate = GateJob.Runs().Single(r => r.Contains("skillhub-registry.dll gate", StringComparison.Ordinal));
        Assert.Equal(2, Regex.Matches(gate, "--secrets-report ").Count);
        Assert.Contains("--secrets-report gitleaks-diff.json", gate);
        Assert.Contains("--secrets-report gitleaks-skills.json", gate);
        Assert.Contains("--out gate-report.json", gate);
        Assert.Contains("--summary \"$GITHUB_STEP_SUMMARY\"", gate);
        Assert.Contains("--annotations", gate);
        Assert.DoesNotContain("--skip-secrets", gate);
    }

    [Fact]
    public void Gate_report_is_uploaded_even_on_failure()
    {
        var upload = GateJob.Steps().Single(s => (s.Get("uses") as YamlScalarNode)?.Value?.StartsWith("actions/upload-artifact@", StringComparison.Ordinal) == true);
        Assert.Equal("always()", upload.Scalar("if"));
        Assert.Equal("90", upload.Map("with").Scalar("retention-days"));
    }

    [Fact]
    public void Actions_are_pinned_to_full_commit_sha()
    {
        Assert.NotEmpty(Gate.Uses());
        Assert.All(Gate.Uses(), u => Assert.Matches(@"^[\w.-]+/[\w.-]+@[0-9a-f]{40}$", u));
    }

    [Fact]
    public void Untrusted_text_never_appears_in_run_expressions()
    {
        Assert.All(GateJob.Runs(), run => Assert.DoesNotContain("${{", run));
        var text = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "registry-gate.yml"));
        foreach (var forbidden in new[] { "github.event.pull_request.title", "github.event.pull_request.body", "github.event.pull_request.head.ref" })
        {
            Assert.DoesNotContain(forbidden, text);
        }
    }

    [Fact]
    public void Approved_teams_and_codeowners_skill_rules_are_consistent()
    {
        var approved = File.ReadAllLines(RepoPaths.Combine("registry", "policy", "approved-teams.txt"))
            .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var skillRuleTeams = File.ReadAllLines(RepoPaths.Combine("CODEOWNERS"))
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("/skills/", StringComparison.Ordinal))
            .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts[0] != "/skills/" && !parts[0].EndsWith("skillhub-exceptions.yml", StringComparison.Ordinal))
            .SelectMany(parts => parts.Skip(1))
            .Where(owner => owner.Contains('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Subset(skillRuleTeams, approved);
        Assert.Subset(approved, skillRuleTeams);
    }

    [Theory]
    [InlineData("/skills/**/skillhub-exceptions.yml")]
    [InlineData("/.gitleaks.toml")]
    [InlineData("/.gitleaksignore")]
    [InlineData("/registry/policy/")]
    [InlineData("/registry/deprecations.json")]
    [InlineData("/.github/workflows/")]
    [InlineData("/.github/rulesets/")]
    [InlineData("/CODEOWNERS")]
    public void Codeowners_protects_fr005a_files_after_the_skill_rules(string pattern)
    {
        var lines = File.ReadAllLines(RepoPaths.Combine("CODEOWNERS")).Select(l => l.Trim()).ToList();
        var index = lines.FindLastIndex(l => l.StartsWith(pattern + " ", StringComparison.Ordinal));
        Assert.True(index >= 0, $"CODEOWNERS 沒有 {pattern}");
        Assert.True(index > lines.FindLastIndex(l => l.StartsWith("/skills/gherkin-to-tests/", StringComparison.Ordinal)), "安全負責人規則必須在 Skill 規則之後");
        Assert.True(lines[index].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2, "必須指定核准者");
    }
}
