using System.Diagnostics;
using System.Text;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;

namespace SkillHub.Registry.Cli.Adapters;

/// <summary>
/// <see cref="IGitRepository"/> 的實作：以參數陣列執行固定的 <c>git</c> 指令，不經 shell（research R2）。
/// 這是 <c>skillhub-registry</c> 中唯一啟動外部程序的地方（RegistryArchitectureTests）。
/// </summary>
public sealed class GitCli(string repositoryRoot) : IGitRepository
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<IReadOnlyList<RepoChange>> GetChangesAsync(string baseCommit, string headCommit, CancellationToken cancellationToken)
    {
        var output = await RunTextAsync(["diff", "--name-status", "--no-renames", "-z", baseCommit, headCommit, "--"], cancellationToken).ConfigureAwait(false);
        var parts = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var changes = new List<RepoChange>();
        for (var i = 0; i + 1 < parts.Length; i += 2)
        {
            var status = parts[i][0] switch
            {
                'A' => RepoChangeStatus.Added,
                'D' => RepoChangeStatus.Deleted,
                _ => RepoChangeStatus.Modified, // M、T（型別變更）都視為修改
            };
            changes.Add(new RepoChange(status, parts[i + 1]));
        }

        return changes;
    }

    public async Task<string> MergeBaseAsync(string a, string b, CancellationToken cancellationToken) =>
        (await RunTextAsync(["merge-base", a, b], cancellationToken).ConfigureAwait(false)).Trim();

    public async Task<bool> IsAncestorAsync(string ancestor, string descendant, CancellationToken cancellationToken)
    {
        var result = await RunAsync(["merge-base", "--is-ancestor", ancestor, descendant], cancellationToken).ConfigureAwait(false);
        return result.ExitCode switch
        {
            0 => true,
            1 => false,
            _ => throw Failure("merge-base --is-ancestor", result),
        };
    }

    public async Task<string> ResolveCommitAsync(string reference, CancellationToken cancellationToken) =>
        (await RunTextAsync(["rev-parse", "--verify", "--end-of-options", reference + "^{commit}"], cancellationToken).ConfigureAwait(false)).Trim();

    public async Task<byte[]?> ReadFileAtAsync(string commit, string path, CancellationToken cancellationToken)
    {
        var spec = $"{commit}:{path}";
        var exists = await RunAsync(["cat-file", "-e", spec], cancellationToken).ConfigureAwait(false);
        if (exists.ExitCode != 0)
        {
            return null;
        }

        var result = await RunAsync(["cat-file", "blob", spec], cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Stdout : throw Failure("cat-file", result);
    }

    public async Task<IReadOnlyList<string>> ListFilesAtAsync(string commit, string directory, CancellationToken cancellationToken)
    {
        List<string> args = ["ls-tree", "-r", "-z", "--name-only", "--full-tree", commit];
        if (!string.IsNullOrEmpty(directory))
        {
            args.Add("--");
            args.Add(directory.TrimEnd('/'));
        }

        var output = await RunTextAsync(args, cancellationToken).ConfigureAwait(false);
        var files = output.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    private async Task<string> RunTextAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var result = await RunAsync(args, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? Utf8.GetString(result.Stdout) : throw Failure(args[0], result);
    }

    private static GitCommandException Failure(string command, GitResult result)
    {
        var detail = result.Stderr.Trim();
        if (detail.Length > 500)
        {
            detail = detail[..500];
        }

        return new GitCommandException(command, result.ExitCode, detail);
    }

    private async Task<GitResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo
        {
            FileName = "git",
            UseShellExecute = false,
            WorkingDirectory = repositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Utf8,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["GIT_TERMINAL_PROMPT"] = "0";

        using var process = Process.Start(start) ?? throw new InvalidOperationException("無法啟動 git");
        using var stdout = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(stdout, cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await Task.WhenAll(copy, stderr).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return new GitResult(process.ExitCode, stdout.ToArray(), await stderr.ConfigureAwait(false));
    }

    private sealed record GitResult(int ExitCode, byte[] Stdout, string Stderr);
}
