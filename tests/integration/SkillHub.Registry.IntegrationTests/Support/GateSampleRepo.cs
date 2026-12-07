using System.Text.Json;

namespace SkillHub.Registry.IntegrationTests.Support;

/// <summary>
/// quickstart §2 的暫存 repo：base＝政策檔（repo 中的實際檔案）＋ .gitleaks.toml，head＝加入樣本的 skills/。
/// </summary>
public sealed class GateSampleRepo : IDisposable
{
    public static readonly string FixturesRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");

    private GateSampleRepo()
    {
        Repo = new TempGitRepo();
        foreach (var name in new[] { "dangerous-commands.json", "approved-licenses.json", "approved-teams.txt" })
        {
            Repo.WriteBytes("registry/policy/" + name, File.ReadAllBytes(Path.Combine(RepoRoot, "registry", "policy", name)));
        }

        Repo.Write("README.md", "gate sample\n");
        Base = Repo.Commit("base");
        EmptyReport = Path.Combine(Repo.Root, "..", Path.GetFileName(Repo.Root) + "-gitleaks-empty.json");
        File.WriteAllText(EmptyReport, "[]");
    }

    public TempGitRepo Repo { get; }

    public string Base { get; set; }

    public string Head { get; private set; } = "";

    /// <summary>沒有命中的 gitleaks 報告（放在 repo 外面，不影響 git diff）。</summary>
    public string EmptyReport { get; }

    public static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>建立 base，然後把 <c>Fixtures/&lt;group&gt;/&lt;sample&gt;/</c> 的內容複製到 repo 根目錄並 commit 成 head。</summary>
    public static GateSampleRepo FromFixture(string group, string sample)
    {
        var repo = new GateSampleRepo();
        repo.CopyFixture(group, sample);
        repo.Head = repo.Repo.Commit("head");
        return repo;
    }

    /// <summary>只有 base；呼叫端自行修改後 <see cref="CommitHead"/>。</summary>
    public static GateSampleRepo Empty() => new();

    public GateSampleRepo CopyFixture(string group, string sample)
    {
        var source = Path.Combine(FixturesRoot, group, sample);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            Repo.WriteBytes(Path.GetRelativePath(source, file).Replace('\\', '/'), File.ReadAllBytes(file));
        }

        return this;
    }

    public string CommitHead(string message = "head")
    {
        Head = Repo.Commit(message);
        return Head;
    }

    /// <summary>gate 的基本參數。</summary>
    public string[] GateArgs(params string[] extra) =>
        ["gate", "--repo", Repo.Root, "--base", Base, "--head", Head, .. extra];

    public string WriteIndex(string name, params string[] versions)
    {
        var path = Path.Combine(Repo.Root, "..", Path.GetFileName(Repo.Root) + "-index.json");
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = "1.0",
            skills = new[] { new { name, versions = versions.Select(v => new { version = v }).ToArray() } },
        });
        File.WriteAllText(path, json);
        return path;
    }

    public string TempFile(string name) => Path.Combine(Repo.Root, "..", Path.GetFileName(Repo.Root) + "-" + name);

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(Repo.Root)!, Path.GetFileName(Repo.Root) + "-*"))
        {
            File.Delete(file);
        }

        Repo.Dispose();
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SkillHub.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("找不到 SkillHub.sln");
    }
}
