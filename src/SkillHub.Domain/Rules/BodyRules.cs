using SkillHub.Domain.Model;

namespace SkillHub.Domain.Rules;

/// <summary>指令內容是否空白（SH-E105）。讀檔階段（YAML 失敗時）與欄位規則階段共用（QA analyze F2）。</summary>
public static class BodyRules
{
    public static ValidationIssue? Check(string body, int bodyStartLine) =>
        string.IsNullOrWhiteSpace(body)
            ? new ValidationIssue(ErrorCodes.BodyEmpty, ErrorCodes.BodyField, bodyStartLine, "指令內容是空白", "在描述資訊區塊之後寫給 AI 看的指令")
            : null;
}
