using SkillHub.Domain.Abstractions;

namespace SkillHub.Infrastructure;

/// <summary>只呼叫檔案系統的中繼資料 API，不讀取內容、不執行（FR-005）。</summary>
public sealed class PhysicalSkillFileSystem : ISkillFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool TryResolveRealPath(string path, out string realPath)
    {
        realPath = Path.GetFullPath(path);
        return File.Exists(realPath) || Directory.Exists(realPath);
    }
}
