using SkillHub.Domain.Model;

namespace SkillHub.Domain.Registry;

/// <summary>Gate Report 中套件相關錯誤的套件資訊（schema <c>issue.package</c>）。</summary>
public sealed record GatePackage(PackageEcosystem Ecosystem, string Name, string Version, string? License);

/// <summary>
/// Gate Report 的一筆錯誤或警告（schema <c>issue</c>）。檔案一律相對 repo 根目錄、<c>/</c> 分隔；
/// 行號 0＝不適用。訊息不得包含機密原文或命中行原文。
/// </summary>
public sealed record GateIssue
{
    public GateIssue(string code, string file, int line, string message, string suggestion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestion);
        ArgumentOutOfRangeException.ThrowIfNegative(line);

        Code = code;
        Severity = code.StartsWith("SH-W", StringComparison.Ordinal) ? Severity.Warning : Severity.Error;
        File = NormalizePath(file);
        Line = line;
        Message = message;
        Suggestion = suggestion;
    }

    public string Code { get; }

    public Severity Severity { get; }

    public string File { get; }

    public int Line { get; }

    public string Message { get; }

    public string Suggestion { get; }

    /// <summary>001 格式錯誤的欄位；其他檢查為 null。</summary>
    public string? Field { get; init; }

    /// <summary>危險指令規則 id 或 gitleaks 規則 id。</summary>
    public string? Rule { get; init; }

    public GatePackage? Package { get; init; }

    /// <summary>名稱重複時的其他 SKILL.md 路徑。</summary>
    public IReadOnlyList<string>? Related { get; init; }

    /// <summary>001 的 <see cref="ValidationIssue"/> 原樣轉換（FR-002）：碼、欄位、行號、訊息、建議都保留。</summary>
    public static GateIssue FromValidation(ValidationIssue issue, string skillFile) =>
        new(issue.Code, skillFile, issue.Line, issue.Message, issue.Suggestion) { Field = issue.Field };

    /// <summary>排序：檔案 → 行號 → 碼（皆序數）。</summary>
    public static IReadOnlyList<GateIssue> Sort(IEnumerable<GateIssue> issues) =>
        issues
            .OrderBy(i => i.File, StringComparer.Ordinal)
            .ThenBy(i => i.Line)
            .ThenBy(i => i.Code, StringComparer.Ordinal)
            .ToList();

    public static string NormalizePath(string path) => path.Replace('\\', '/');
}
