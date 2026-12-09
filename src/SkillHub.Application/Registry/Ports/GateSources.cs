using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;

namespace SkillHub.Application.Registry.Ports;

/// <summary>例外清單 YAML 解析結果：成功時有原始項目，失敗時有一筆 SH-E303（行號＝YAML 出錯行）。</summary>
public sealed record ExceptionListReadResult(IReadOnlyList<RawExceptionEntry>? Entries, GateIssue? Error);

/// <summary>解析 <c>skillhub-exceptions.yml</c>（YAML 在 Infrastructure，Domain 不參考 YamlDotNet）。</summary>
public interface IExceptionListReader
{
    /// <param name="file">例外清單相對 repo 根目錄的路徑（錯誤位置）。</param>
    ExceptionListReadResult Read(string text, string file);
}

/// <summary>已發佈版本：Skill 名稱 → 版本集合（序數）。</summary>
public abstract record PublishedVersionsResult
{
    private PublishedVersionsResult()
    {
    }

    public sealed record Available(IReadOnlyDictionary<string, IReadOnlySet<string>> Versions) : PublishedVersionsResult
    {
        public static Available None { get; } = new(new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal));

        public bool IsPublished(string name) => Versions.TryGetValue(name, out var v) && v.Count > 0;

        public bool HasVersion(string name, string version) => Versions.TryGetValue(name, out var v) && v.Contains(version);
    }

    /// <summary>讀取失敗（404 以外的錯誤）→ SH-E312。</summary>
    public sealed record Unavailable(string Reason) : PublishedVersionsResult;
}

/// <summary>讀目前的 index.json（檔案或網址），只取 name＋version（research R11）。</summary>
public interface IPublishedVersionsSource
{
    Task<PublishedVersionsResult> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// gitleaks 報告的內容（只有檔案、行號、規則，絕不含機密原文）。
/// <see cref="Skipped"/>＝本機演練 <c>--skip-secrets</c>；<see cref="Errors"/> 非空＝報告缺少或無法解析（SH-E313）。
/// </summary>
public sealed record SecretsInput(bool Skipped, int ReportCount, IReadOnlyList<SecretFinding> Findings, IReadOnlyList<string> Errors)
{
    public static SecretsInput Skip { get; } = new(true, 0, [], []);

    public static SecretsInput None { get; } = new(false, 0, [], []);
}

/// <summary>機密命中的位置（檔案相對 repo 根目錄、<c>/</c> 分隔）。</summary>
public sealed record SecretFinding(string File, int Line, string RuleId);
