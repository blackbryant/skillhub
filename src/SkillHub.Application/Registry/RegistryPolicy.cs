using System.Text.Json;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry;

/// <summary>
/// 三份政策檔（data-model RegistryPolicy）。每份各自可能無效：無效時 <c>…Error</c> 有原因，
/// 受影響的檢查回 SH-E313，不可預設通過（FR-010）。
/// </summary>
public sealed record RegistryPolicy(
    DangerousCommandPolicy? Commands,
    string? CommandsError,
    IReadOnlySet<string>? ApprovedLicenses,
    string? LicensesError,
    IReadOnlySet<string>? ApprovedTeams,
    string? TeamsError)
{
    public const string DangerousCommandsFile = "registry/policy/dangerous-commands.json";
    public const string ApprovedLicensesFile = "registry/policy/approved-licenses.json";
    public const string ApprovedTeamsFile = "registry/policy/approved-teams.txt";
}

/// <summary>從某個 commit（或工作目錄）讀政策檔。PR 模式讀 head：政策檔的變更由 CODEOWNERS 要求安全負責人核准（FR-005a）。</summary>
public static class RegistryPolicyLoader
{
    public static async Task<RegistryPolicy> LoadAsync(IRepoFiles files, CancellationToken cancellationToken)
    {
        var commandsText = await ReadTextAsync(files, RegistryPolicy.DangerousCommandsFile, cancellationToken).ConfigureAwait(false);
        var licensesText = await ReadTextAsync(files, RegistryPolicy.ApprovedLicensesFile, cancellationToken).ConfigureAwait(false);
        var teamsText = await ReadTextAsync(files, RegistryPolicy.ApprovedTeamsFile, cancellationToken).ConfigureAwait(false);

        DangerousCommandPolicy? commands = null;
        string? commandsError;
        if (commandsText.Error is not null)
        {
            commandsError = commandsText.Error;
        }
        else
        {
            (commands, commandsError) = DangerousCommandPolicy.Parse(commandsText.Text!);
        }

        IReadOnlySet<string>? licenses = null;
        var licensesError = licensesText.Error;
        if (licensesError is null)
        {
            (licenses, licensesError) = ParseLicenses(licensesText.Text!);
        }

        IReadOnlySet<string>? teams = null;
        var teamsError = teamsText.Error;
        if (teamsError is null)
        {
            (teams, teamsError) = OwnerTeamRules.ParseApprovedTeams(teamsText.Text!);
        }

        return new RegistryPolicy(commands, commandsError, licenses, licensesError, teams, teamsError);
    }

    /// <summary>contracts/registry-files.md §4：<c>schemaVersion "1.0"</c>、<c>licenses</c> 非空字串陣列；比對不分大小寫。</summary>
    public static (IReadOnlySet<string>? Licenses, string? Error) ParseLicenses(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.String || version.GetString() != "1.0"
                || !root.TryGetProperty("licenses", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return (null, "核准授權清單必須有 schemaVersion \"1.0\" 與 licenses 陣列");
            }

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                {
                    return (null, "核准授權清單中有不是文字或空白的項目");
                }

                set.Add(item.GetString()!.Trim());
            }

            return (set, null);
        }
        catch (JsonException)
        {
            return (null, "核准授權清單不是合法的 JSON");
        }
    }

    private static async Task<(string? Text, string? Error)> ReadTextAsync(IRepoFiles files, string path, CancellationToken cancellationToken)
    {
        var bytes = await files.ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            return (null, $"政策檔 {path} 不存在");
        }

        var text = TextEncodingRules.TryDecode(bytes);
        return text is null ? (null, $"政策檔 {path} 不是 UTF-8 文字") : (text, null);
    }
}
