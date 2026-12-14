using SkillHub.Application.Installer.Ports;

namespace SkillHub.Infrastructure.Installer;

/// <summary>
/// research R9：<c>&lt;git-dir&gt;/skillhub/write.lock</c> 以作業系統獨占開檔（<c>FileShare.None</c>＋<c>DeleteOnClose</c>）。
/// 拿不到時每 200 ms 重試，最多 10 秒（SH-E018）。程序結束時作業系統自動釋放，不會留下殘留鎖。
/// </summary>
public sealed class FileWriteLock(TimeProvider time, TimeSpan? timeout = null) : IWriteLock
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    public async Task<IDisposable?> TryAcquireAsync(string gitDir, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(gitDir, "skillhub");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "write.lock");
        var deadline = time.GetUtcNow() + (timeout ?? DefaultTimeout);
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException)
            {
                // 另一個程序持有
            }
            catch (UnauthorizedAccessException)
            {
                // Windows：DeleteOnClose 檔案正在刪除時也會拒絕存取
            }

            if (time.GetUtcNow() >= deadline)
            {
                return null;
            }

            await Task.Delay(PollInterval, time, cancellationToken).ConfigureAwait(false);
        }
    }
}
