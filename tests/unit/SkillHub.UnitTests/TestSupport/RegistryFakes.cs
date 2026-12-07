using System.Text;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>記憶體中的 repo 檔案。</summary>
public sealed class FakeRepoFiles(IDictionary<string, byte[]> files) : IRepoFiles
{
    public Task<IReadOnlyList<string>> ListFilesAsync(string directory, CancellationToken cancellationToken)
    {
        var prefix = directory.Length == 0 ? "" : directory.TrimEnd('/') + "/";
        IReadOnlyList<string> result = files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        return Task.FromResult(result);
    }

    public Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult(files.TryGetValue(path, out var bytes) ? bytes : null);
}

/// <summary>只有兩個 commit（"base"、"head"）的假 git；差異由兩份檔案表比較產生。</summary>
public sealed class FakeGitRepository : IGitRepository
{
    public Dictionary<string, byte[]> Base { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, byte[]> Head { get; } = new(StringComparer.Ordinal);

    /// <summary>同時寫入 base 與 head（PR 前就存在的檔案）。</summary>
    public FakeGitRepository Both(string path, string content)
    {
        Base[path] = Utf8(content);
        Head[path] = Utf8(content);
        return this;
    }

    public FakeGitRepository AddHead(string path, string content) => AddHead(path, Utf8(content));

    public FakeGitRepository AddHead(string path, byte[] content)
    {
        Head[path] = content;
        return this;
    }

    public FakeGitRepository RemoveHead(string prefix)
    {
        foreach (var key in Head.Keys.Where(k => k == prefix || k.StartsWith(prefix + "/", StringComparison.Ordinal)).ToList())
        {
            Head.Remove(key);
        }

        return this;
    }

    /// <summary>政策檔：用 repo 中的實際檔案。</summary>
    public FakeGitRepository WithRepositoryPolicy()
    {
        foreach (var name in new[] { "dangerous-commands.json", "approved-licenses.json", "approved-teams.txt" })
        {
            var content = File.ReadAllBytes(RepoPaths.Combine("registry", "policy", name));
            Base["registry/policy/" + name] = content;
            Head["registry/policy/" + name] = content;
        }

        return this;
    }

    private Dictionary<string, byte[]> At(string commit) => commit == "base" ? Base : Head;

    public Task<IReadOnlyList<RepoChange>> GetChangesAsync(string baseCommit, string headCommit, CancellationToken cancellationToken)
    {
        var from = At(baseCommit);
        var to = At(headCommit);
        var changes = new List<RepoChange>();
        foreach (var path in from.Keys.Union(to.Keys).Order(StringComparer.Ordinal))
        {
            if (!from.ContainsKey(path))
            {
                changes.Add(new RepoChange(RepoChangeStatus.Added, path));
            }
            else if (!to.ContainsKey(path))
            {
                changes.Add(new RepoChange(RepoChangeStatus.Deleted, path));
            }
            else if (!from[path].AsSpan().SequenceEqual(to[path]))
            {
                changes.Add(new RepoChange(RepoChangeStatus.Modified, path));
            }
        }

        IReadOnlyList<RepoChange> result = changes;
        return Task.FromResult(result);
    }

    public Task<string> MergeBaseAsync(string a, string b, CancellationToken cancellationToken) => Task.FromResult("base");

    public Task<bool> IsAncestorAsync(string ancestor, string descendant, CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<string> ResolveCommitAsync(string reference, CancellationToken cancellationToken) => Task.FromResult(reference);

    public Task<byte[]?> ReadFileAtAsync(string commit, string path, CancellationToken cancellationToken) =>
        Task.FromResult(At(commit).TryGetValue(path, out var bytes) ? bytes : null);

    public Task<IReadOnlyList<string>> ListFilesAtAsync(string commit, string directory, CancellationToken cancellationToken) =>
        new FakeRepoFiles(At(commit)).ListFilesAsync(directory, cancellationToken);

    public static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);
}

/// <summary>假的套件 registry：依 (名稱, 版本) 回傳設定的結果；沒設定的一律 MIT。記錄查詢次數。</summary>
public sealed class FakePackageRegistry : IPackageRegistry
{
    public Dictionary<(string Name, string Version), PackageLookupResult> Results { get; } = [];

    public List<(PackageEcosystem, string, string)> Calls { get; } = [];

    public Task<PackageLookupResult> LookupAsync(PackageEcosystem ecosystem, string name, string version, CancellationToken cancellationToken)
    {
        Calls.Add((ecosystem, name, version));
        return Task.FromResult(Results.TryGetValue((name, version), out var result) ? result : new PackageLookupResult.Found("MIT"));
    }
}

public sealed class FakePublishedVersions(PublishedVersionsResult result) : IPublishedVersionsSource
{
    public Task<PublishedVersionsResult> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(result);

    public static FakePublishedVersions With(string name, params string[] versions) =>
        new(new PublishedVersionsResult.Available(new Dictionary<string, IReadOnlySet<string>> { [name] = versions.ToHashSet() }));
}

/// <summary>測試用 SKILL.md。</summary>
public static class SkillText
{
    public static string Valid(string name, string owner = "@example-org/dev-team-a", string version = "1.0.0", string body = "執行 dotnet test。", string extra = "") =>
        $"---\nname: {name}\nversion: {version}\ndescription: 測試用\nowner: \"{owner}\"\ntargets: [claude]\n{extra}---\n{body}\n";
}
