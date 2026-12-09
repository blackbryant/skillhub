using SkillHub.Application.Registry.Ports;

namespace SkillHub.Infrastructure.Registry;

/// <summary>某個 commit 中的 repo 檔案（經由 <see cref="IGitRepository"/> 讀取，不需要 checkout）。</summary>
public sealed class GitCommitRepoFiles(IGitRepository git, string commit) : IRepoFiles
{
    public Task<IReadOnlyList<string>> ListFilesAsync(string directory, CancellationToken cancellationToken) =>
        git.ListFilesAtAsync(commit, directory.Replace('\\', '/').TrimEnd('/'), cancellationToken);

    public Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken) =>
        git.ReadFileAtAsync(commit, path.Replace('\\', '/'), cancellationToken);
}
