using System.Reflection;
using System.Text.RegularExpressions;
using SkillHub.Application.Installer;
using SkillHub.Domain.Installer;
using SkillHub.Infrastructure.Installer;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Architecture;

// 004 T019：Domain/Installer 不參考 I/O；Cli 中啟動程序的只能是 Adapters/GitCredentialSource.cs（US2 T048 加入）且只啟動 git；
// Domain、Application、Infrastructure 仍不參考 System.Diagnostics.Process（既有斷言不放寬，QA F1）
public class InstallerArchitectureTests
{
    private static IEnumerable<string> Sources(string relative) =>
        Directory.EnumerateFiles(RepoPaths.Combine(relative.Split('/')), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    [Fact]
    public void Installer_sources_exist() => Assert.True(Sources("src/SkillHub.Domain/Installer").Count() >= 10);

    [Theory]
    [InlineData(@"\bFile\.")]
    [InlineData(@"\bDirectory\.")]
    [InlineData(@"\bFileStream\b")]
    [InlineData(@"\bFileInfo\b")]
    [InlineData(@"\bDirectoryInfo\b")]
    [InlineData(@"\bHttpClient\b")]
    [InlineData(@"\bProcess\b")]
    [InlineData(@"\bEnvironment\.")]
    [InlineData(@"DateTime(Offset)?\.(Utc)?Now")]
    public void Domain_installer_has_no_io(string pattern)
    {
        foreach (var file in Sources("src/SkillHub.Domain/Installer"))
        {
            Assert.DoesNotMatch(new Regex(pattern), File.ReadAllText(file));
        }
    }

    [Theory]
    [InlineData(@"\b(File|Directory)\.")]
    [InlineData(@"\bFileStream\b")]
    [InlineData(@"\bHttpClient\b")]
    [InlineData(@"DateTime(Offset)?\.(Utc)?Now")]
    public void Application_installer_uses_ports_and_time_provider(string pattern)
    {
        foreach (var file in Sources("src/SkillHub.Application/Installer"))
        {
            Assert.DoesNotMatch(new Regex(pattern), File.ReadAllText(file));
        }
    }

    [Theory]
    [InlineData(typeof(VersionSelector))]
    [InlineData(typeof(InstallUseCase))]
    [InlineData(typeof(RegistryHttpClient))]
    public void Inner_layers_do_not_reference_process_apis(Type marker) =>
        Assert.DoesNotContain("System.Diagnostics.Process", marker.Assembly.GetReferencedAssemblies().Select(a => a.Name));

    [Fact]
    public void Cli_starts_processes_only_in_git_credential_source_and_only_git()
    {
        var root = RepoPaths.Combine("src", "SkillHub.Cli");
        var starters = Sources("src/SkillHub.Cli")
            .Where(f => File.ReadAllText(f).Contains("ProcessStartInfo", StringComparison.Ordinal) || File.ReadAllText(f).Contains("Process.Start", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .ToList();

        // US1 尚未加入 GitCredentialSource（US2 T048）：此時 Cli 不得啟動任何程序；加入後只能是這一個檔案
        Assert.True(starters.Count == 0 || starters.SequenceEqual(["Adapters/GitCredentialSource.cs"]), string.Join(", ", starters));
        foreach (var file in starters)
        {
            var source = File.ReadAllText(Path.Combine(root, file));
            Assert.Contains("FileName = \"git\"", source, StringComparison.Ordinal);
            Assert.Contains("UseShellExecute = false", source, StringComparison.Ordinal);
            Assert.DoesNotContain("UseShellExecute = true", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Domain_installer_types_live_in_domain()
    {
        Assert.Equal("SkillHub.Domain", typeof(AgentsMdDocument).Assembly.GetName().Name);
        Assert.DoesNotContain("SkillHub.Infrastructure", typeof(InstallUseCase).Assembly.GetReferencedAssemblies().Select(a => a.Name));
        Assert.DoesNotContain("SkillHub.Application", typeof(VersionSelector).Assembly.GetReferencedAssemblies().Select(a => a.Name));
    }
}
