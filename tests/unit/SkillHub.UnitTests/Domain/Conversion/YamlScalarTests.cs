using SkillHub.Domain.Conversion;
using YamlDotNet.RepresentationModel;

namespace SkillHub.UnitTests.Domain.Conversion;

// 002 T005：contracts/output-formats.md §3a 的 YAML 雙引號字串
public class YamlScalarTests
{
    [Theory]
    [InlineData("plain", "\"plain\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    [InlineData("a\\b", "\"a\\\\b\"")]
    [InlineData("tab\there", "\"tab\\u0009here\"")]
    [InlineData("\u0001\u001F\u007F", "\"\\u0001\\u001F\\u007F\"")]
    [InlineData("中文 🚀", "\"中文 🚀\"")]
    [InlineData("", "\"\"")]
    public void Escapes_backslash_quote_and_control_characters(string value, string expected) =>
        Assert.Equal(expected, YamlScalar.DoubleQuoted(value));

    [Theory]
    [InlineData("plain")]
    [InlineData("say \"hi\" \\ bye")]
    [InlineData("- 開頭是連字號")]
    [InlineData(": 開頭是冒號")]
    [InlineData("# 不是註解")]
    [InlineData("尾端空白  ")]
    [InlineData("tab\t與控制字元\u0007")]
    [InlineData("中文、emoji 🚀👍🏽、組合字 é")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("1.20")]
    [InlineData("@example-org/dev-team-a")]
    [InlineData("\u0085\u2028\u2029")]
    public void Round_trips_through_yamldotnet(string value)
    {
        var yaml = new YamlStream();
        yaml.Load(new StringReader("key: " + YamlScalar.DoubleQuoted(value) + "\n"));

        var root = (YamlMappingNode)yaml.Documents[0].RootNode;
        var scalar = (YamlScalarNode)root.Children[new YamlScalarNode("key")];
        Assert.Equal(value, scalar.Value);
    }
}
