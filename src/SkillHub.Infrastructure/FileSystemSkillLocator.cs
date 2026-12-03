using SkillHub.Application;
using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;

namespace SkillHub.Infrastructure;

/// <summary>
/// contracts/cli-validate.md 路徑規則：檔案直接驗證；資料夾遞迴找檔名剛好是 SKILL.md 的檔案，
/// 略過 .git、bin、obj、node_modules，不跟隨資料夾符號連結。
/// </summary>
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

        if (!Directory.Exists(full))
        {
            return Task.FromResult(new LocateResult([], full,
                new ValidationIssue(ErrorCodes.FileUnreadable, ErrorCodes.FileField, 0, "找不到這個檔案或資料夾", "確認路徑正確")));
        }

        return Task.Run(
            () =>
            {
                var sources = FindSkills(full, cancellationToken);
                return sources.Count > 0
                    ? new LocateResult(sources)
                    : new LocateResult([], full, new ValidationIssue(ErrorCodes.NoSkillFound, ErrorCodes.FileField, 0,
                        "資料夾內找不到 SKILL.md", "確認 Skill 資料夾中的檔名是 SKILL.md（全大寫）"));
            },
            cancellationToken);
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
                if (SkippedDirectories.Contains(info.Name) || info.LinkTarget is not null)
                {
                    continue;
                }

                pending.Push(child);
            }
        }

        return found;
    }
}
