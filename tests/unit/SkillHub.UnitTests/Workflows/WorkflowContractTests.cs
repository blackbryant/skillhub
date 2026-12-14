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

// T058（ci 部分）：contracts/ci-workflows.md §1；QA analyze F1、F2
public class CiWorkflowContractTests
{
    private static readonly YamlMappingNode Ci = WorkflowYaml.Load("ci.yml");

    private static YamlMappingNode Job(string name) => Ci.Map("jobs").Map(name);

    private static string Runs(string job) => string.Join("\n", Job(job).Runs());

    private static IEnumerable<string> Seq(YamlNode? node) => ((YamlSequenceNode)node!).Children.Select(c => ((YamlScalarNode)c).Value!);

    [Fact]
    public void Triggers_on_pull_request_and_push_to_main_without_paths()
    {
        var on = Ci.Map("on");
        Assert.Equal(["pull_request", "push"], on.Keys());
        Assert.Equal(["main"], Seq(on.Map("push").Get("branches")));
        Assert.Equal(["main"], Seq(on.Map("pull_request").Get("branches")));
        Assert.All(on.Children.Values.Cast<YamlMappingNode>(), t => Assert.Null(t.Get("paths")));
        Assert.Empty(Ci.Map("permissions").Children);
    }

    [Fact]
    public void Build_test_runs_on_both_os_without_fail_fast()
    {
        var strategy = Job("build-test").Map("strategy");
        Assert.Equal("false", strategy.Scalar("fail-fast"));
        Assert.Equal(["ubuntu-latest", "windows-latest"], Seq(strategy.Map("matrix").Get("os")));
        Assert.Equal("read", Job("build-test").Map("permissions").Scalar("contents"));
    }

    [Fact]
    public void Build_test_runs_every_test_project_front_end_and_coverage_gate()
    {
        var runs = Runs("build-test");
        var test = Job("build-test").Runs().Single(r => r.Contains("dotnet test", StringComparison.Ordinal));
        Assert.Contains("dotnet test SkillHub.sln", test);
        Assert.DoesNotContain("--filter", test);
        Assert.Contains("npm test", runs);
        Assert.Contains("--threshold 80", runs);
        Assert.Contains("--assemblies SkillHub.Domain,SkillHub.Application", runs);
        Assert.Contains("--max-skipped 0", runs);
        Assert.All(Job("build-test").Runs(), r => Assert.DoesNotContain("${{", r));
    }

    [Fact]
    public void Solution_contains_every_test_project()
    {
        var sln = File.ReadAllText(RepoPaths.Combine("SkillHub.sln"));
        var tests = Regex.Matches(sln, @"""(SkillHub\.[\w.]*Tests)""").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["SkillHub.AcceptanceTests", "SkillHub.Installer.IntegrationTests", "SkillHub.IntegrationTests", "SkillHub.Registry.IntegrationTests", "SkillHub.UnitTests", "SkillHub.Web.IntegrationTests"],
            tests);
    }

    [Fact]
    public void Secrets_job_scans_changed_commits_for_pr_and_push()
    {
        var job = Job("secrets");
        Assert.Equal("ubuntu-latest", job.Scalar("runs-on"));
        Assert.Equal(["contents"], job.Map("permissions").Keys());
        Assert.Equal("read", job.Map("permissions").Scalar("contents"));
        var runs = Runs("secrets");
        Assert.Contains("sha256sum --check", runs);
        var scans = runs.Split('\n').Where(l => Regex.IsMatch(l, @"^\s*gitleaks (git|dir)\b")).ToList();
        Assert.NotEmpty(scans);
        Assert.All(scans, s => Assert.Contains("--redact=100", s));
        Assert.Contains("--log-opts \"$PR_BASE_SHA..$PR_HEAD_SHA\"", runs);
        Assert.Contains("--log-opts \"$BEFORE_SHA..$AFTER_SHA\"", runs);
        Assert.DoesNotContain(".Secret", runs);
        Assert.DoesNotContain(".Match", runs);
        Assert.All(job.Runs(), r => Assert.DoesNotContain("${{", r));
    }

    [Fact]
    public void Actions_are_pinned_to_full_commit_sha() =>
        Assert.All(Ci.Uses(), u => Assert.Matches(@"^[\w.-]+/[\w.-]+@[0-9a-f]{40}$", u));

    [Fact]
    public void Job_names_are_unique_and_ruleset_requires_exactly_the_four_checks()
    {
        var gateJobs = WorkflowYaml.Load("registry-gate.yml").Map("jobs").Keys();
        Assert.Empty(Ci.Map("jobs").Keys().Intersect(gateJobs));

        using var ruleset = System.Text.Json.JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine(".github", "rulesets", "main.json")));
        var contexts = ruleset.RootElement.GetProperty("rules").EnumerateArray()
            .Single(r => r.GetProperty("type").GetString() == "required_status_checks")
            .GetProperty("parameters").GetProperty("required_status_checks").EnumerateArray()
            .Select(c => c.GetProperty("context").GetString()!)
            .Order(StringComparer.Ordinal);
        Assert.Equal(["build-test (ubuntu-latest)", "build-test (windows-latest)", "gate", "secrets"], contexts);
    }
}

// T073、T087：registry-index.yml（§4）、registry-publish.yml（§3）、skill-tags 規則集（§5）
public class RegistryPublishIndexWorkflowTests
{
    private static readonly YamlMappingNode Publish = WorkflowYaml.Load("registry-publish.yml");
    private static readonly YamlMappingNode Index = WorkflowYaml.Load("registry-index.yml");

    private static YamlMappingNode PublishJob => Publish.Map("jobs").Map("publish");

    private static YamlMappingNode IndexJob => Index.Map("jobs").Map("index");

    private static IEnumerable<string> Seq(YamlNode? node) => ((YamlSequenceNode)node!).Children.Select(c => ((YamlScalarNode)c).Value!);

    private static void AssertSharedConcurrency(YamlMappingNode job)
    {
        var concurrency = job.Map("concurrency");
        Assert.Equal("skillhub-registry-index", concurrency.Scalar("group"));
        Assert.Equal("false", concurrency.Scalar("cancel-in-progress"));
        Assert.Equal("max", concurrency.Scalar("queue"));
    }

    [Fact]
    public void Publish_triggers_only_on_skill_tags()
    {
        var on = Publish.Map("on");
        Assert.Equal(["push"], on.Keys());
        Assert.Equal(["tags"], on.Map("push").Keys());
        Assert.Equal(["*@*"], Seq(on.Map("push").Get("tags")));
    }

    [Fact]
    public void Publish_write_permission_is_only_on_publish_job()
    {
        Assert.Empty((YamlMappingNode)Publish.Get("permissions")!);
        Assert.Equal(["publish"], Publish.Map("jobs").Keys());
        Assert.Equal("write", PublishJob.Map("permissions").Scalar("contents"));
        Assert.Equal("30", PublishJob.Scalar("timeout-minutes"));
    }

    [Fact]
    public void Publish_and_index_share_the_same_concurrency_group()
    {
        AssertSharedConcurrency(PublishJob);
        AssertSharedConcurrency(IndexJob);
    }

    [Fact]
    public void Publish_passes_tag_through_env_only()
    {
        Assert.Equal("${{ github.ref_name }}", PublishJob.Map("env").Scalar("TAG"));
        Assert.All(PublishJob.Runs(), r => Assert.DoesNotContain("${{", r));
        Assert.All(IndexJob.Runs(), r => Assert.DoesNotContain("${{", r));
    }

    [Fact]
    public void Publish_checks_out_full_history()
    {
        var checkout = PublishJob.Steps().Single(s => (s.Get("uses") as YamlScalarNode)?.Value?.StartsWith("actions/checkout@", StringComparison.Ordinal) == true);
        Assert.Equal("0", checkout.Map("with").Scalar("fetch-depth"));
    }

    [Fact]
    public void Publish_scans_skills_with_verified_gitleaks_and_passes_report()
    {
        var runs = string.Join("\n", PublishJob.Runs());
        Assert.Contains("sha256sum --check", runs, StringComparison.Ordinal);
        var scans = Regex.Matches(runs, @"gitleaks dir skills [^\n]*");
        var scan = Assert.Single(scans).Value;
        Assert.Contains("--redact=100", scan, StringComparison.Ordinal);
        Assert.Contains("--report-path gitleaks-skills.json", scan, StringComparison.Ordinal);
        Assert.DoesNotContain("gitleaks dir skills/", runs, StringComparison.Ordinal);
        Assert.Contains("skillhub-registry.dll publish", runs, StringComparison.Ordinal);
        Assert.Contains("--repo . --tag \"$TAG\" --github \"$GITHUB_REPOSITORY\"", runs, StringComparison.Ordinal);
        Assert.Contains("--secrets-report gitleaks-skills.json", runs, StringComparison.Ordinal);
        Assert.DoesNotContain("--skip-secrets", runs, StringComparison.Ordinal);
    }

    [Fact]
    public void Index_triggers_schedule_deprecations_push_and_dispatch()
    {
        var on = Index.Map("on");
        Assert.Equal(["schedule", "push", "workflow_dispatch"], on.Keys());
        Assert.Equal("30 0 * * *", ((YamlMappingNode)((YamlSequenceNode)on.Get("schedule")!).Children[0]).Scalar("cron"));
        Assert.Equal(["main"], Seq(on.Map("push").Get("branches")));
        Assert.Equal(["registry/deprecations.json"], Seq(on.Map("push").Get("paths")));
    }

    [Fact]
    public void Index_job_writes_contents_and_runs_index_command()
    {
        Assert.Empty((YamlMappingNode)Index.Get("permissions")!);
        Assert.Equal("write", IndexJob.Map("permissions").Scalar("contents"));
        var runs = string.Join("\n", IndexJob.Runs());
        Assert.Contains("index", runs, StringComparison.Ordinal);
        Assert.Contains("--github \"$GITHUB_REPOSITORY\"", runs, StringComparison.Ordinal);
        Assert.DoesNotContain("--as-of", runs, StringComparison.Ordinal);
    }

    [Fact]
    public void Token_comes_only_from_github_token_secret()
    {
        foreach (var job in new[] { PublishJob, IndexJob })
        {
            var step = job.Steps().Single(s => s.Get("env") is YamlMappingNode env && env.Get("GITHUB_TOKEN") is not null);
            Assert.Equal("${{ secrets.GITHUB_TOKEN }}", step.Map("env").Scalar("GITHUB_TOKEN"));
        }
    }

    [Fact]
    public void Actions_are_pinned_and_no_pull_request_target()
    {
        Assert.All(Publish.Uses().Concat(Index.Uses()), u => Assert.Matches(@"^[\w.-]+/[\w.-]+@[0-9a-f]{40}$", u));
        Assert.DoesNotContain("pull_request_target", File.ReadAllText(RepoPaths.Combine(".github", "workflows", "registry-publish.yml")), StringComparison.Ordinal);
        Assert.DoesNotContain("pull_request_target", File.ReadAllText(RepoPaths.Combine(".github", "workflows", "registry-index.yml")), StringComparison.Ordinal);
    }

    [Fact]
    public void Job_names_do_not_collide_with_required_checks()
    {
        var names = new[] { "ci.yml", "registry-gate.yml", "registry-publish.yml", "registry-index.yml" }
            .SelectMany(w => WorkflowYaml.Load(w).Map("jobs").Keys()).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Skill_tag_ruleset_blocks_update_and_deletion()
    {
        using var ruleset = System.Text.Json.JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine(".github", "rulesets", "skill-tags.json")));
        var root = ruleset.RootElement;
        Assert.Equal("tag", root.GetProperty("target").GetString());
        Assert.Equal(["refs/tags/*@*"], root.GetProperty("conditions").GetProperty("ref_name").GetProperty("include").EnumerateArray().Select(e => e.GetString()));
        var rules = root.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("type").GetString()).ToHashSet();
        Assert.Contains("update", rules);
        Assert.Contains("deletion", rules);
        Assert.Equal(0, root.GetProperty("bypass_actors").GetArrayLength());
    }
}
