using SkillHub.Application.Conversion.Ports;
using SkillHub.Domain.Conversion;

namespace SkillHub.Infrastructure.Conversion;

/// <summary>
/// research R8：一份 Skill 的所有單位全有或全無寫入（FR-008）。暫存區只在輸出資料夾內（FR-011，不使用系統暫存資料夾）。
/// 輸出資料夾不存在時在這裡才建立；失敗時連同建立的資料夾一起還原（F4）。
/// </summary>
public sealed class AtomicOutputWriter(IOutputFileSystem fileSystem, TimeProvider timeProvider) : IConversionOutputWriter
{
    public const string StagingDirectoryName = ".skillhub-staging";

    /// <summary>殘留暫存區的過期門檻：未過期的可能屬於另一個同時執行、共用同一輸出資料夾的程序。</summary>
    public static readonly TimeSpan StaleStagingAge = TimeSpan.FromHours(1);

    public AtomicOutputWriter()
        : this(new PhysicalOutputFileSystem(), TimeProvider.System)
    {
    }

    public async Task<WriteOutcome> WriteAsync(string outputDirectory, IReadOnlyList<ManagedUnit> units, IReadOnlyList<OutputFile> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(files);
        var output = Path.GetFullPath(outputDirectory);
        var createdDirectories = new List<string>();
        var movedIn = new List<(string Target, bool IsDirectory)>();
        var backedUp = new List<(string Backup, string Target, bool IsDirectory)>();
        var stagingRoot = Path.Combine(output, StagingDirectoryName);
        var stage = Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"));

        try
        {
            EnsureDirectory(output, createdDirectories);
            RemoveStaleStaging(stagingRoot);

            var fresh = Path.Combine(stage, "new");
            var backup = Path.Combine(stage, "backup");
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = Combine(fresh, file.RelativePath);
                EnsureDirectory(Path.GetDirectoryName(path)!, createdDirectories);
                await fileSystem.WriteAllBytesAsync(path, file.Content, cancellationToken).ConfigureAwait(false);
            }

            foreach (var unit in units)
            {
                var isDirectory = unit.Kind == ManagedUnitKind.Directory;
                var target = Combine(output, unit.RelativePath);
                var staged = Combine(fresh, unit.RelativePath);
                EnsureDirectory(Path.GetDirectoryName(target)!, createdDirectories);

                if (isDirectory ? fileSystem.DirectoryExists(target) : fileSystem.FileExists(target))
                {
                    var saved = Combine(backup, unit.RelativePath);
                    EnsureDirectory(Path.GetDirectoryName(saved)!, createdDirectories);
                    Move(target, saved, isDirectory);
                    backedUp.Add((saved, target, isDirectory));
                }

                Move(staged, target, isDirectory);
                movedIn.Add((target, isDirectory));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Rollback(movedIn, backedUp);
            Cleanup(stage, stagingRoot, createdDirectories);
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return WriteOutcome.Failed(ex.GetType().Name);
        }

        Cleanup(stage, stagingRoot, createdDirectories);
        return WriteOutcome.Written;
    }

    private void Move(string from, string to, bool isDirectory)
    {
        if (isDirectory)
        {
            fileSystem.MoveDirectory(from, to);
        }
        else
        {
            fileSystem.MoveFile(from, to);
        }
    }

    /// <summary>依相反順序：刪除已移入的新內容、把備份移回原位（research R8 步驟 4）。本次建立的資料夾由 <see cref="Cleanup"/> 刪除。</summary>
    private void Rollback(List<(string Target, bool IsDirectory)> movedIn, List<(string Backup, string Target, bool IsDirectory)> backedUp)
    {
        foreach (var (target, isDirectory) in Enumerable.Reverse(movedIn))
        {
            BestEffort(() =>
            {
                if (isDirectory)
                {
                    fileSystem.DeleteDirectory(target);
                }
                else
                {
                    fileSystem.DeleteFile(target);
                }
            });
        }

        foreach (var (backup, target, isDirectory) in Enumerable.Reverse(backedUp))
        {
            BestEffort(() => Move(backup, target, isDirectory));
        }
    }

    /// <summary>刪除本次暫存區；暫存區空了就刪除 <c>.skillhub-staging</c>；刪除本次建立但仍是空的資料夾（含輸出資料夾本身）。</summary>
    private void Cleanup(string stage, string stagingRoot, List<string> createdDirectories)
    {
        BestEffort(() =>
        {
            if (fileSystem.DirectoryExists(stage))
            {
                fileSystem.DeleteDirectory(stage);
            }
        });
        BestEffort(() =>
        {
            if (fileSystem.DirectoryExists(stagingRoot) && fileSystem.IsDirectoryEmpty(stagingRoot))
            {
                fileSystem.DeleteDirectory(stagingRoot);
            }
        });

        foreach (var directory in createdDirectories.OrderByDescending(d => d.Length))
        {
            if (directory.StartsWith(stagingRoot, StringComparison.Ordinal))
            {
                continue;
            }

            BestEffort(() =>
            {
                if (fileSystem.DirectoryExists(directory) && fileSystem.IsDirectoryEmpty(directory))
                {
                    fileSystem.DeleteDirectory(directory);
                }
            });
        }
    }

    /// <summary>刪除最後修改時間超過 <see cref="StaleStagingAge"/> 的殘留暫存區（只刪 <c>.skillhub-staging/&lt;id&gt;</c>）。</summary>
    private void RemoveStaleStaging(string stagingRoot)
    {
        if (!fileSystem.DirectoryExists(stagingRoot))
        {
            return;
        }

        var threshold = timeProvider.GetUtcNow().UtcDateTime - StaleStagingAge;
        foreach (var leftover in fileSystem.EnumerateDirectories(stagingRoot))
        {
            if (fileSystem.GetLastWriteTimeUtc(leftover) < threshold)
            {
                BestEffort(() => fileSystem.DeleteDirectory(leftover));
            }
        }
    }

    /// <summary>逐層建立資料夾，記錄本次新建的（由淺到深）。</summary>
    private void EnsureDirectory(string directory, List<string> created)
    {
        var missing = new Stack<string>();
        for (var current = directory; current is not null && !fileSystem.DirectoryExists(current); current = Path.GetDirectoryName(current))
        {
            missing.Push(current);
        }

        while (missing.Count > 0)
        {
            var next = missing.Pop();
            fileSystem.CreateDirectory(next);
            created.Add(next);
        }
    }

    private static string Combine(string root, string relative) => Path.Combine([root, .. relative.Split('/')]);

    private static void BestEffort(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 還原與清理盡力而為；失敗不改變回報結果
        }
    }
}
