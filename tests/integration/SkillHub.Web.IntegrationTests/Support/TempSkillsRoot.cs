using System.Text;

namespace SkillHub.Web.IntegrationTests.Support;

/// <summary>在暫存資料夾產生 Skill 資料夾，測試結束刪除。</summary>
internal sealed class TempSkillsRoot : IDisposable
{
    public TempSkillsRoot()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sh006-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public static string ValidSkill(string name, string body = "# 指令\n照步驟執行。\n", string extra = "") =>
        $"---\nname: {name}\nversion: 1.0.0\ndescription: {name} 的說明\nowner: \"@example-org/dev-team-a\"\ntargets: [claude, antigravity]\n{extra}---\n{body}";

    public TempSkillsRoot AddSkill(string relativeDir, string skillMd) =>
        AddBytes(System.IO.Path.Combine(relativeDir, "SKILL.md"), new UTF8Encoding(false).GetBytes(skillMd));

    public TempSkillsRoot AddFile(string relativePath, string text) =>
        AddBytes(relativePath, new UTF8Encoding(false).GetBytes(text));

    public TempSkillsRoot AddBytes(string relativePath, byte[] bytes)
    {
        var full = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return this;
    }

    public TempSkillsRoot CopyFrom(string sourceDir, string relativeDir)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            if (System.IO.Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var target = System.IO.Path.Combine(Path, relativeDir, System.IO.Path.GetRelativePath(sourceDir, file));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }

        foreach (var dir in Directory.EnumerateDirectories(sourceDir, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(System.IO.Path.Combine(Path, relativeDir, System.IO.Path.GetRelativePath(sourceDir, dir)));
        }

        return this;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
