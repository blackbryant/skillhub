using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry.Checks;

/// <summary>
/// Edge Cases：刪除已發佈 Skill 的來源 → SH-E311；已發佈 Skill 有變更但版本等於已發佈的某一版 → SH-W303。
/// index.json 讀不到（Unavailable）→ SH-E312。
/// </summary>
public static class SourceDeletionCheck
{
    public static CheckResult Run(string skillFile, SkillChange change, FieldValue? name, FieldValue? version, PublishedVersionsResult published)
    {
        if (published is PublishedVersionsResult.Unavailable unavailable)
        {
            return CheckResult.From(GateCheck.SourceDeletion, [new GateIssue(
                ErrorCodes.ExternalServiceUnavailable, skillFile, 0,
                $"無法讀取目前的 index.json（外部服務問題：{unavailable.Reason}），已發佈版本檢查未完成",
                "稍後重新執行檢查")]);
        }

        var available = (PublishedVersionsResult.Available)published;
        if (name is null)
        {
            return CheckResult.From(GateCheck.SourceDeletion, []);
        }

        if (change == SkillChange.Deleted)
        {
            return CheckResult.From(GateCheck.SourceDeletion, available.IsPublished(name.Value)
                ? [new GateIssue(ErrorCodes.PublishedSourceDeleted, skillFile, 0,
                    $"Skill「{name.Value}」已有發佈版本，不可刪除來源",
                    "改用下架流程（發佈指南「申請下架」）")]
                : []);
        }

        if (version is not null && available.HasVersion(name.Value, version.Value))
        {
            return CheckResult.From(GateCheck.SourceDeletion, [new GateIssue(
                ErrorCodes.VersionNotBumped, skillFile, version.Line,
                $"這個 Skill 已發佈 {version.Value}；合併後要發佈須先提高版本",
                "提高 version（例如修正版加 1）") { Field = "version" }]);
        }

        return CheckResult.From(GateCheck.SourceDeletion, []);
    }
}
