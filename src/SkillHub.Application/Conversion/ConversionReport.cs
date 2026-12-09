using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;

namespace SkillHub.Application.Conversion;

/// <summary>data-model §1：轉換請求。<see cref="Targets"/> 為 null＝每份 Skill 宣告的全部 CLI。</summary>
public sealed record ConversionRequest(string SourcePath, string OutputDirectory, IReadOnlyList<CliTarget>? Targets);

/// <summary>結果中的一個 CLI。<see cref="Files"/> 只有成功寫入時才有內容（相對輸出資料夾、<c>/</c> 分隔、序數排序）。</summary>
public sealed record TargetOutput(CliTarget Cli, string? MinCli, IReadOnlyList<string> Files);

/// <summary>
/// spec Key Entity「轉換結果」的一列（data-model §3）。
/// <see cref="Targets"/>：未通過目標檢查（001 失敗、SH-E214、SH-E210）時為空；通過目標檢查後失敗時列出本次每個 CLI 且 <c>Files</c> 為空。
/// </summary>
public sealed record SkillConversionResult
{
    public SkillConversionResult(string path, string? name, string? version, IReadOnlyList<TargetOutput> targets, IEnumerable<ValidationIssue> errors, IEnumerable<ValidationIssue> warnings)
    {
        Path = path;
        Name = name;
        Version = version;
        Targets = targets;
        Errors = ValidationIssue.Sort(errors);
        Warnings = ValidationIssue.Sort(warnings);
    }

    /// <summary>來源 SKILL.md 的完整路徑；SH-E214 時為輸出資料夾。</summary>
    public string Path { get; }

    public string? Name { get; }

    public string? Version { get; }

    public IReadOnlyList<TargetOutput> Targets { get; init; }

    public IReadOnlyList<ValidationIssue> Errors { get; }

    public IReadOnlyList<ValidationIssue> Warnings { get; }

    public bool Passed => Errors.Count == 0;
}

public sealed record ConversionSummary(int Total, int Passed, int Failed, int Errors, int Warnings);

/// <summary>一次轉換的完整結果；<see cref="Results"/> 依路徑序數排序。</summary>
public sealed record ConversionReport(string OutputDirectory, IReadOnlyList<SkillConversionResult> Results)
{
    public bool Passed => Results.All(r => r.Passed);

    public ConversionSummary Summary
    {
        get
        {
            var passed = Results.Count(r => r.Passed);
            return new ConversionSummary(Results.Count, passed, Results.Count - passed, Results.Sum(r => r.Errors.Count), Results.Sum(r => r.Warnings.Count));
        }
    }
}

/// <summary>data-model §3 InMemoryConversion：給 003 打包使用，不寫磁碟。<see cref="Files"/> 每個 CLI 一份清單。</summary>
public sealed record InMemoryConversion(SkillConversionResult Result, IReadOnlyDictionary<CliTarget, IReadOnlyList<OutputFile>> Files);
