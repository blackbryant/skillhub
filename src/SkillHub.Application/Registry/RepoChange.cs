namespace SkillHub.Application.Registry;

public enum RepoChangeStatus
{
    Added,
    Modified,
    Deleted,
}

/// <summary><c>git diff --name-status</c> 的一筆（data-model RepoChange）。</summary>
public sealed record RepoChange(RepoChangeStatus Status, string Path);

/// <summary>git 指令失敗。訊息只含指令名稱、結束碼與 git 的錯誤輸出，不含環境變數。</summary>
public sealed class GitCommandException : Exception
{
    public GitCommandException(string command, int exitCode, string detail)
        : base($"git {command} 失敗（結束碼 {exitCode}）{(string.IsNullOrWhiteSpace(detail) ? "" : "：" + detail)}")
    {
        Command = command;
        ExitCode = exitCode;
    }

    public string Command { get; }

    public int ExitCode { get; }
}
