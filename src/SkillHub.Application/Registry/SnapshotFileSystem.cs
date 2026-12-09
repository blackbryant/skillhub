using SkillHub.Domain.Abstractions;

namespace SkillHub.Application.Registry;

/// <summary>
/// 以「某個 commit 的檔案清單」提供 001 的 <see cref="ISkillFileSystem"/>，讓 gate 的 format 檢查與 <c>skillhub validate</c> 用同一套規則（FR-002）。
/// 檔案放在虛擬根目錄 <see cref="Root"/> 之下；git 中沒有「資料夾」，所以有檔案在底下的路徑就是資料夾。
/// git 中的符號連結是內容為目標路徑的 blob，這裡把它當一般檔案（Registry 只讀內容、不跟隨連結）。
/// </summary>
public sealed class SnapshotFileSystem : ISkillFileSystem
{
    private readonly HashSet<string> _files;
    private readonly HashSet<string> _directories;
    private readonly StringComparison _comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public SnapshotFileSystem(IEnumerable<string> repoRelativeFiles)
    {
        Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "skillhub-registry-snapshot"));
        var comparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        _files = new HashSet<string>(comparer);
        _directories = new HashSet<string>(comparer);
        foreach (var file in repoRelativeFiles)
        {
            var normalized = file.Replace('\\', '/');
            _files.Add(normalized);
            for (var i = normalized.LastIndexOf('/'); i > 0; i = normalized.LastIndexOf('/', i - 1))
            {
                _directories.Add(normalized[..i]);
            }
        }
    }

    /// <summary>虛擬根目錄的完整路徑（不存在於磁碟，只用來組路徑）。</summary>
    public string Root { get; }

    /// <summary>repo 相對路徑 → 虛擬完整路徑。</summary>
    public string ToFullPath(string repoRelative) => Path.GetFullPath(Path.Combine(Root, repoRelative.Replace('/', Path.DirectorySeparatorChar)));

    public bool FileExists(string path) => ToRelative(path) is { } r && _files.Contains(r);

    public bool DirectoryExists(string path) => ToRelative(path) is { } r && (r.Length == 0 || _directories.Contains(r));

    public bool TryResolveRealPath(string path, out string realPath)
    {
        realPath = "";
        var relative = ToRelative(path);
        if (relative is null || (!_files.Contains(relative) && !_directories.Contains(relative) && relative.Length != 0))
        {
            return false;
        }

        realPath = Path.GetFullPath(path);
        return true;
    }

    private string? ToRelative(string path)
    {
        var full = Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');
        var root = Root.Replace('\\', '/').TrimEnd('/');
        if (string.Equals(full, root, _comparison))
        {
            return "";
        }

        return full.StartsWith(root + "/", _comparison) ? full[(root.Length + 1)..] : null;
    }
}
