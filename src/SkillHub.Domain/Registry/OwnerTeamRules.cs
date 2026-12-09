using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry;

/// <summary>FR-007a：負責人必須在 <c>registry/policy/approved-teams.txt</c>（contracts/registry-files.md §2）。</summary>
public static class OwnerTeamRules
{
    /// <summary>解析核准團隊清單；任何一行不是 <c>@&lt;組織&gt;/&lt;團隊&gt;</c> → 整份無效。比對不分大小寫。</summary>
    public static (IReadOnlySet<string>? Teams, string? Error) ParseApprovedTeams(string text)
    {
        var teams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = TextEncodingRules.SplitLines(text);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (!FieldPatterns.IsValidOwner(line))
            {
                return (null, $"核准團隊清單第 {i + 1} 行不是 @<組織>/<團隊> 格式");
            }

            teams.Add(line);
        }

        return (teams, null);
    }

    public static GateIssue? Check(string owner, int ownerLine, string skillFile, IReadOnlySet<string> approved) =>
        approved.Contains(owner)
            ? null
            : new GateIssue(
                ErrorCodes.OwnerNotApproved, skillFile, ownerLine,
                $"負責人「{owner}」不在核准團隊清單",
                "改成核准團隊，或請 Registry 管理者把團隊加入 registry/policy/approved-teams.txt")
            { Field = "owner" };
}
