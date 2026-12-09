using SkillHub.Application.Conversion.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;

namespace SkillHub.Infrastructure.Conversion;

/// <summary>
/// research R9：輸出路徑是既有檔案、或（解析真實路徑後）等於來源或在來源之下 → SH-E214。
/// 輸出資料夾不存在時以最近存在的上層解析再接上剩餘部分。只查詢中繼資料，不建立任何資料夾。
/// </summary>
public sealed class OutputPathGuard(ISkillFileSystem fileSystem) : IOutputPathGuard
{
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public ValidationIssue? Check(string sourcePath, string outputDirectory)
    {
        var output = Path.GetFullPath(outputDirectory);
        if (File.Exists(output))
        {
            return Reject($"輸出路徑 {Display(outputDirectory)} 是既有的檔案", "指定一個資料夾作為輸出位置");
        }

        var sourceFull = Path.GetFullPath(sourcePath);
        var sourceRoot = File.Exists(sourceFull) ? Path.GetDirectoryName(sourceFull) : sourceFull;
        if (sourceRoot is null || !fileSystem.TryResolveRealPath(sourceRoot, out var realSource))
        {
            return null; // 來源不存在：由找 Skill 的步驟回報 SH-E101
        }

        var realOutput = ResolveOutput(output);
        if (IsSameOrInside(realOutput, realSource))
        {
            var where = string.Equals(Trim(realOutput), Trim(realSource), PathComparison) ? "就是來源資料夾" : "在來源資料夾 " + Display(sourcePath) + " 之內";
            return Reject($"輸出資料夾 {Display(outputDirectory)} {where}", "指定來源以外的輸出資料夾");
        }

        return null;
    }

    /// <summary>從輸出路徑往上找到最近存在的資料夾，解析其真實路徑後接上不存在的部分。</summary>
    private string ResolveOutput(string output)
    {
        var missing = new Stack<string>();
        var current = output;
        while (!Directory.Exists(current))
        {
            var parent = Path.GetDirectoryName(current);
            if (parent is null)
            {
                return output;
            }

            missing.Push(Path.GetFileName(current));
            current = parent;
        }

        var resolved = fileSystem.TryResolveRealPath(current, out var real) ? real : current;
        return missing.Count == 0 ? resolved : Path.Combine([resolved, .. missing]);
    }

    private static bool IsSameOrInside(string candidate, string root)
    {
        var c = Trim(candidate);
        var r = Trim(root);
        return string.Equals(c, r, PathComparison) || c.StartsWith(r + Path.DirectorySeparatorChar, PathComparison);
    }

    private static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);

    private static string Display(string path) => path.Replace(Path.DirectorySeparatorChar, '/');

    private static ValidationIssue Reject(string message, string suggestion) =>
        new(ErrorCodes.ConversionOutputPathRejected, ErrorCodes.FileField, 0, message, suggestion);
}
