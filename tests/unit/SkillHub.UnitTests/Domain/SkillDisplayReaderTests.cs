using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Domain;

// 006 T023：目錄顯示用的欄位，讀不到就是 null（data-model SkillDisplayInfo、FR-002）
public class SkillDisplayReaderTests
{
    [Fact]
    public void Reads_all_display_fields_and_name_line()
    {
        var info = SkillDisplayReader.Read(TestDocs.Parse(TestDocs.Md(TestDocs.ValidFrontmatter)));

        Assert.Equal("pr-check", info.Name);
        Assert.Equal(2, info.NameLine);
        Assert.Equal("1.2.0", info.Version);
        Assert.Equal("提交 PR 前執行檢查", info.Description);
        Assert.Equal("@example-org/dev-team-a", info.Owner);
        Assert.Equal([CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity], info.Targets);
    }

    [Fact]
    public void Non_scalar_values_are_null()
    {
        var info = SkillDisplayReader.Read(TestDocs.Parse(TestDocs.Md("name: [a, b]\nversion: { x: 1 }\ndescription:\n  - 一\nowner:\ntargets: claude\n")));

        Assert.Null(info.Name);
        Assert.Null(info.NameLine);
        Assert.Null(info.Version);
        Assert.Null(info.Description);
        Assert.Null(info.Owner);
        Assert.Empty(info.Targets);
    }

    [Fact]
    public void Targets_keep_only_valid_distinct_values_in_order()
    {
        var info = SkillDisplayReader.Read(TestDocs.Parse(TestDocs.Md("name: demo\ntargets: [antigravity, copilot, Claude, antigravity, claude, [x]]\n")));

        Assert.Equal([CliTarget.Antigravity, CliTarget.Claude], info.Targets);
    }

    [Fact]
    public void Invalid_values_are_still_shown_because_display_does_not_validate()
    {
        var info = SkillDisplayReader.Read(TestDocs.Parse(TestDocs.Md("name: Bad_Name\nversion: v1\n")));

        Assert.Equal("Bad_Name", info.Name);
        Assert.Equal("v1", info.Version);
    }

    [Fact]
    public void Missing_document_gives_an_empty_display()
    {
        var info = SkillDisplayReader.Read(null);

        Assert.Null(info.Name);
        Assert.Null(info.Version);
        Assert.Null(info.Description);
        Assert.Null(info.Owner);
        Assert.Empty(info.Targets);
    }
}
