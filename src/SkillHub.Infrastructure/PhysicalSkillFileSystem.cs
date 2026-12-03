using SkillHub.Domain.Abstractions;

namespace SkillHub.Infrastructure;

/// <summary>
/// 只呼叫檔案系統的中繼資料 API，不讀取內容、不執行（FR-005）。
/// 解析真實路徑時逐段處理符號連結（research R5）。
/// </summary>
public sealed class PhysicalSkillFileSystem : ISkillFileSystem
{
    private const int MaxLinkDepth = 40;

    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool TryResolveRealPath(string path, out string realPath)
    {
        realPath = Path.GetFullPath(path);
        if (!File.Exists(realPath) && !Directory.Exists(realPath))
        {
            return false;
        }

        var resolved = Resolve(realPath, depth: 0);
        if (resolved is null)
        {
            return false;
        }

        realPath = resolved;
        return true;
    }

    private static string? Resolve(string fullPath, int depth)
    {
        if (depth > MaxLinkDepth)
        {
            return null;
        }

        var root = Path.GetPathRoot(fullPath) ?? "";
        var segments = fullPath[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        var current = root;
        for (var i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is null)
            {
                continue;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is null || !target.Exists)
            {
                return null;
            }

            var rest = segments.Skip(i + 1).ToArray();
            var next = rest.Length == 0 ? target.FullName : Path.Combine([target.FullName, .. rest]);
            return Resolve(Path.GetFullPath(next), depth + 1);
        }

        return current;
    }
}
