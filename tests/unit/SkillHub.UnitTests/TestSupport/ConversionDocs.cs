using System.Text;
using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>002：把 SKILL.md 文字轉成 001 驗證通過的 <see cref="SkillSnapshot"/>。</summary>
public static class ConversionDocs
{
    public const string Frontmatter =
        "name: pr-check\n" +
        "version: 1.2.0\n" +
        "description: 提交 PR 前執行檢查\n" +
        "owner: \"@example-org/dev-team-a\"\n" +
        "targets: [claude, codex, antigravity]\n";

    public static string Md(string frontmatter = Frontmatter, string body = "# 指令\n內容\n") => $"---\n{frontmatter}---\n{body}";

    public static SkillSnapshot Snapshot(string skillMd, params ScriptFile[] scripts)
    {
        // 001 的讀檔器在切割前去掉 BOM
        var document = TestDocs.Parse(skillMd.TrimStart((char)0xFEFF));
        var result = SkillHub.Domain.Rules.SkillFormatRules.Validate(TestDocs.SkillPath, TestDocs.SkillDir, document, FileSystemWith(scripts));
        Assert.True(result.Passed, "測試資料沒有通過 001 驗證：" + string.Join("、", result.Errors.Select(e => e.Code)));
        return new SkillSnapshot(result.Skill!, document, skillMd, scripts);
    }

    public static SkillSnapshot Snapshot(string frontmatter, string body, params ScriptFile[] scripts) => Snapshot(Md(frontmatter, body), scripts);

    public static ScriptFile Script(string path, string content, int line = 0) => new(path, Encoding.UTF8.GetBytes(content), line);

    public static string Text(OutputFile file) => new UTF8Encoding(false, true).GetString(file.Content);

    public static OutputFile File(RenderResult result, string path) => Assert.Single(result.Files, f => f.RelativePath == path);

    /// <summary>傳入的每個腳本都是 Skill 資料夾中存在的檔案。</summary>
    private static FakeFileSystem FileSystemWith(IEnumerable<ScriptFile> scripts)
    {
        var fs = new FakeFileSystem();
        foreach (var script in scripts)
        {
            var directory = TestDocs.SkillDir;
            var parts = script.RelativePath.Split('/');
            foreach (var part in parts[..^1])
            {
                directory += "/" + part;
                fs.WithDirectory(directory);
            }

            fs.WithFile(TestDocs.SkillDir + "/" + script.RelativePath);
        }

        return fs;
    }
}
