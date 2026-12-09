using System.Reflection;
using SkillHub.Application;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure;
using SkillHub.Registry.Cli;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Architecture;

// T012：research R1、R2 — skillhub-registry 是獨立組合根；只有 GitCli 可以啟動外部程序，而且只能啟動 git
public class RegistryArchitectureTests
{
    private static readonly Assembly RegistryCli = typeof(RegistryCliApp).Assembly;

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    public void Assembly_name_is_skillhub_registry() => Assert.Equal("skillhub-registry", RegistryCli.GetName().Name);

    [Theory]
    [InlineData("skillhub")]
    [InlineData("SkillHub.Web")]
    public void Registry_cli_does_not_reference_other_composition_roots(string forbidden) =>
        Assert.DoesNotContain(forbidden, References(RegistryCli));

    [Theory]
    [InlineData(typeof(ValidationIssue))]
    [InlineData(typeof(ValidateSkillsUseCase))]
    [InlineData(typeof(FileSkillDocumentReader))]
    public void Inner_layers_still_do_not_reference_process_apis(Type marker) =>
        Assert.DoesNotContain("System.Diagnostics.Process", References(marker.Assembly));

    [Fact]
    public void Only_GitCli_starts_processes_and_only_git()
    {
        var root = RepoPaths.Combine("src", "SkillHub.Registry.Cli");
        var sources = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

        var starters = sources
            .Where(f => File.ReadAllText(f).Contains("ProcessStartInfo", StringComparison.Ordinal) || File.ReadAllText(f).Contains("Process.Start", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .ToList();

        Assert.Equal(["Adapters/GitCli.cs"], starters);
        var gitCli = File.ReadAllText(Path.Combine(root, "Adapters", "GitCli.cs"));
        Assert.Contains("FileName = \"git\"", gitCli, StringComparison.Ordinal);
        Assert.Contains("UseShellExecute = false", gitCli, StringComparison.Ordinal);
        Assert.DoesNotContain("UseShellExecute = true", gitCli, StringComparison.Ordinal);
    }

    [Fact]
    public void Other_source_projects_never_start_processes()
    {
        string[] projects = ["SkillHub.Domain", "SkillHub.Application", "SkillHub.Infrastructure"];

        foreach (var project in projects)
        {
            var dir = RepoPaths.Combine("src", project);
            var offenders = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Where(f => File.ReadAllText(f).Contains("ProcessStartInfo", StringComparison.Ordinal));
            Assert.Empty(offenders);
        }
    }
}
