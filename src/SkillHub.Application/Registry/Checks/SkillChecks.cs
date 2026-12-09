using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry.Checks;

/// <summary>FR-008：Skill 資料夾內所有檔案必須是 UTF-8 文字。</summary>
public static class EncodingCheck
{
    public static CheckResult Run(SkillSnapshot skill) =>
        CheckResult.From(GateCheck.Encoding, skill.Files.Keys
            .Where(path => !skill.Texts.ContainsKey(path))
            .Select(path => new GateIssue(
                ErrorCodes.NotTextFile, path, 0,
                "檔案不是 UTF-8 文字檔（Registry 不接受二進位檔或 UTF-16 等編碼）",
                "改存為 UTF-8；二進位檔請移出 Skill 資料夾")));
}

/// <summary>FR-002：001 驗證結果原樣轉換（碼、欄位、行號、訊息、建議）。</summary>
public static class FormatCheck
{
    public static CheckResult Run(SkillSnapshot skill) =>
        CheckResult.From(GateCheck.Format, skill.Validation.Errors.Concat(skill.Validation.Warnings)
            .Select(issue => GateIssue.FromValidation(issue, skill.SkillFile)));
}

/// <summary>FR-007a：owner 在核准團隊清單。讀不到 owner → skipped（原因已由 format 回報）。</summary>
public static class OwnerTeamCheck
{
    public static CheckResult Run(SkillSnapshot skill, RegistryPolicy policy)
    {
        if (policy.ApprovedTeams is null)
        {
            return CheckResult.From(GateCheck.OwnerTeam, [PolicyError(RegistryPolicy.ApprovedTeamsFile, policy.TeamsError!)]);
        }

        if (skill.Owner is not { } owner)
        {
            return CheckResult.Skipped(GateCheck.OwnerTeam, "format 檢查失敗，讀不到 owner");
        }

        var issue = OwnerTeamRules.Check(owner.Value, owner.Line, skill.SkillFile, policy.ApprovedTeams);
        return CheckResult.From(GateCheck.OwnerTeam, issue is null ? [] : [issue]);
    }

    internal static GateIssue PolicyError(string file, string reason) =>
        new(ErrorCodes.CheckIncomplete, file, 0, $"{reason}，檢查判定失敗", "修正政策檔後重新執行；政策檔需安全負責人核准");
}

/// <summary>FR-007：與 skills/ 下所有 Skill 比對名稱。讀不到 name → skipped。</summary>
public static class UniqueNameCheck
{
    public static CheckResult Run(SkillSnapshot skill, IReadOnlyList<NamedSkill> allSkills)
    {
        if (skill.Name is not { } name)
        {
            return CheckResult.Skipped(GateCheck.UniqueName, "format 檢查失敗，讀不到 name");
        }

        var issue = NameUniquenessRules.Check(new NamedSkill(skill.SkillFile, name.Value, name.Line), allSkills);
        return CheckResult.From(GateCheck.UniqueName, issue is null ? [] : [issue]);
    }
}

/// <summary>FR-003：gitleaks 命中依路徑歸屬到這個 Skill。訊息只有規則 id，不含機密原文。</summary>
public static class SecretsCheck
{
    public static CheckResult Run(string skillDirectory, SecretsInput secrets, IEnumerable<SecretFinding> findings, string errorFile) =>
        Evaluate(secrets, findings.Where(f => f.File.StartsWith(skillDirectory + "/", StringComparison.Ordinal)), errorFile);

    public static CheckResult Evaluate(SecretsInput secrets, IEnumerable<SecretFinding> findings, string errorFile)
    {
        if (secrets.Skipped)
        {
            return CheckResult.Skipped(GateCheck.Secrets, "本機演練以 --skip-secrets 略過機密掃描");
        }

        if (secrets.ReportCount == 0 || secrets.Errors.Count > 0)
        {
            var reason = secrets.ReportCount == 0 ? "沒有提供機密掃描報告" : "機密掃描結果無法讀取";
            return CheckResult.From(GateCheck.Secrets, [new GateIssue(
                ErrorCodes.CheckIncomplete, errorFile, 0, $"{reason}，檢查判定失敗", "查看 CI 執行紀錄；修正後重新執行")]);
        }

        return CheckResult.From(GateCheck.Secrets, findings.Select(f => new GateIssue(
            ErrorCodes.SecretDetected, f.File, f.Line,
            $"疑似機密（規則 {f.RuleId}），內容已隱藏",
            "移除機密並改用假值；確定是假值時，在 .gitleaksignore 登記並請安全負責人核准") { Rule = f.RuleId }));
    }
}
