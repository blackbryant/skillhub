using System.Text;
using System.Text.Json;
using SkillHub.Application.Installer.Ports;

namespace SkillHub.Application.Installer;

/// <summary>交易結果：失敗時 <see cref="FailedPath"/> 為相對路徑，已依日誌復原。</summary>
public sealed record TransactionResult(bool Succeeded, string? FailedPath, string? Reason)
{
    public static TransactionResult Success { get; } = new(true, null, null);
}

/// <summary>
/// research R8：在 <c>&lt;git-dir&gt;/skillhub/tx-&lt;id&gt;/</c> 準備新檔、寫日誌、套用；任何 I/O 失敗依日誌反向復原。
/// 程序中斷時，下一個寫入指令以 <see cref="RecoverAsync"/> 依日誌復原（SH-W012）。
/// 復原只依日誌與磁碟現況決定，可以重複執行。
/// </summary>
public sealed class TransactionRunner(IProjectFileSystem fileSystem, Func<string>? idFactory = null)
{
    private const string JournalName = "journal.json";
    private readonly Func<string> _idFactory = idFactory ?? (() => Guid.NewGuid().ToString("N"));

    public static string WorkArea(RepoLocation repo) => Path.Combine(repo.GitDir, "skillhub");

    public async Task<TransactionResult> ApplyAsync(RepoLocation repo, IReadOnlyList<FileChange> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(changes);
        var txDir = Path.Combine(WorkArea(repo), "tx-" + _idFactory());
        var steps = new List<JournalStep>();
        try
        {
            // 1. 準備：新內容寫到 tx/new/，專案完全沒碰
            fileSystem.CreateDirectory(Path.Combine(txDir, "new"));
            fileSystem.CreateDirectory(Path.Combine(txDir, "backup"));
            for (var i = 0; i < changes.Count; i++)
            {
                var change = changes[i];
                var target = Full(repo, change.Path);
                switch (change.Kind)
                {
                    case FileChangeKind.WriteFile:
                        var staged = Path.Combine(txDir, "new", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        await fileSystem.WriteAllBytesAsync(staged, change.Content ?? [], cancellationToken).ConfigureAwait(false);
                        var backup = fileSystem.FileExists(target) ? Path.Combine(txDir, "backup", i.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
                        steps.Add(new JournalStep("write", change.Path, staged, backup));
                        break;
                    case FileChangeKind.DeleteFile:
                        steps.Add(new JournalStep("delete", change.Path, null, Path.Combine(txDir, "backup", i.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                        break;
                    case FileChangeKind.CreateDirectory:
                        steps.Add(new JournalStep("mkdir", change.Path, null, null));
                        break;
                    case FileChangeKind.RemoveDirectory:
                        steps.Add(new JournalStep("rmdir", change.Path, null, null));
                        break;
                }
            }

            // 2. 日誌
            await fileSystem.WriteAllBytesAsync(Path.Combine(txDir, JournalName), SerializeJournal(steps), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteTree(txDir);
            return new TransactionResult(false, null, Describe(ex));
        }

        // 3. 套用
        string? current = null;
        try
        {
            foreach (var step in steps)
            {
                current = step.Path;
                cancellationToken.ThrowIfCancellationRequested();
                Apply(repo, step);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Rollback(repo, steps);
            TryDeleteTree(txDir);
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return new TransactionResult(false, current, Describe(ex));
        }

        // 4. 完成：先刪日誌（提交點），再刪交易資料夾
        TryDeleteFile(Path.Combine(txDir, JournalName));
        TryDeleteTree(txDir);
        return TransactionResult.Success;
    }

    /// <summary>復原殘留的交易；回傳依日誌復原的交易數（&gt; 0 → SH-W012）。</summary>
    public async Task<int> RecoverAsync(RepoLocation repo, CancellationToken cancellationToken)
    {
        var area = WorkArea(repo);
        if (!fileSystem.DirectoryExists(area))
        {
            return 0;
        }

        var recovered = 0;
        foreach (var txDir in fileSystem.GetDirectories(area, "tx-*").Order(StringComparer.Ordinal))
        {
            var journal = await fileSystem.ReadAllBytesAsync(Path.Combine(txDir, JournalName), cancellationToken).ConfigureAwait(false);
            if (journal is not null)
            {
                var steps = DeserializeJournal(journal);
                if (steps is not null)
                {
                    Rollback(repo, steps);
                    recovered++;
                }
            }

            TryDeleteTree(txDir);
        }

        return recovered;
    }

    private void Apply(RepoLocation repo, JournalStep step)
    {
        var target = Full(repo, step.Path);
        switch (step.Kind)
        {
            case "mkdir":
                fileSystem.CreateDirectory(target);
                break;
            case "write":
                if (step.Backup is not null)
                {
                    fileSystem.MoveFile(target, step.Backup, overwrite: false);
                }

                fileSystem.MoveFile(step.Staged!, target, overwrite: false);
                break;
            case "delete":
                fileSystem.MoveFile(target, step.Backup!, overwrite: false);
                break;
            case "rmdir":
                if (fileSystem.DirectoryExists(target) && fileSystem.ListEntries(target).Count == 0)
                {
                    fileSystem.DeleteEmptyDirectory(target);
                }

                break;
        }
    }

    /// <summary>反向復原；每一步都依磁碟現況判斷是否已執行，盡力而為（單一步驟失敗不中斷其他步驟）。</summary>
    private void Rollback(RepoLocation repo, IReadOnlyList<JournalStep> steps)
    {
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            var step = steps[i];
            var target = Full(repo, step.Path);
            try
            {
                switch (step.Kind)
                {
                    case "mkdir":
                        if (fileSystem.DirectoryExists(target) && fileSystem.ListEntries(target).Count == 0)
                        {
                            fileSystem.DeleteEmptyDirectory(target);
                        }

                        break;
                    case "write":
                        if (step.Backup is not null)
                        {
                            if (fileSystem.FileExists(step.Backup))
                            {
                                if (fileSystem.FileExists(target))
                                {
                                    fileSystem.DeleteFile(target);
                                }

                                fileSystem.MoveFile(step.Backup, target, overwrite: false);
                            }
                        }
                        else if (fileSystem.FileExists(target) && step.Staged is not null && !fileSystem.FileExists(step.Staged))
                        {
                            // 新增的檔案：暫存檔已被移入目標 → 刪除
                            fileSystem.DeleteFile(target);
                        }

                        break;
                    case "delete":
                        if (fileSystem.FileExists(step.Backup!))
                        {
                            fileSystem.MoveFile(step.Backup!, target, overwrite: true);
                        }

                        break;
                    case "rmdir":
                        if (!fileSystem.DirectoryExists(target))
                        {
                            fileSystem.CreateDirectory(target);
                        }

                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 盡力復原；日誌仍在時下一次指令會再試
            }
        }
    }

    private static string Full(RepoLocation repo, string relative) =>
        Path.Combine(repo.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Describe(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "沒有權限",
        IOException io when io.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) => "磁碟已滿",
        IOException => "檔案無法寫入或被鎖定",
        _ => ex.GetType().Name,
    };

    private void TryDeleteTree(string path)
    {
        try
        {
            if (fileSystem.DirectoryExists(path))
            {
                fileSystem.DeleteDirectoryTree(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 留下的 tx 資料夾會在下一次指令清除
        }
    }

    private void TryDeleteFile(string path)
    {
        try
        {
            if (fileSystem.FileExists(path))
            {
                fileSystem.DeleteFile(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed record JournalStep(string Kind, string Path, string? Staged, string? Backup);

    private static byte[] SerializeJournal(IReadOnlyList<JournalStep> steps)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("version", 1);
            json.WriteStartArray("steps");
            foreach (var step in steps)
            {
                json.WriteStartObject();
                json.WriteString("kind", step.Kind);
                json.WriteString("path", step.Path);
                json.WriteString("staged", step.Staged);
                json.WriteString("backup", step.Backup);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static List<JournalStep>? DeserializeJournal(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(content));
            var steps = new List<JournalStep>();
            foreach (var e in document.RootElement.GetProperty("steps").EnumerateArray())
            {
                string? Str(string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var kind = Str("kind");
                var path = Str("path");
                if (kind is null || path is null || path.Split('/').Any(s => s is ".." or "") || Path.IsPathRooted(path))
                {
                    return null;
                }

                steps.Add(new JournalStep(kind, path, Str("staged"), Str("backup")));
            }

            return steps;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}
