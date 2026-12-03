namespace SkillHub.Domain.Model;

/// <summary>一筆錯誤或警告。四項資訊都必填（FR-006、FR-007）。</summary>
public sealed record ValidationIssue
{
    public ValidationIssue(string code, string field, int line, string message, string suggestion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestion);
        ArgumentOutOfRangeException.ThrowIfNegative(line);

        Code = code;
        Severity = code.StartsWith("SH-W", StringComparison.Ordinal) ? Severity.Warning : Severity.Error;
        Field = field;
        Line = line;
        Message = message;
        Suggestion = suggestion;
    }

    public string Code { get; }

    public Severity Severity { get; }

    /// <summary>YAML 鍵路徑，或檔案層級標示（（檔案）、（描述資訊）、（指令內容））。</summary>
    public string Field { get; }

    /// <summary>1-based 行號；0 代表不適用。</summary>
    public int Line { get; }

    public string Message { get; }

    public string Suggestion { get; }

    /// <summary>contracts/error-codes.md「排序規則」：行號 → 欄位（序數） → 錯誤碼。</summary>
    public static IReadOnlyList<ValidationIssue> Sort(IEnumerable<ValidationIssue> issues) =>
        issues
            .OrderBy(i => i.Line)
            .ThenBy(i => i.Field, StringComparer.Ordinal)
            .ThenBy(i => i.Code, StringComparer.Ordinal)
            .ToList();
}
