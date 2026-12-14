using SkillHub.Domain.Installer;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Installer;

/// <summary>contracts/cli-installer.md §3 的 action。</summary>
public enum InstallAction
{
    Installed,
    Updated,
    Repaired,
    Unchanged,
    Switched,
    Removed,
    Failed,
}

public static class InstallActions
{
    public static string ToValue(this InstallAction action) => action switch
    {
        InstallAction.Installed => "installed",
        InstallAction.Updated => "updated",
        InstallAction.Repaired => "repaired",
        InstallAction.Unchanged => "unchanged",
        InstallAction.Switched => "switched",
        InstallAction.Removed => "removed",
        InstallAction.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}

/// <summary>一個 (Skill, CLI) 的結果（installer-result.schema.json 的 result）。</summary>
public sealed record UnitResult(
    string Skill,
    CliTarget Cli,
    InstallMode? Mode,
    InstallAction Action,
    string? FromVersion,
    string? ToVersion,
    string? MinCli,
    IReadOnlyList<string> Files,
    IReadOnlyList<InstallerIssue> Errors,
    IReadOnlyList<InstallerIssue> Warnings)
{
    /// <summary>稽核用：結果中第一個錯誤碼。</summary>
    public string? Code => Errors.Count > 0 ? Errors[0].Code : null;
}

/// <summary>JSON 的 <c>registry</c>：source 為 network／cache／none。</summary>
public sealed record RegistryInfo(string Name, string IndexUrl, string Source, string? CachedAt);

/// <summary>install／update／uninstall 的結果。頂層錯誤時 <see cref="Results"/> 為空（contracts/error-codes.md §2）。</summary>
public sealed record InstallerReport(
    string Command,
    RegistryInfo? Registry,
    IReadOnlyList<InstallerIssue> Errors,
    IReadOnlyList<InstallerIssue> Warnings,
    IReadOnlyList<UnitResult> Results)
{
    /// <summary>頂層與各單位的全部錯誤碼（結束碼依此選擇）。</summary>
    public IEnumerable<string> ErrorCodes => Errors.Select(e => e.Code).Concat(Results.SelectMany(r => r.Errors).Select(e => e.Code));
}
