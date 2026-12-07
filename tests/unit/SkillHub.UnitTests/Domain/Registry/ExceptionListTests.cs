using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.UnitTests.Domain.Registry;

// T024：contracts/registry-files.md §1（YAML 解析＋欄位規則）
public class ExceptionListTests
{
    private const string ExFile = "skills/x/skillhub-exceptions.yml";

    private static (ExceptionList? List, IReadOnlyList<GateIssue> Errors) Load(string yaml)
    {
        var read = new ExceptionListReader().Read(yaml, ExFile);
        return read.Error is not null ? (null, [read.Error]) : ExceptionList.Create(read.Entries!, ExFile);
    }

    [Fact]
    public void Valid_list_is_created_and_backslashes_are_normalised()
    {
        var (list, errors) = Load("exceptions:\n  - file: scripts\\clean.ps1\n    line: \"Remove-Item -Recurse -Force $env:TEMP/x\"\n    reason: 清除暫存\n");
        Assert.Empty(errors);
        var entry = Assert.Single(list!.Entries);
        Assert.Equal("scripts/clean.ps1", entry.File);
        Assert.Equal("Remove-Item -Recurse -Force $env:TEMP/x", entry.Line);
        Assert.Equal(2, entry.SourceLine);
    }

    [Fact]
    public void Empty_list_is_valid() => Assert.Empty(Load("exceptions: []").List!.Entries);

    [Theory]
    [InlineData("exceptions:\n  - line: x\n    reason: r\n", "缺少 file", 2)]
    [InlineData("exceptions:\n  - file: a.ps1\n    reason: r\n", "缺少 line", 2)]
    [InlineData("exceptions:\n  - file: a.ps1\n    line: x\n", "缺少 reason", 2)]
    [InlineData("exceptions:\n  - file: a.ps1\n    line: x\n    reason: \"  \"\n", "reason", 2)]
    [InlineData("exceptions:\n  - file: /etc/a.ps1\n    line: x\n    reason: r\n", "絕對路徑", 2)]
    [InlineData("exceptions:\n  - file: C:\\a.ps1\n    line: x\n    reason: r\n", "絕對路徑", 2)]
    [InlineData("exceptions:\n  - file: ../a.ps1\n    line: x\n    reason: r\n", "..", 2)]
    [InlineData("exceptions:\n  - file: a.ps1\n    line: x\n    reason: r\n    approved: yes\n", "不允許的鍵", 2)]
    [InlineData("exceptions:\n  - file: a.ps1\n    line: x\n    reason: r\n  - file: a.ps1\n    line: x\n    reason: r2\n", "重複", 5)]
    public void Field_rule_violations_invalidate_the_whole_list(string yaml, string expected, int line)
    {
        var (list, errors) = Load(yaml);
        Assert.Null(list);
        var error = Assert.Single(errors);
        Assert.Equal(ErrorCodes.InvalidExceptionList, error.Code);
        Assert.Contains(expected, error.Message);
        Assert.Equal(line, error.Line);
        Assert.Equal(ExFile, error.File);
    }

    [Theory]
    [InlineData("exceptions: [", 1)]
    [InlineData("other: 1", 1)]
    [InlineData("- a\n- b\n", 1)]
    [InlineData("exceptions: abc", 1)]
    [InlineData("exceptions:\n  - just-text\n", 2)]
    public void Structural_errors_are_sh_e303(string yaml, int line)
    {
        var (list, errors) = Load(yaml);
        Assert.Null(list);
        Assert.Equal(ErrorCodes.InvalidExceptionList, Assert.Single(errors).Code);
        Assert.Equal(line, errors[0].Line);
    }

    [Fact]
    public void Leading_and_trailing_spaces_in_line_are_content()
    {
        var (list, _) = Load("exceptions:\n  - file: a.ps1\n    line: \"  rm -rf x \"\n    reason: r\n");
        Assert.Equal("  rm -rf x ", list!.Entries[0].Line);
    }
}
