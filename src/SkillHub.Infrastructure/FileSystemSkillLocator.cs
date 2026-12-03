using SkillHub.Application;
using SkillHub.Application.Ports;

namespace SkillHub.Infrastructure;

/// <summary>contracts/cli-validate.md 路徑規則：檔案直接驗證；資料夾遞迴找檔名剛好是 SKILL.md 的檔案。</summary>
public sealed class FileSystemSkillLocator : ISkillLocator
{
    public const string SkillFileName = "SKILL.md";

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.Ordinal) { ".git", "bin", "obj", "node_modules" };

    public Task<LocateResult> LocateAsync(string path, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        if (File.Exists(full))
        {
            return Task.FromResult(new LocateResult([SkillSource.ForFile(full)]));
        }

        return Task.Run(() => new LocateResult(FindSkills(full, cancellationToken)), cancellationToken);
    }

    private static List<SkillSource> FindSkills(string root, CancellationToken cancellationToken)
    {
        var found = new List<SkillSource>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (string.Equals(Path.GetFileName(file), SkillFileName, StringComparison.Ordinal))
                {
                    found.Add(SkillSource.ForFile(file));
                }
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var info = new DirectoryInfo(child);
                if (SkippedDirectories.Contains(info.Name) || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                pending.Push(child);
            }
        }

        return found;
    }
}
