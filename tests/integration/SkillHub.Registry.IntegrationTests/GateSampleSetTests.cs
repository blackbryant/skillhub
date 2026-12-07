using System.Text;
using System.Text.Json;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

/// <summary>Gate Report 中的一筆 issue（測試比對用）。</summary>
public sealed record ReportIssue(string Skill, string Check, string Code, string File, int Line, string? Rule, string? Field);

// T037：quickstart §2 表格逐列一個測試（SC-001 本機部分）。不需要假 registry 的樣本以子程序執行 skillhub-registry。
public class GateSampleSetTests
{
    internal static async Task<(CliResult Result, JsonElement Report)> RunAsync(GateSampleRepo repo, HttpMessageHandler? handler, params string[] extra)
    {
        var output = repo.TempFile("gate-report.json");
        string[] args = [.. repo.GateArgs(extra), "--out", output, "--format", "text"];
        var result = handler is null
            ? await RegistryCliRunner.RunProcessAsync(args)
            : await RegistryCliRunner.RunInProcessAsync(handler, args);
        Assert.True(File.Exists(output), $"沒有產生 gate-report.json。exit={result.ExitCode}\n{result.Stderr}");
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(output));
        return (result, document.RootElement.Clone());
    }

    internal static List<ReportIssue> Issues(JsonElement report)
    {
        var list = new List<ReportIssue>();
        void Add(string skill, JsonElement checks)
        {
            foreach (var check in checks.EnumerateArray())
            {
                foreach (var issue in check.GetProperty("issues").EnumerateArray())
                {
                    list.Add(new ReportIssue(
                        skill,
                        check.GetProperty("check").GetString()!,
                        issue.GetProperty("code").GetString()!,
                        issue.GetProperty("file").GetString()!,
                        issue.GetProperty("line").GetInt32(),
                        issue.TryGetProperty("rule", out var rule) ? rule.GetString() : null,
                        issue.TryGetProperty("field", out var field) ? field.GetString() : null));
                }
            }
        }

        foreach (var skill in report.GetProperty("skills").EnumerateArray())
        {
            Add(skill.GetProperty("path").GetString()!, skill.GetProperty("checks"));
        }

        Add("(repository)", report.GetProperty("repository").GetProperty("checks"));
        return list;
    }

    private static async Task<(CliResult Result, JsonElement Report, List<ReportIssue> Issues)> Sample(string sample, HttpMessageHandler? handler = null, params string[] extra)
    {
        using var repo = GateSampleRepo.FromFixture("gate", sample);
        var (result, report) = await RunAsync(repo, handler, ["--secrets-report", repo.EmptyReport, .. extra]);
        return (result, report, Issues(report));
    }

    private static List<ReportIssue> Errors(List<ReportIssue> issues) => issues.Where(i => i.Code.StartsWith("SH-E", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task Valid_sample_passes_with_exit_0()
    {
        var (result, report, issues) = await Sample("valid");
        Assert.Equal(0, result.ExitCode);
        Assert.True(report.GetProperty("passed").GetBoolean());
        Assert.Empty(issues);
        Assert.Equal("added", report.GetProperty("skills")[0].GetProperty("change").GetString());
        Assert.Contains("結果：通過", result.Stdout);
    }

    [Fact]
    public async Task Missing_owner_is_sh_e110_at_frontmatter_line()
    {
        var (result, _, issues) = await Sample("missing-owner");
        Assert.Equal(30, result.ExitCode);
        var issue = Assert.Single(Errors(issues));
        Assert.Equal(("format", "SH-E110", "skills/team-a/missing-owner/SKILL.md", 1, "owner"), (issue.Check, issue.Code, issue.File, issue.Line, issue.Field));
    }

    [Fact]
    public async Task Unregistered_dangerous_command_is_sh_e302_with_rule()
    {
        var (result, _, issues) = await Sample("unregistered-command");
        Assert.Equal(30, result.ExitCode);
        var issue = Assert.Single(Errors(issues));
        Assert.Equal(("SH-E302", "skills/team-a/cleanup/scripts/clean.ps1", 2, "del-remove-item-recurse"), (issue.Code, issue.File, issue.Line, issue.Rule));
        Assert.Contains("skillhub-exceptions.yml", result.Stdout);
    }

    [Fact]
    public async Task Registered_exception_passes_with_sh_w301_and_exceptions_used()
    {
        var (result, report, issues) = await Sample("registered-exception");
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(issues, i => i.Code == "SH-W301" && i.Line == 2);
        var used = Assert.Single(report.GetProperty("skills")[0].GetProperty("exceptionsUsed").EnumerateArray());
        Assert.Equal("scripts/clean.ps1", used.GetProperty("file").GetString());
        Assert.Equal(2, used.GetProperty("lineNumber").GetInt32());
    }

    [Fact]
    public async Task Extra_unregistered_line_in_same_file_only_reports_that_line()
    {
        var (result, _, issues) = await Sample("exception-plus-extra-line");
        Assert.Equal(30, result.ExitCode);
        var errors = Errors(issues);
        Assert.All(errors, e => Assert.Equal(2, e.Line));
        Assert.Contains(errors, e => e.Rule == "del-remove-item-recurse");
        Assert.Contains(issues, i => i.Code == "SH-W301" && i.Line == 1);
    }

    [Fact]
    public async Task Undeclared_script_with_dangerous_command_is_reported()
    {
        var (result, _, issues) = await Sample("undeclared-script");
        Assert.Equal(30, result.ExitCode);
        Assert.Contains(issues, i => i.Code == "SH-E302" && i.File == "skills/team-a/helper/tests/fixtures/setup.sh" && i.Line == 3);
    }

    [Fact]
    public async Task Owner_not_in_approved_teams_is_sh_e309_at_owner_line()
    {
        var (result, _, issues) = await Sample("owner-not-approved");
        Assert.Equal(30, result.ExitCode);
        var issue = Assert.Single(Errors(issues));
        Assert.Equal(("owner-team", "SH-E309", 5), (issue.Check, issue.Code, issue.Line));
    }

    [Fact]
    public async Task Invalid_exception_list_is_sh_e303_and_hits_stay_unregistered()
    {
        var (result, _, issues) = await Sample("invalid-exception-list");
        Assert.Equal(30, result.ExitCode);
        Assert.Contains(issues, i => i.Code == "SH-E303" && i.File == "skills/team-a/cleanup/skillhub-exceptions.yml" && i.Line == 2);
        Assert.Contains(issues, i => i.Code == "SH-E302");
    }

    [Fact]
    public async Task Duplicate_name_lists_both_paths()
    {
        var (result, report, issues) = await Sample("duplicate-name");
        Assert.Equal(30, result.ExitCode);
        Assert.Equal(2, issues.Count(i => i.Code == "SH-E308"));
        var related = report.GetProperty("skills")[0].GetProperty("checks").EnumerateArray()
            .Single(c => c.GetProperty("check").GetString() == "unique-name").GetProperty("issues")[0].GetProperty("related");
        Assert.Equal("skills/team-b/pr-check/SKILL.md", related[0].GetString());
    }

    [Fact]
    public async Task Two_skills_one_failing_both_have_results()
    {
        var (result, report, _) = await Sample("two-skills-one-failing");
        Assert.Equal(30, result.ExitCode);
        var skills = report.GetProperty("skills").EnumerateArray().ToList();
        Assert.Equal(2, skills.Count);
        Assert.True(skills[0].GetProperty("passed").GetBoolean());
        Assert.False(skills[1].GetProperty("passed").GetBoolean());
        Assert.Equal(1, report.GetProperty("summary").GetProperty("failedSkills").GetInt32());
    }

    [Fact]
    public async Task Utf16_and_null_byte_files_are_sh_e310()
    {
        using var repo = GateSampleRepo.Empty();
        repo.CopyFixture("gate", "valid");
        repo.Repo.WriteBytes("skills/team-a/valid-skill/scripts/utf16.ps1", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Write-Output ok")]);
        repo.Repo.WriteBytes("skills/team-a/valid-skill/assets/blob.bin", [0x50, 0x4B, 0x00, 0x01]);
        repo.CommitHead();
        var (result, report) = await RunAsync(repo, null, "--secrets-report", repo.EmptyReport);
        Assert.Equal(30, result.ExitCode);
        var encoding = Issues(report).Where(i => i.Code == "SH-E310").Select(i => i.File).ToList();
        Assert.Equal(["skills/team-a/valid-skill/assets/blob.bin", "skills/team-a/valid-skill/scripts/utf16.ps1"], encoding);
    }

    [Fact]
    public async Task Npm_gpl_package_is_sh_e304_and_range_is_sh_e307()
    {
        var handler = new FakePackageRegistryHandler().Npm("left-pad", "1.3.0", "MIT").Npm("gpl-lib", "2.0.0", "GPL-3.0-only");
        var (result, report, issues) = await Sample("npm-gpl", handler);
        Assert.Equal(30, result.ExitCode);
        var gpl = Assert.Single(issues, i => i.Code == "SH-E304");
        Assert.Equal(("skills/team-a/npm-tool/package.json", 6), (gpl.File, gpl.Line));
        Assert.Contains(issues, i => i.Code == "SH-E307" && i.Line == 9);
        Assert.DoesNotContain(handler.Requests, r => r.Contains("range-lib", StringComparison.Ordinal));
        var package = report.GetProperty("skills")[0].GetProperty("checks").EnumerateArray()
            .Single(c => c.GetProperty("check").GetString() == "licenses").GetProperty("issues").EnumerateArray()
            .Single(i => i.GetProperty("code").GetString() == "SH-E304").GetProperty("package");
        Assert.Equal("GPL-3.0-only", package.GetProperty("license").GetString());
    }

    [Fact]
    public async Task Nuget_central_package_management_resolves_versions()
    {
        var handler = new FakePackageRegistryHandler().NuGet("Serilog", "4.4.1", "Apache-2.0");
        var (result, _, issues) = await Sample("nuget-cpm", handler);
        Assert.Equal(30, result.ExitCode);
        var missing = Assert.Single(Errors(issues));
        Assert.Equal(("SH-E307", "skills/team-a/dotnet-tool/src/tool.csproj", 4), (missing.Code, missing.File, missing.Line));
        Assert.Contains(handler.Requests, r => r.EndsWith("/serilog/4.4.1.json", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unreachable_license_service_is_sh_e312_with_exit_75()
    {
        var handler = new FakePackageRegistryHandler { Unavailable = true };
        var (result, _, issues) = await Sample("registry-unavailable", handler);
        Assert.Equal(75, result.ExitCode);
        Assert.Equal("SH-E312", Assert.Single(Errors(issues)).Code);
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task Deleting_a_published_skill_is_sh_e311()
    {
        using var repo = GateSampleRepo.Empty();
        repo.CopyFixture("gate", "valid");
        repo.Base = repo.CommitHead("publish");
        repo.Repo.Delete("skills/team-a/valid-skill");
        repo.CommitHead("delete");
        var index = repo.WriteIndex("valid-skill", "1.0.0");
        var (result, report) = await RunAsync(repo, null, "--secrets-report", repo.EmptyReport, "--index", index);
        Assert.Equal(30, result.ExitCode);
        Assert.Equal("deleted", report.GetProperty("skills")[0].GetProperty("change").GetString());
        Assert.Equal("SH-E311", Assert.Single(Issues(report)).Code);
    }

    [Fact]
    public async Task Modifying_a_published_skill_without_bump_is_sh_w303()
    {
        using var repo = GateSampleRepo.Empty();
        repo.CopyFixture("gate", "valid");
        repo.Base = repo.CommitHead("publish");
        repo.Repo.Write("skills/team-a/valid-skill/notes.md", "補充說明\n");
        repo.CommitHead("modify");
        var index = repo.WriteIndex("valid-skill", "1.0.0");
        var (result, report) = await RunAsync(repo, null, "--secrets-report", repo.EmptyReport, "--index", index);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("modified", report.GetProperty("skills")[0].GetProperty("change").GetString());
        Assert.Equal("SH-W303", Assert.Single(Issues(report)).Code);
    }

    [Fact]
    public async Task Missing_secrets_report_fails_closed_with_sh_e313()
    {
        using var repo = GateSampleRepo.FromFixture("gate", "valid");
        var (result, report) = await RunAsync(repo, null);
        Assert.Equal(30, result.ExitCode);
        Assert.Contains(Issues(report), i => i.Code == "SH-E313" && i.Check == "secrets");
    }

    [Fact]
    public async Task Skip_secrets_is_never_a_pass()
    {
        using var repo = GateSampleRepo.FromFixture("gate", "valid");
        var (result, report) = await RunAsync(repo, null, "--skip-secrets");
        Assert.Equal(30, result.ExitCode);
        Assert.False(report.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public async Task Two_skills_each_with_a_fake_secret_are_both_reported_from_one_report()
    {
        using var repo = GateSampleRepo.FromFixture("secrets", "two-secrets");
        var report = Path.Combine(GateSampleRepo.FixturesRoot, "secrets", "gitleaks-report-two.json");
        var (result, json) = await RunAsync(repo, null, "--secrets-report", report, "--secrets-report", report);
        Assert.Equal(30, result.ExitCode);
        var secrets = Issues(json).Where(i => i.Code == "SH-E301").ToList();
        Assert.Equal(["skills/team-a/one/SKILL.md", "skills/team-b/two/SKILL.md"], secrets.Select(s => s.Skill));
    }

    [Fact]
    public async Task Only_non_skill_changes_run_repository_checks()
    {
        using var repo = GateSampleRepo.Empty();
        repo.Repo.Write("registry/policy/approved-teams.txt", "@example-org/dev-team-a\n");
        repo.CommitHead();
        var (result, report) = await RunAsync(repo, null, "--secrets-report", repo.EmptyReport);
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(report.GetProperty("skills").EnumerateArray());
        Assert.Equal("SH-W305", Assert.Single(Issues(report)).Code);
    }

    [Fact]
    public async Task Annotations_and_summary_outputs()
    {
        using var repo = GateSampleRepo.FromFixture("gate", "unregistered-command");
        var summary = repo.TempFile("summary.md");
        var result = await RegistryCliRunner.RunProcessAsync([.. repo.GateArgs("--secrets-report", repo.EmptyReport, "--summary", summary, "--annotations")]);
        Assert.Equal(30, result.ExitCode);
        var line = Assert.Single(result.Stdout.TrimEnd('\n').Split('\n'));
        Assert.StartsWith("::error file=skills/team-a/cleanup/scripts/clean.ps1,line=2,title=SH-E302::", line);
        var markdown = await File.ReadAllTextAsync(summary);
        Assert.Contains("### skills/team-a/cleanup/SKILL.md（cleanup）：失敗", markdown);
    }

    [Fact]
    public async Task Bad_ref_is_usage_error()
    {
        using var repo = GateSampleRepo.FromFixture("gate", "valid");
        var result = await RegistryCliRunner.RunProcessAsync(["gate", "--repo", repo.Repo.Root, "--base", "no-such-ref", "--head", repo.Head, "--skip-secrets"]);
        Assert.Equal(64, result.ExitCode);
        Assert.Contains("SH-E390", result.Stderr);
    }
}
