using SkillHub.Application.Registry.Ports;

namespace SkillHub.Infrastructure.Registry;

/// <summary>工作目錄中的 repo 檔案。排除 <c>.git</c>，不跟隨資料夾符號連結，不讀 repo 以外的路徑。</summary>
public sealed class PhysicalRepoFiles : IRepoFiles
{
    private readonly string _root;

    public PhysicalRepoFiles(string root)
    {
        _root = Path.GetFullPath(root);
    }

    public Task<IReadOnlyList<string>> ListFilesAsync(string directory, CancellationToken cancellationToken)
    {
        var start = Resolve(directory);
        if (start is null || !Directory.Exists(start))
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        return Task.Run<IReadOnlyList<string>>(
            () =>
            {
                var files = new List<string>();
                var pending = new Stack<string>();
                pending.Push(start);
                while (pending.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var current = pending.Pop();
                    foreach (var file in Directory.EnumerateFiles(current))
                    {
                        files.Add(Path.GetRelativePath(_root, file).Replace('\\', '/'));
                    }

                    foreach (var child in Directory.EnumerateDirectories(current))
                    {
                        var info = new DirectoryInfo(child);
                        if (string.Equals(info.Name, ".git", StringComparison.Ordinal) || info.LinkTarget is not null)
                        {
                            continue;
                        }

                        pending.Push(child);
                    }
                }

                files.Sort(StringComparer.Ordinal);
                return files;
            },
            cancellationToken);
    }

    public async Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        var full = Resolve(path);
        if (full is null || !File.Exists(full))
        {
            return null;
        }

        return await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>相對路徑轉完整路徑；超出 repo 根目錄時回傳 null。</summary>
    private string? Resolve(string relative)
    {
        if (Path.IsPathRooted(relative))
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(full, _root, comparison) || full.StartsWith(rootWithSeparator, comparison) ? full : null;
    }
}
