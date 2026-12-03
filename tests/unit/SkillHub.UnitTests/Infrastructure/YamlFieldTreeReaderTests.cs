using SkillHub.Domain.Model;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.Infrastructure;

// T006：research R2；行號為檔案行號（YAML 行號＋frontmatter 起始行）
public class YamlFieldTreeReaderTests
{
    private static FieldNode Read(string yaml, int startLine = 1)
    {
        var result = YamlFieldTreeReader.Read(yaml, startLine);
        Assert.Null(result.Error);
        return result.Root!;
    }

    [Fact]
    public void Reads_scalars_with_file_line_numbers()
    {
        var root = Read("name: pr-check\nversion: 1.2.0");

        Assert.Equal(FieldKind.Mapping, root.Kind);
        Assert.Equal("name", root.Entries[0].Key);
        Assert.Equal(2, root.Entries[0].KeyLine);
        Assert.Equal("pr-check", root.Entries[0].Value.Scalar);
        Assert.Equal(3, root.Entries[1].Value.Line);
    }

    [Fact]
    public void Line_offset_follows_frontmatter_start()
    {
        var root = Read("name: a", startLine: 5);

        Assert.Equal(6, root.Entries[0].Value.Line);
    }

    [Fact]
    public void Reads_flow_sequence_and_flow_mapping()
    {
        var root = Read("targets: [claude, codex]\nmin_cli: { claude: \"2.0\" }");

        var targets = root.Entries[0].Value;
        Assert.Equal(FieldKind.Sequence, targets.Kind);
        Assert.Equal(new[] { "claude", "codex" }, targets.Items.Select(i => i.Scalar));

        var minCli = root.Entries[1].Value;
        Assert.Equal(FieldKind.Mapping, minCli.Kind);
        Assert.Equal("claude", minCli.Entries[0].Key);
        Assert.Equal("2.0", minCli.Entries[0].Value.Scalar);
    }

    [Fact]
    public void Reads_block_sequence_items_with_their_own_lines()
    {
        var root = Read("scripts:\n  - scripts/a.ps1\n  - scripts/b.sh");

        var scripts = root.Entries[0].Value;
        Assert.Equal(FieldKind.Sequence, scripts.Kind);
        Assert.Equal(3, scripts.Items[0].Line);
        Assert.Equal(4, scripts.Items[1].Line);
    }

    [Fact]
    public void Keeps_original_key_order()
    {
        var root = Read("owner: '@o/t'\nname: a\ntargets: [claude]");

        Assert.Equal(new[] { "owner", "name", "targets" }, root.Entries.Select(e => e.Key));
    }

    [Theory]
    [InlineData("owner:")]
    [InlineData("owner: ~")]
    [InlineData("owner: null")]
    public void Plain_null_values_have_null_scalar(string yaml)
    {
        var root = Read(yaml);

        Assert.Equal(FieldKind.Scalar, root.Entries[0].Value.Kind);
        Assert.Null(root.Entries[0].Value.Scalar);
    }

    [Fact]
    public void Quoted_empty_string_is_not_null()
    {
        var root = Read("description: \"\"");

        Assert.Equal("", root.Entries[0].Value.Scalar);
    }

    [Fact]
    public void Empty_yaml_is_empty_mapping()
    {
        var root = Read("");

        Assert.Equal(FieldKind.Mapping, root.Kind);
        Assert.Empty(root.Entries);
    }
}
