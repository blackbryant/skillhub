using System.Text;

namespace SkillHub.IntegrationTests.Support;

/// <summary>在暫存資料夾建立測試用 Skill，測試結束時刪除。</summary>
public sealed class TempSkill : IDisposable
{
    public const string ValidSkill =
        "---\nname: demo\nversion: 1.0.0\ndescription: 暫存測試\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n---\n指令內容。\n";

    public TempSkill()
    {
        Root = Directory.CreateTempSubdirectory("skillhub-it-").FullName;
    }

    public string Root { get; }

    public string PathOf(string relative) => System.IO.Path.Combine(Root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));

    public string WriteText(string relative, string content) => WriteBytes(relative, new UTF8Encoding(false).GetBytes(content));

    public string WriteBytes(string relative, byte[] bytes)
    {
        var path = PathOf(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
