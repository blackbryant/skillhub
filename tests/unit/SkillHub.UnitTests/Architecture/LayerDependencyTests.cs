using System.Reflection;
using SkillHub.Application;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.Architecture;

// T004：Constitution IV — 依賴方向只能向內
public class LayerDependencyTests
{
    private static readonly Assembly Domain = typeof(ValidationIssue).Assembly;
    private static readonly Assembly Application = typeof(ValidateSkillsUseCase).Assembly;
    private static readonly Assembly Infrastructure = typeof(FileSkillDocumentReader).Assembly;
    private static readonly Assembly Cli = typeof(SkillHub.Cli.CliApp).Assembly;
    private static readonly Assembly Web = typeof(Program).Assembly;

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Theory]
    [InlineData("SkillHub.Application")]
    [InlineData("SkillHub.Infrastructure")]
    [InlineData("skillhub")]
    [InlineData("YamlDotNet")]
    [InlineData("Serilog")]
    public void Domain_does_not_reference_outer_layers_or_packages(string forbidden) =>
        Assert.DoesNotContain(forbidden, References(Domain));

    [Theory]
    [InlineData("SkillHub.Infrastructure")]
    [InlineData("skillhub")]
    [InlineData("YamlDotNet")]
    [InlineData("Serilog")]
    public void Application_does_not_reference_outer_layers(string forbidden) =>
        Assert.DoesNotContain(forbidden, References(Application));

    [Fact]
    public void Infrastructure_does_not_reference_cli() =>
        Assert.DoesNotContain("skillhub", References(Infrastructure));

    [Fact]
    public void Assembly_names_match_layers()
    {
        Assert.Equal("SkillHub.Domain", Domain.GetName().Name);
        Assert.Equal("SkillHub.Application", Application.GetName().Name);
        Assert.Equal("SkillHub.Infrastructure", Infrastructure.GetName().Name);
        Assert.Equal("skillhub", Cli.GetName().Name);
    }

    // 006 T005：Web 與 Cli 一樣是最外層；內層不能碰 ASP.NET
    [Fact]
    public void Inner_layers_do_not_reference_aspnetcore()
    {
        Assert.DoesNotContain(References(Domain), n => n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(References(Application), n => n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(References(Infrastructure), n => n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Web_does_not_reference_cli() =>
        Assert.DoesNotContain("skillhub", References(Web));

    [Fact]
    public void Web_does_not_reference_process_apis() =>
        Assert.DoesNotContain("System.Diagnostics.Process", References(Web));

    [Fact]
    public void Web_assembly_name() => Assert.Equal("SkillHub.Web", Web.GetName().Name);
}
