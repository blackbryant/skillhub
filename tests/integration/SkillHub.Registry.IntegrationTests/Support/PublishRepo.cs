using SkillHub.Domain.Registry;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.Registry.IntegrationTests.Support;

/// <summary>
/// 發佈演練用的暫存 repo（quickstart §5）：main＝政策檔＋種子樣本（002 的 Fixtures/seed）；store 與 gitleaks 空報告放在 repo 外面。
/// </summary>
public sealed class PublishRepo : IDisposable
{
    public static readonly string SeedRoot = Path.Combine(GateSampleRepo.RepoRoot, "tests", "integration", "SkillHub.IntegrationTests", "Fixtures", "seed");

    public PublishRepo(params string[] seeds)
    {
        Repo = new TempGitRepo();
        foreach (var name in new[] { "dangerous-commands.json", "approved-licenses.json", "approved-teams.txt" })
        {
            Repo.WriteBytes("registry/policy/" + name, File.ReadAllBytes(Path.Combine(GateSampleRepo.RepoRoot, "registry", "policy", name)));
        }

        foreach (var seed in seeds)
        {
            AddSeed(seed);
        }

        Repo.Commit("main");
        Store = Sibling("store");
        EmptyReport = Sibling("gitleaks.json");
        File.WriteAllText(EmptyReport, "[]");
    }

    public TempGitRepo Repo { get; }

    public string Store { get; }

    public string EmptyReport { get; }

    public FileIndexStore IndexStore => new(Store);

    public FileReleaseStore ReleaseStore => new(Store);

    /// <summary>把種子樣本複製到 <c>skills/&lt;folder&gt;/</c>（不 commit）。</summary>
    public PublishRepo AddSeed(string seed, string? folder = null)
    {
        var source = Path.Combine(SeedRoot, seed);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            Repo.WriteBytes($"skills/{folder ?? seed}/" + Path.GetRelativePath(source, file).Replace('\\', '/'), File.ReadAllBytes(file));
        }

        return this;
    }

    /// <summary>把 SKILL.md 的 version 改成 <paramref name="version"/>（不 commit）。</summary>
    public PublishRepo SetVersion(string folder, string version)
    {
        var path = $"skills/{folder}/SKILL.md";
        var text = File.ReadAllText(Repo.Path_(path));
        var start = text.IndexOf("version: ", StringComparison.Ordinal);
        var end = text.IndexOf('\n', start);
        Repo.Write(path, text[..start] + "version: " + version + text[end..]);
        return this;
    }

    public PublishRepo Tag(string tag, string? commit = null)
    {
        Repo.Git(commit is null ? ["tag", tag] : ["tag", tag, commit]);
        return this;
    }

    public string[] PublishArgs(string tag, params string[] extra) =>
        ["publish", "--repo", Repo.Root, "--tag", tag, "--github", "example-org/skillhub", "--secrets-report", EmptyReport, "--dry-run", "--store", Store, .. extra];

    public string[] IndexArgs(params string[] extra) => ["index", "--repo", Repo.Root, "--store", Store, .. extra];

    public Task<CliResult> PublishAsync(string tag, params string[] extra) => RegistryCliRunner.RunInProcessAsync(new FakePackageRegistryHandler(), PublishArgs(tag, extra));

    public Task<CliResult> IndexAsync(params string[] extra) => RegistryCliRunner.RunInProcessAsync(new FakePackageRegistryHandler(), IndexArgs(extra));

    public byte[]? IndexBytes() => File.Exists(Path.Combine(Store, "index.json")) ? File.ReadAllBytes(Path.Combine(Store, "index.json")) : null;

    public string ReleaseDirectory(string tag) => Path.Combine(Store, "releases", tag);

    public ReleaseRecord Record(string tag) =>
        ReleaseRecordSerializer.Parse(File.ReadAllBytes(Path.Combine(ReleaseDirectory(tag), ReleaseRecord.FileName)), out _)!;

    /// <summary>store 內所有檔案的（相對路徑、內容）快照，用來確認「完全沒有變更」。</summary>
    public IReadOnlyList<(string, string)> StoreSnapshot() =>
        Directory.Exists(Store)
            ? Directory.EnumerateFiles(Store, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith("index.lock", StringComparison.Ordinal))
                .Select(f => (Path.GetRelativePath(Store, f).Replace('\\', '/'), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))))
                .OrderBy(p => p.Item1, StringComparer.Ordinal)
                .ToList()
            : [];

    public string Sibling(string name) => Path.Combine(Path.GetDirectoryName(Repo.Root)!, Path.GetFileName(Repo.Root) + "-" + name);

    public void Dispose()
    {
        if (Directory.Exists(Store))
        {
            Directory.Delete(Store, recursive: true);
        }

        if (File.Exists(EmptyReport))
        {
            File.Delete(EmptyReport);
        }

        Repo.Dispose();
    }
}
