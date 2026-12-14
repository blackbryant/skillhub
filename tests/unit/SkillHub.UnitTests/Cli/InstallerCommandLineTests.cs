using SkillHub.Cli;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.Cli;

// 004 T007：contracts/cli-installer.md §1 每個選項；錯誤一律 SH-E190，不連線、不讀檔
public class InstallerCommandLineTests
{
    private static CliOptions Ok(params string[] args)
    {
        var result = CommandLineParser.Parse(args);
        Assert.True(result.Options is not null, result.Error);
        return result.Options!;
    }

    private static void Rejected(params string[] args)
    {
        var result = CommandLineParser.Parse(args);
        Assert.Null(result.Options);
        Assert.StartsWith("SH-E190 ", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_parses_name_version_targets_and_defaults_codex_mode()
    {
        var options = Ok("install", "pr-check@1.4.0-beta.1", "--target", "codex", "--target", "claude,codex", "--force", "--registry", "contoso");

        Assert.Equal(CliCommand.Install, options.Command);
        var installer = options.Installer!;
        Assert.Equal("pr-check", installer.SkillName);
        Assert.Equal("1.4.0-beta.1", installer.Version!.ToString());
        Assert.Equal([CliTarget.Claude, CliTarget.Codex], installer.Targets);
        Assert.Equal(InstallMode.Native, installer.CodexMode);
        Assert.True(installer.Force);
        Assert.Equal("contoso", installer.RegistryName);
    }

    [Fact]
    public void Install_accepts_agents_md_mode_and_common_options()
    {
        var options = Ok("install", "pr-check", "--target", "codex", "--codex-mode", "agents-md", "--ci", "--verbose", "--scope", "project");

        Assert.Equal(InstallMode.AgentsMd, options.Installer!.CodexMode);
        Assert.Equal(OutputFormat.Json, options.Format);
        Assert.True(options.Ci);
        Assert.True(options.Verbose);
    }

    [Fact]
    public void Install_requires_target() => Rejected("install", "pr-check");

    [Fact]
    public void Install_requires_name() => Rejected("install", "--target", "claude");

    [Theory]
    [InlineData("gemini")] // skillhub-allow-gemini: 舊 CLI 名稱必須被拒絕（FR-003）
    [InlineData("cursor")]
    [InlineData("")]
    [InlineData("claude,")]
    [InlineData("Claude")]
    public void Unknown_cli_is_rejected(string target) => Rejected("install", "pr-check", "--target", target);

    [Fact]
    public void User_scope_is_rejected() => Rejected("install", "pr-check", "--target", "claude", "--scope", "user");

    [Fact]
    public void Unknown_scope_is_rejected() => Rejected("install", "pr-check", "--target", "claude", "--scope", "global");

    [Fact]
    public void Codex_mode_without_codex_is_rejected() => Rejected("install", "pr-check", "--target", "claude", "--codex-mode", "agents-md");

    [Fact]
    public void Codex_mode_value_is_checked() => Rejected("install", "pr-check", "--target", "codex", "--codex-mode", "fallback");

    [Theory]
    [InlineData("pr-check@1.2")]
    [InlineData("pr-check@v1.2.0")]
    [InlineData("pr-check@1.2.0+build.1")]
    [InlineData("pr-check@")]
    [InlineData("PR-Check")]
    [InlineData("pr_check")]
    public void Bad_name_or_version_is_rejected(string spec) => Rejected("install", spec, "--target", "claude");

    [Fact]
    public void Major_with_version_is_rejected() => Rejected("update", "pr-check@1.3.0", "--major");

    [Fact]
    public void Major_is_only_for_update() => Rejected("install", "pr-check", "--target", "claude", "--major");

    [Fact]
    public void Update_accepts_optional_name_targets_major_and_force()
    {
        var all = Ok("update");
        var one = Ok("update", "pr-check", "--target", "codex", "--major", "--force");

        Assert.Equal(CliCommand.Update, all.Command);
        Assert.Null(all.Installer!.SkillName);
        Assert.Empty(all.Installer.Targets);
        Assert.True(one.Installer!.Major);
        Assert.True(one.Installer.Force);
        Assert.Equal([CliTarget.Codex], one.Installer.Targets);
    }

    [Fact]
    public void Update_does_not_accept_codex_mode() => Rejected("update", "pr-check", "--target", "codex", "--codex-mode", "native");

    [Fact]
    public void Uninstall_with_version_is_rejected() => Rejected("uninstall", "pr-check@1.0.0");

    [Fact]
    public void Uninstall_requires_name() => Rejected("uninstall");

    [Fact]
    public void Uninstall_accepts_targets_and_force()
    {
        var options = Ok("uninstall", "pr-check", "--target", "antigravity", "--force");

        Assert.Equal(CliCommand.Uninstall, options.Command);
        Assert.Equal([CliTarget.Antigravity], options.Installer!.Targets);
    }

    [Theory]
    [InlineData("update")]
    [InlineData("uninstall")]
    [InlineData("list")]
    public void Registry_is_only_for_install_and_search(string command)
    {
        var args = command == "uninstall" ? new[] { command, "pr-check", "--registry", "official" } : new[] { command, "--registry", "official" };
        Rejected(args);
    }

    [Theory]
    [InlineData("--target", "claude")]
    [InlineData("--force", null)]
    [InlineData("--major", null)]
    [InlineData("--codex-mode", "native")]
    public void List_rejects_write_options(string option, string? value) =>
        Rejected(value is null ? ["list", option] : ["list", option, value]);

    [Fact]
    public void List_rejects_arguments() => Rejected("list", "pr-check");

    [Fact]
    public void Search_accepts_keyword_and_registry()
    {
        var options = Ok("search", "PR", "--registry", "official", "--format", "json");

        Assert.Equal(CliCommand.Search, options.Command);
        Assert.Equal("PR", options.Installer!.Keyword);
        Assert.Equal("official", options.Installer.RegistryName);
        Assert.Equal(OutputFormat.Json, options.Format);
    }

    [Fact]
    public void Search_rejects_force() => Rejected("search", "--force");

    [Theory]
    [InlineData("--unknown")]
    [InlineData("--format")]
    [InlineData("--registry")]
    public void Unknown_or_incomplete_options_are_rejected(string option) => Rejected("install", "pr-check", "--target", "claude", option);

    [Fact]
    public void Two_names_are_rejected() => Rejected("install", "a", "b", "--target", "claude");

    [Fact]
    public void Existing_commands_are_unchanged()
    {
        Assert.Equal(CliCommand.Validate, Ok("validate", "skills").Command);
        Assert.Equal(CliCommand.Convert, Ok("convert", "skills", "--out", "o", "--target", "claude").Command);
        Assert.Null(Ok("validate", "skills").Installer);
    }

    [Fact]
    public void Usage_mentions_installer_commands()
    {
        Assert.Contains("skillhub install <name>[@<version>] --target <cli>", CommandLineParser.Usage, StringComparison.Ordinal);
        Assert.Contains("skillhub search [<keyword>]", CommandLineParser.Usage, StringComparison.Ordinal);
    }
}
