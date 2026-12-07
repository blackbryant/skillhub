using SkillHub.Application.Registry.Coverage;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.UnitTests.Infrastructure.Registry;

// T055：Cobertura（coverlet 格式）
public class CoberturaReaderTests
{
    internal const string Sample = """
        <?xml version="1.0" encoding="utf-8"?>
        <coverage line-rate="0.5" version="1.9">
          <sources>
            <source>C:\repo\src\</source>
          </sources>
          <packages>
            <package name="SkillHub.Domain" line-rate="0.5">
              <classes>
                <class name="SkillHub.Domain.A" filename="SkillHub.Domain\Rules\A.cs" line-rate="0.5">
                  <methods>
                    <method name="M" signature="()">
                      <lines><line number="10" hits="1" branch="False" /></lines>
                    </method>
                  </methods>
                  <lines>
                    <line number="10" hits="1" branch="False" />
                    <line number="11" hits="0" branch="False" />
                  </lines>
                </class>
              </classes>
            </package>
            <package name="SkillHub.Web" line-rate="0">
              <classes>
                <class name="X" filename="SkillHub.Web\X.cs"><lines><line number="1" hits="0" /></lines></class>
              </classes>
            </package>
          </packages>
        </coverage>
        """;

    [Fact]
    public void Reads_class_level_lines_with_normalised_paths()
    {
        var lines = CoberturaReader.Read(Sample);
        Assert.Equal(3, lines.Count);
        var a = lines.Where(l => l.Assembly == "SkillHub.Domain").ToList();
        Assert.Equal([10, 11], a.Select(l => l.Number));
        Assert.All(a, l => Assert.Equal("C:/repo/src/SkillHub.Domain/Rules/A.cs", l.File));
        Assert.Equal(1, a[0].Hits);
        Assert.Equal(0, a[1].Hits);
    }

    [Fact]
    public void Absolute_filename_is_kept()
    {
        var lines = CoberturaReader.Read("""<coverage><sources><source>/a</source><source>/b</source></sources><packages><package name="P"><classes><class filename="/src/x.cs"><lines><line number="1" hits="3"/></lines></class></classes></package></packages></coverage>""");
        Assert.Equal("/src/x.cs", Assert.Single(lines).File);
    }

    [Theory]
    [InlineData("not xml")]
    [InlineData("<TestRun />")]
    public void Malformed_input_throws(string text) => Assert.Throws<CoverageInputException>(() => CoberturaReader.Read(text));
}

public class TrxReaderTests
{
    internal const string Sample = """
        <?xml version="1.0" encoding="utf-8"?>
        <TestRun id="1" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
          <Results>
            <UnitTestResult testName="A.Passes" outcome="Passed" />
            <UnitTestResult testName="A.Fails" outcome="Failed" />
            <UnitTestResult testName="A.Symlink" outcome="NotExecuted" />
          </Results>
        </TestRun>
        """;

    [Fact]
    public void Not_executed_counts_as_skipped_with_name()
    {
        var outcomes = TrxReader.Read(Sample);
        Assert.Equal(
            [("A.Passes", TestOutcomeKind.Passed), ("A.Fails", TestOutcomeKind.Failed), ("A.Symlink", TestOutcomeKind.Skipped)],
            outcomes.Select(o => (o.Name, o.Kind)));
    }

    [Fact]
    public void Non_trx_root_throws() => Assert.Throws<CoverageInputException>(() => TrxReader.Read("<coverage />"));
}
