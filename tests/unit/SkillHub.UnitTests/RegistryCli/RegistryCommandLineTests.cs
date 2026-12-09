using SkillHub.Domain;
using SkillHub.Registry.Cli;

namespace SkillHub.UnitTests.RegistryCli;

// T013：contracts/registry-cli.md 的參數規則；錯誤一律 SH-E390／結束碼 64
public class RegistryCommandLineTests
{
    private static RegistryOptions Ok(params string[] args)
    {
        var result = RegistryCommandLine.Parse(args);
        Assert.True(result.Options is not null, result.Error);
        return result.Options!;
    }

    private static string Fail(params string[] args)
    {
        var result = RegistryCommandLine.Parse(args);
        Assert.Null(result.Options);
        Assert.NotNull(result.Error);
        Assert.StartsWith(ErrorCodes.RegistryUsageError, result.Error, StringComparison.Ordinal);
        return result.Error!;
    }

    private static readonly string[] Gate = ["gate", "--repo", ".", "--base", "b", "--head", "h"];
    private static readonly string[] Publish = ["publish", "--repo", ".", "--tag", "pr-check@1.0.0", "--github", "o/r"];

    [Fact]
    public void Gate_with_all_options()
    {
        var o = Ok([.. Gate, "--secrets-report", "a.json", "--secrets-report", "b.json", "--index", "i.json", "--out", "r.json", "--summary", "s.md", "--annotations", "--verbose"]);

        Assert.Equal(RegistryCommand.Gate, o.Command);
        Assert.Equal(".", o.Repo);
        Assert.Equal("b", o.Base);
        Assert.Equal("h", o.Head);
        Assert.Equal(["a.json", "b.json"], o.SecretsReports);
        Assert.False(o.SkipSecrets);
        Assert.Equal("i.json", o.Index);
        Assert.Equal("r.json", o.Out);
        Assert.Equal("s.md", o.Summary);
        Assert.True(o.Annotations);
        Assert.True(o.Verbose);
        Assert.Equal(RegistryOutputFormat.Text, o.Format);
    }

    [Fact]
    public void Gate_skip_secrets_and_json_format()
    {
        var o = Ok([.. Gate, "--skip-secrets", "--format", "json"]);

        Assert.True(o.SkipSecrets);
        Assert.Empty(o.SecretsReports);
        Assert.Equal(RegistryOutputFormat.Json, o.Format);
    }

    [Theory]
    [InlineData("--repo")]
    [InlineData("--base")]
    [InlineData("--head")]
    public void Gate_missing_required_option(string missing)
    {
        var args = new List<string>(Gate) { "--skip-secrets" };
        var i = args.IndexOf(missing);
        args.RemoveRange(i, 2);

        Assert.Contains(missing, Fail([.. args]), StringComparison.Ordinal);
    }

    [Fact]
    public void Gate_without_secrets_report_parses_and_fails_later_as_sh_e313()
    {
        var o = Ok(Gate);
        Assert.Empty(o.SecretsReports);
        Assert.False(o.SkipSecrets);
    }

    [Fact]
    public void Gate_secrets_report_and_skip_are_exclusive() => Fail([.. Gate, "--secrets-report", "a.json", "--skip-secrets"]);

    [Fact]
    public void Gate_annotations_and_format_are_exclusive() => Fail([.. Gate, "--skip-secrets", "--annotations", "--format", "text"]);

    [Fact]
    public void Gate_rejects_index_lock_timeout() => Fail([.. Gate, "--skip-secrets", "--index-lock-timeout", "5"]);

    [Fact]
    public void Publish_defaults_and_options()
    {
        var o = Ok([.. Publish, "--secrets-report", "s.json"]);

        Assert.Equal(RegistryCommand.Publish, o.Command);
        Assert.Equal("pr-check@1.0.0", o.Tag);
        Assert.Equal("o/r", o.GitHub);
        Assert.Equal(TimeSpan.FromMinutes(10), o.IndexLockTimeout);
        Assert.False(o.DryRun);

        var dry = Ok([.. Publish, "--skip-secrets", "--dry-run", "--store", "st", "--index-lock-timeout", "3", "--format", "json"]);
        Assert.True(dry.DryRun);
        Assert.Equal("st", dry.Store);
        Assert.Equal(TimeSpan.FromMinutes(3), dry.IndexLockTimeout);
    }

    [Fact]
    public void Publish_without_secrets_report_parses_and_fails_later_as_sh_e313() => Assert.Empty(Ok(Publish).SecretsReports);

    [Fact]
    public void Publish_secrets_report_and_skip_are_exclusive() => Fail([.. Publish, "--secrets-report", "a", "--skip-secrets"]);

    [Fact]
    public void Publish_dry_run_and_store_go_together()
    {
        Fail([.. Publish, "--skip-secrets", "--dry-run"]);
        Fail([.. Publish, "--skip-secrets", "--store", "st"]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public void Index_lock_timeout_must_be_positive_minutes(string value) => Fail([.. Publish, "--skip-secrets", "--index-lock-timeout", value]);

    [Fact]
    public void Index_with_github_or_store()
    {
        var gh = Ok("index", "--repo", ".", "--github", "o/r", "--index-lock-timeout", "2");
        Assert.Equal(RegistryCommand.Index, gh.Command);
        Assert.Equal("o/r", gh.GitHub);
        Assert.Equal(TimeSpan.FromMinutes(2), gh.IndexLockTimeout);

        var store = Ok("index", "--repo", ".", "--store", "st", "--as-of", "2026-12-04");
        Assert.Equal("st", store.Store);
        Assert.Equal(new DateOnly(2026, 12, 4), store.AsOf);
    }

    [Fact]
    public void Index_github_and_store_are_exclusive_and_one_is_required()
    {
        Fail("index", "--repo", ".", "--github", "o/r", "--store", "st");
        Fail("index", "--repo", ".");
    }

    [Theory]
    [InlineData("2026-13-01")]
    [InlineData("2026/12/04")]
    [InlineData("20261204")]
    public void Index_as_of_must_be_a_date(string value) => Fail("index", "--repo", ".", "--store", "st", "--as-of", value);

    [Fact]
    public void Coverage_options_and_inputs()
    {
        var o = Ok("coverage", "--threshold", "80", "--assemblies", "SkillHub.Domain,SkillHub.Application", "--max-skipped", "0", "a.cobertura.xml", "b.trx");

        Assert.Equal(RegistryCommand.Coverage, o.Command);
        Assert.Equal(80m, o.Threshold);
        Assert.Equal(["SkillHub.Domain", "SkillHub.Application"], o.Assemblies);
        Assert.Equal(0, o.MaxSkipped);
        Assert.Equal(["a.cobertura.xml", "b.trx"], o.Inputs);
    }

    [Theory]
    [InlineData("--threshold", "101")]
    [InlineData("--threshold", "x")]
    [InlineData("--max-skipped", "-1")]
    [InlineData("--assemblies", ",")]
    public void Coverage_rejects_invalid_values(string option, string value)
    {
        var args = new List<string> { "coverage", "--threshold", "80", "--assemblies", "A", "--max-skipped", "0", "a.xml" };
        args[args.IndexOf(option) + 1] = value;

        Fail([.. args]);
    }

    [Fact]
    public void Coverage_requires_inputs_and_options()
    {
        Fail("coverage", "--threshold", "80", "--assemblies", "A", "--max-skipped", "0");
        Fail("coverage", "--assemblies", "A", "--max-skipped", "0", "a.xml");
    }

    [Theory]
    [InlineData("deploy")]
    [InlineData("--repo")]
    public void Unknown_command(string command) => Fail(command, "--repo", ".");

    [Fact]
    public void Missing_command() => Fail();

    [Fact]
    public void Unknown_option() => Fail([.. Gate, "--skip-secrets", "--bogus"]);

    [Fact]
    public void Option_without_value() => Fail([.. Gate, "--skip-secrets", "--out"]);

    [Fact]
    public void Repeated_single_value_option() => Fail([.. Gate, "--skip-secrets", "--out", "a", "--out", "b"]);

    [Fact]
    public void Invalid_format() => Fail([.. Gate, "--skip-secrets", "--format", "xml"]);

    [Fact]
    public void Help_and_version()
    {
        Assert.Equal(RegistryCommand.Help, Ok("--help").Command);
        Assert.Equal(RegistryCommand.Help, Ok("gate", "-h").Command);
        Assert.Equal(RegistryCommand.Version, Ok("--version").Command);
    }

    [Fact]
    public async Task App_returns_64_and_SH_E390_on_stderr_for_usage_errors()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await RegistryCliApp.RunAsync(["gate", "--repo", "."], stdout, stderr);

        Assert.Equal(RegistryExitCodes.UsageError, code);
        Assert.Equal(64, code);
        Assert.Equal(string.Empty, stdout.ToString());
        Assert.StartsWith(ErrorCodes.RegistryUsageError, stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task App_prints_help_and_version()
    {
        var stdout = new StringWriter();

        Assert.Equal(0, await RegistryCliApp.RunAsync(["--version"], stdout, new StringWriter()));
        Assert.StartsWith("skillhub-registry ", stdout.ToString(), StringComparison.Ordinal);

        stdout = new StringWriter();
        Assert.Equal(0, await RegistryCliApp.RunAsync(["--help"], stdout, new StringWriter()));
        Assert.Contains("skillhub-registry gate", stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Exit_codes_match_contract()
    {
        Assert.Equal(0, RegistryExitCodes.Success);
        Assert.Equal(30, RegistryExitCodes.GateFailed);
        Assert.Equal(31, RegistryExitCodes.PublishFailed);
        Assert.Equal(32, RegistryExitCodes.IndexConflict);
        Assert.Equal(33, RegistryExitCodes.CoverageFailed);
        Assert.Equal(64, RegistryExitCodes.UsageError);
        Assert.Equal(70, RegistryExitCodes.InternalError);
        Assert.Equal(75, RegistryExitCodes.ExternalUnavailable);
    }
}
