using SkillHub.Infrastructure.Conversion;

namespace SkillHub.UnitTests.TestSupport;

/// <summary>
/// 002 T037：記憶體內的 <see cref="IOutputFileSystem"/>。路徑一律以 <c>/</c> 比較。
/// <see cref="FailAt"/> 設為 N 時，第 N 次「會改變狀態」的操作（建立、寫入、移動、刪除）丟出 <see cref="IOException"/>。
/// </summary>
public sealed class InMemoryOutputFileSystem : IOutputFileSystem
{
    private readonly SortedDictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _directories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _times = new(StringComparer.Ordinal);

    public int? FailAt { get; set; }

    public int Mutations { get; private set; }

    public List<string> TouchedPaths { get; } = [];

    public DateTime Now { get; set; } = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    public static string N(string path) => path.Replace('\\', '/').TrimEnd('/');

    public void SeedFile(string path, string content)
    {
        var p = N(path);
        for (var parent = Parent(p); parent is not null; parent = Parent(parent))
        {
            _directories.Add(parent);
        }

        _files[p] = System.Text.Encoding.UTF8.GetBytes(content);
    }

    public void SeedDirectory(string path, DateTime lastWrite)
    {
        var p = N(path);
        for (var current = p; current is not null; current = Parent(current))
        {
            _directories.Add(current);
        }

        _times[p] = lastWrite;
    }

    /// <summary><paramref name="root"/> 之下所有檔案與空資料夾（相對路徑、內容），用來比對前後狀態。</summary>
    public IReadOnlyList<string> Snapshot(string root)
    {
        var r = N(root) + "/";
        var files = _files.Where(f => f.Key.StartsWith(r, StringComparison.Ordinal)).Select(f => f.Key[r.Length..] + "=" + Convert.ToBase64String(f.Value));
        var empty = _directories.Where(d => d.StartsWith(r, StringComparison.Ordinal) && !HasChildren(d)).Select(d => d[r.Length..] + "/");
        return files.Concat(empty).Order(StringComparer.Ordinal).ToList();
    }

    public bool Exists(string path) => _directories.Contains(N(path)) || _files.ContainsKey(N(path));

    public bool DirectoryExists(string path) => _directories.Contains(N(path));

    public bool FileExists(string path) => _files.ContainsKey(N(path));

    public bool IsDirectoryEmpty(string path) => !HasChildren(N(path));

    public IEnumerable<string> EnumerateDirectories(string path)
    {
        var p = N(path) + "/";
        return _directories.Where(d => d.StartsWith(p, StringComparison.Ordinal) && !d[p.Length..].Contains('/')).ToList();
    }

    public DateTime GetLastWriteTimeUtc(string path) => _times.TryGetValue(N(path), out var time) ? time : Now;

    public void CreateDirectory(string path)
    {
        Mutate(path);
        _directories.Add(N(path));
        _times[N(path)] = Now;
    }

    public Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        Mutate(path);
        RequireParent(N(path));
        _files[N(path)] = content;
        return Task.CompletedTask;
    }

    public void MoveDirectory(string from, string to)
    {
        Mutate(to);
        var f = N(from);
        var t = N(to);
        if (!_directories.Contains(f) || Exists(t))
        {
            throw new IOException($"move {f} -> {t}");
        }

        RequireParent(t);
        foreach (var dir in _directories.Where(d => d == f || d.StartsWith(f + "/", StringComparison.Ordinal)).ToList())
        {
            _directories.Remove(dir);
            _directories.Add(t + dir[f.Length..]);
        }

        foreach (var file in _files.Where(x => x.Key.StartsWith(f + "/", StringComparison.Ordinal)).ToList())
        {
            _files.Remove(file.Key);
            _files[t + file.Key[f.Length..]] = file.Value;
        }
    }

    public void MoveFile(string from, string to)
    {
        Mutate(to);
        var f = N(from);
        var t = N(to);
        if (!_files.TryGetValue(f, out var content) || Exists(t))
        {
            throw new IOException($"move {f} -> {t}");
        }

        RequireParent(t);
        _files.Remove(f);
        _files[t] = content;
    }

    public void DeleteDirectory(string path)
    {
        Mutate(path);
        var p = N(path);
        _directories.RemoveWhere(d => d == p || d.StartsWith(p + "/", StringComparison.Ordinal));
        foreach (var file in _files.Keys.Where(k => k.StartsWith(p + "/", StringComparison.Ordinal)).ToList())
        {
            _files.Remove(file);
        }
    }

    public void DeleteFile(string path)
    {
        Mutate(path);
        _files.Remove(N(path));
    }

    private void Mutate(string path)
    {
        TouchedPaths.Add(N(path));
        Mutations++;
        if (Mutations == FailAt)
        {
            throw new IOException($"注入的失敗（第 {Mutations} 次操作：{N(path)}）");
        }
    }

    private void RequireParent(string path)
    {
        var parent = Parent(path);
        if (parent is not null && !_directories.Contains(parent))
        {
            throw new DirectoryNotFoundException(parent);
        }
    }

    private bool HasChildren(string directory) =>
        _files.Keys.Any(k => k.StartsWith(directory + "/", StringComparison.Ordinal)) ||
        _directories.Any(d => d.StartsWith(directory + "/", StringComparison.Ordinal));

    private static string? Parent(string path)
    {
        var index = path.LastIndexOf('/');
        return index <= 0 ? null : path[..index];
    }
}
