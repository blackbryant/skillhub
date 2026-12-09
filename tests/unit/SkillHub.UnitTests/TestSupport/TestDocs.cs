using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;
using SkillHub.Infrastructure;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>把 SKILL.md 文字轉成 SkillDocument，並以假的檔案系統套用格式規則。</summary>
public static class TestDocs
{
    public const string SkillDir = "/skills/demo";
    public const string SkillPath = "/skills/demo/SKILL.md";

    public const string ValidFrontmatter =
        "name: pr-check\n" +
        "version: 1.2.0\n" +
        "description: 提交 PR 前執行檢查\n" +
        "owner: \"@example-org/dev-team-a\"\n" +
        "targets: [claude, codex, antigravity]\n";

    public static SkillDocument Parse(string skillMd)
    {
        var split = FrontmatterSplitter.Split(skillMd);
        Assert.True(split.IsValid, "測試資料的描述資訊區塊格式錯誤");
        var yaml = YamlFieldTreeReader.Read(split.Yaml, split.StartLine);
        Assert.Null(yaml.Error);
        return new SkillDocument(split.StartLine, split.EndLine, yaml.Root!, split.Body, split.BodyStartLine);
    }

    public static string Md(string frontmatter, string body = "# 指令\n內容\n") => $"---\n{frontmatter}---\n{body}";

    public static SkillValidationResult Validate(string frontmatter, string body = "# 指令\n內容\n", ISkillFileSystem? fs = null) =>
        SkillFormatRules.Validate(SkillPath, SkillDir, Parse(Md(frontmatter, body)), fs ?? new FakeFileSystem());

    public static ValidationIssue Single(SkillValidationResult result, string code)
    {
        var matches = result.Errors.Concat(result.Warnings).Where(i => i.Code == code).ToList();
        Assert.True(matches.Count == 1, $"預期剛好一筆 {code}，實際：{Describe(result)}");
        return matches[0];
    }

    public static string Describe(SkillValidationResult result) =>
        string.Join("; ", result.Errors.Concat(result.Warnings).Select(i => $"{i.Code} {i.Field} L{i.Line}"));
}

/// <summary>以記憶體模擬檔案系統。路徑一律用 / 分隔的完整路徑。</summary>
public sealed class FakeFileSystem : ISkillFileSystem
{
    private readonly HashSet<string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _directories = new(StringComparer.Ordinal) { "/", "/skills", TestDocs.SkillDir };
    private readonly Dictionary<string, string> _links = new(StringComparer.Ordinal);

    public FakeFileSystem WithFile(string path)
    {
        _files.Add(Normalize(path));
        return this;
    }

    public FakeFileSystem WithDirectory(string path)
    {
        _directories.Add(Normalize(path));
        return this;
    }

    /// <summary>把 <paramref name="link"/> 解析成 <paramref name="target"/>（模擬符號連結）。</summary>
    public FakeFileSystem WithLink(string link, string target)
    {
        _links[Normalize(link)] = Normalize(target);
        return this;
    }

    public List<string> Calls { get; } = [];

    public bool FileExists(string path)
    {
        Calls.Add($"FileExists {path}");
        return _files.Contains(Normalize(path));
    }

    public bool DirectoryExists(string path)
    {
        Calls.Add($"DirectoryExists {path}");
        return _directories.Contains(Normalize(path));
    }

    public bool TryResolveRealPath(string path, out string realPath)
    {
        Calls.Add($"Resolve {path}");
        var p = Normalize(path);
        if (_links.TryGetValue(p, out var target))
        {
            p = target;
        }

        realPath = p;
        return _files.Contains(p) || _directories.Contains(p);
    }

    private static string Normalize(string path)
    {
        var p = path.Replace('\\', '/');
        var colon = p.IndexOf(':');
        if (colon == 1)
        {
            p = p[2..];
        }

        return p.Length > 1 ? p.TrimEnd('/') : p;
    }
}
