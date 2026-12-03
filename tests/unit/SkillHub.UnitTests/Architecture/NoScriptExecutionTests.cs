using System.Reflection;
using SkillHub.Application;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.Architecture;

// T034：FR-005「格式驗證 MUST NOT 執行腳本」
public class NoScriptExecutionTests
{
    [Fact]
    public void File_system_port_only_exposes_metadata_queries()
    {
        var methods = typeof(ISkillFileSystem).GetMethods();

        Assert.NotEmpty(methods);
        Assert.All(methods, m => Assert.Equal(typeof(bool), m.ReturnType));
        Assert.DoesNotContain(methods, m => m.Name.Contains("Read", StringComparison.OrdinalIgnoreCase) || m.Name.Contains("Open", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(typeof(ValidationIssue))]
    [InlineData(typeof(ValidateSkillsUseCase))]
    [InlineData(typeof(FileSkillDocumentReader))]
    public void Validation_layers_do_not_reference_process_apis(Type marker)
    {
        var references = marker.Assembly.GetReferencedAssemblies().Select(a => a.Name);

        Assert.DoesNotContain("System.Diagnostics.Process", references);
    }
}
