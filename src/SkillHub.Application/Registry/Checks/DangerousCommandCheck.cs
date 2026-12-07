using System.Text.RegularExpressions;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry.Checks;

/// <summary>FR-004、FR-005：所有通過 encoding 的檔案逐行掃描（例外清單本身除外），再與例外清單比對。</summary>
public static class DangerousCommandCheck
{
    public static (CheckResult Result, IReadOnlyList<UsedException> Used) Run(SkillSnapshot skill, RegistryPolicy policy, IExceptionListReader exceptionReader)
    {
        if (policy.Commands is null)
        {
            return (CheckResult.From(GateCheck.DangerousCommands, [OwnerTeamCheck.PolicyError(RegistryPolicy.DangerousCommandsFile, policy.CommandsError!)]), []);
        }

        var issues = new List<GateIssue>();
        var exceptionsFile = skill.SkillDirectory + "/" + DangerousCommandScanner.ExceptionsFileName;
        ExceptionList? list = null;
        if (skill.Texts.TryGetValue(exceptionsFile, out var exceptionsText))
        {
            var read = exceptionReader.Read(exceptionsText, exceptionsFile);
            if (read.Error is not null)
            {
                issues.Add(read.Error);
            }
            else
            {
                var (created, errors) = ExceptionList.Create(read.Entries!, exceptionsFile);
                list = created;
                issues.AddRange(errors);
            }
        }
        else if (skill.Files.ContainsKey(exceptionsFile))
        {
            // 不是 UTF-8：encoding 已回報 SH-E310，這裡註明例外清單不生效
            issues.Add(ExceptionList.Invalid(exceptionsFile, 0, "例外清單不是 UTF-8 文字，無法讀取"));
        }

        var hits = new List<CommandHit>();
        try
        {
            foreach (var (path, text) in skill.Texts)
            {
                if (!DangerousCommandScanner.IsExceptionsFile(path))
                {
                    hits.AddRange(DangerousCommandScanner.Scan(policy.Commands, path, text));
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            issues.Add(new GateIssue(
                ErrorCodes.CheckIncomplete, skill.SkillFile, 0,
                "危險指令比對逾時（單一規則超過 1 秒），檢查判定失敗",
                "縮短過長的行；若是規則本身的問題，請安全負責人修正危險指令清單"));
            return (CheckResult.From(GateCheck.DangerousCommands, issues), []);
        }

        var rules = policy.Commands.Rules.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var match = ExceptionMatcher.Match(hits, list, skill.SkillDirectory, exceptionsFile, rules);
        issues.AddRange(match.Issues);
        return (CheckResult.From(GateCheck.DangerousCommands, issues), match.Used);
    }
}
