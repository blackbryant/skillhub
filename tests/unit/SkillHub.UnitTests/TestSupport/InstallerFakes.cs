using System.Collections.Concurrent;
using System.Text;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>
/// 記憶體中的 <see cref="IProjectFileSystem"/>（T016）。路徑一律正規化為 <c>/</c>；可在第 N 次寫入類操作時注入 <see cref="IOException"/>。
/// </summary>
public sealed class InMemoryProjectFileSystem : IProjectFileSystem
{
    private readonly SortedDictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _directories = new(StringComparer.Ordinal);
    private int _mutations;

    public InMemoryProjectFileSystem(string root = "/repo")
    {
        Root = Normalize(root);
        AddDirectory(Root);
        AddDirectory(Root + "/.git");
    }

    public string Root { get; }

    public RepoLocation Repo => new(Root, Root + "/.git");

    /// <summary>第 N 次（從 1 起算）寫入類操作擲出 <see cref="IOException"/>；0 表示不注入。</summary>
    public int FailOnMutation { get; set; }

    public HashSet<string> Links { get; } = new(StringComparer.Ordinal);

    public int MutationCount => _mutations;

    public IReadOnlyDictionary<string, byte[]> Files => _files;

    public IReadOnlyCollection<string> Directories => _directories;

    public static string Normalize(string path) => path.Replace('\\', '/').TrimEnd('/');

    public string Full(string relative) => Root + "/" + relative;

    public InMemoryProjectFileSystem Put(string relative, string content) => PutBytes(relative, Encoding.UTF8.GetBytes(content));

    public InMemoryProjectFileSystem PutBytes(string relative, byte[] content)
    {
        var full = Full(relative);
        AddDirectory(Parent(full));
        _files[full] = content;
        return this;
    }

    public string? Text(string relative) => _files.TryGetValue(Full(relative), out var b) ? Encoding.UTF8.GetString(b) : null;

    public bool FileExists(string path) => _files.ContainsKey(Normalize(path));

    public bool DirectoryExists(string path) => _directories.Contains(Normalize(path));

    public Task<byte[]?> ReadAllBytesAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult(_files.TryGetValue(Normalize(path), out var content) ? content.ToArray() : null);

    public Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        Mutate();
        var p = Normalize(path);
        if (!_directories.Contains(Parent(p)))
        {
            throw new DirectoryNotFoundException(p);
        }

        _files[p] = content.ToArray();
        return Task.CompletedTask;
    }

    public void MoveFile(string source, string destination, bool overwrite)
    {
        Mutate();
        var s = Normalize(source);
        var d = Normalize(destination);
        if (!_files.TryGetValue(s, out var content))
        {
            throw new FileNotFoundException(s);
        }

        if (_files.ContainsKey(d) && !overwrite)
        {
            throw new IOException("目標已存在：" + d);
        }

        if (!_directories.Contains(Parent(d)))
        {
            throw new DirectoryNotFoundException(d);
        }

        _files[d] = content;
        _files.Remove(s);
    }

    public void DeleteFile(string path)
    {
        Mutate();
        _files.Remove(Normalize(path));
    }

    public void CreateDirectory(string path)
    {
        Mutate();
        AddDirectory(Normalize(path));
    }

    public void DeleteEmptyDirectory(string path)
    {
        Mutate();
        var p = Normalize(path);
        if (ListEntries(p).Count > 0)
        {
            throw new IOException("資料夾不是空的：" + p);
        }

        _directories.Remove(p);
    }

    public void DeleteDirectoryTree(string path)
    {
        var p = Normalize(path);
        foreach (var f in _files.Keys.Where(k => k.StartsWith(p + "/", StringComparison.Ordinal)).ToList())
        {
            _files.Remove(f);
        }

        foreach (var d in _directories.Where(k => k == p || k.StartsWith(p + "/", StringComparison.Ordinal)).ToList())
        {
            _directories.Remove(d);
        }
    }

    public IReadOnlyList<string> ListEntries(string path)
    {
        var p = Normalize(path) + "/";
        return _files.Keys.Concat(_directories)
            .Where(k => k.StartsWith(p, StringComparison.Ordinal) && !k[p.Length..].Contains('/', StringComparison.Ordinal))
            .Select(k => k[p.Length..])
            .ToList();
    }

    public IReadOnlyList<string> GetDirectories(string path, string searchPattern)
    {
        var p = Normalize(path) + "/";
        var prefix = searchPattern.TrimEnd('*');
        return _directories.Where(d => d.StartsWith(p, StringComparison.Ordinal) && !d[p.Length..].Contains('/', StringComparison.Ordinal) && d[p.Length..].StartsWith(prefix, StringComparison.Ordinal)).ToList();
    }

    public bool IsLink(string path) => Links.Contains(Normalize(path));

    /// <summary>repo 中（不含 .git）的檔案與資料夾快照。</summary>
    public string Snapshot()
    {
        var sb = new StringBuilder();
        foreach (var d in _directories.Where(d => !d.StartsWith(Root + "/.git", StringComparison.Ordinal)))
        {
            sb.Append("D ").Append(d).Append('\n');
        }

        foreach (var (k, v) in _files.Where(f => !f.Key.StartsWith(Root + "/.git", StringComparison.Ordinal)))
        {
            sb.Append("F ").Append(k).Append(' ').Append(Sha256Hex.Of(v)).Append('\n');
        }

        return sb.ToString();
    }

    private void Mutate()
    {
        _mutations++;
        if (FailOnMutation > 0 && _mutations == FailOnMutation)
        {
            throw new IOException("注入的寫入失敗");
        }
    }

    private void AddDirectory(string path)
    {
        for (var p = path; p.Length > 0 && !_directories.Contains(p); p = Parent(p))
        {
            _directories.Add(p);
        }
    }

    private static string Parent(string path)
    {
        var i = path.LastIndexOf('/');
        return i <= 0 ? "" : path[..i];
    }
}

/// <summary>測試用時間：固定起點與 UTC+8；計時器立即觸發並把時鐘往前推。</summary>
public sealed class InstantTimeProvider : TimeProvider
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");
    private readonly object _gate = new();
    private DateTimeOffset _now = new(2026, 12, 9, 12, 15, 0, TimeSpan.Zero);

    public ConcurrentQueue<TimeSpan> Delays { get; } = new();

    public override TimeZoneInfo LocalTimeZone => Zone;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public void Advance(TimeSpan by)
    {
        lock (_gate)
        {
            _now += by;
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new InstantTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class InstantTimer(InstantTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                return true;
            }

            owner.Delays.Enqueue(dueTime);
            owner.Advance(dueTime);
            ThreadPool.QueueUserWorkItem(_ => callback(state));
            return true;
        }

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>建立 index 讀取端模型（版本選擇、規劃測試用）。</summary>
public static class Catalogs
{
    public static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];

    public static CatalogVersion V(string version, CliTarget[]? targets = null, bool deprecated = false, string? reason = null, string? minClaude = null)
    {
        var t = targets ?? All;
        var minCli = new Dictionary<CliTarget, string>();
        if (minClaude is not null)
        {
            minCli[CliTarget.Claude] = minClaude;
        }

        return new CatalogVersion(
            SemVersion.TryParse(version)!,
            version.Contains('-', StringComparison.Ordinal),
            deprecated,
            deprecated ? new CatalogDeprecation(reason ?? "測試下架", "2026-12-05T00:00:00Z") : null,
            t,
            minCli,
            "2026-12-01T00:00:00Z",
            t.Select(c => new CatalogPackage(c, $"https://github.com/blackbryant/skillhub/releases/download/x%40{version}/x-{version}-{c.ToValue()}.zip", new string('a', 64), 100)).ToList());
    }

    public static SemVersion S(string version) => SemVersion.TryParse(version)!;
}
