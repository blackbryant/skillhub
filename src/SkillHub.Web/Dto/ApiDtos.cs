using SkillHub.Application.Ports;
using SkillHub.Application.Web;
using SkillHub.Domain.Model;

namespace SkillHub.Web.Dto;

// specs/006-web-ui/contracts/web-api.md 的 JSON 型別（camelCase 由 System.Text.Json 的 Web 預設處理）

internal sealed record IssueDto(string Code, string Severity, string Field, int Line, string Message, string Suggestion);

internal sealed record SkillMetadataDto(
    string Name,
    string Version,
    string Description,
    string Owner,
    IReadOnlyList<string> Targets,
    IReadOnlyDictionary<string, string> MinCli,
    IReadOnlyList<string> Scripts);

internal sealed record ValidationResultDto(bool Passed, SkillMetadataDto? Skill, IReadOnlyList<IssueDto> Errors, IReadOnlyList<IssueDto> Warnings);

internal sealed record SkillDisplayDto(string? Name, string? Version, string? Description, string? Owner, IReadOnlyList<string> Targets);

internal sealed record SkillSummaryDto(string Path, SkillDisplayDto Display, bool Passed, int ErrorCount, int WarningCount, bool HasDuplicateName);

internal sealed record CatalogDto(string SkillsRoot, bool SkillsRootExists, IReadOnlyList<SkillSummaryDto> Skills);

internal sealed record SourceDto(string Status, string? Text);

internal sealed record SkillDetailDto(string Path, SkillDisplayDto Display, ValidationResultDto Result, string? Body, SourceDto Source);

internal sealed record OnlineValidationDto(string FileName, string? Content, ValidationResultDto Result);

internal static class ApiDtoMapper
{
    public static IssueDto ToDto(this ValidationIssue issue) =>
        new(issue.Code, issue.Severity == Severity.Error ? "error" : "warning", issue.Field, issue.Line, issue.Message, issue.Suggestion);

    /// <summary>腳本只有路徑；後端不讀腳本內容（FR-008）。</summary>
    public static SkillMetadataDto ToDto(this SkillMetadata skill) =>
        new(
            skill.Name,
            skill.Version,
            skill.Description,
            skill.Owner,
            skill.Targets.Select(t => t.ToValue()).ToList(),
            skill.MinCli.ToDictionary(kv => kv.Key.ToValue(), kv => kv.Value, StringComparer.Ordinal),
            skill.Scripts);

    public static ValidationResultDto ToDto(this SkillValidationResult result) =>
        new(result.Passed, result.Skill?.ToDto(), result.Errors.Select(ToDto).ToList(), result.Warnings.Select(ToDto).ToList());

    public static SkillDisplayDto ToDto(this SkillDisplayInfo display) =>
        new(display.Name, display.Version, display.Description, display.Owner, display.Targets.Select(t => t.ToValue()).ToList());

    public static SkillSummaryDto ToSummary(this CatalogEntry entry) =>
        new(entry.RelativePath, entry.Display.ToDto(), entry.Result.Passed, entry.Result.Errors.Count, entry.Result.Warnings.Count, entry.HasDuplicateName);

    public static CatalogDto ToDto(this Catalog catalog) =>
        new(catalog.SkillsRoot, catalog.SkillsRootExists, catalog.Entries.Select(ToSummary).ToList());

    public static string ToValue(this SourceStatus status) => status switch
    {
        SourceStatus.Ok => "ok",
        SourceStatus.Empty => "empty",
        SourceStatus.NotUtf8 => "notUtf8",
        _ => "unreadable",
    };

    /// <summary>原文只在可用 UTF-8 顯示時回傳（contracts/web-api.md）。</summary>
    public static SkillDetailDto ToDto(this SkillDetail detail) =>
        new(
            detail.Entry.RelativePath,
            detail.Entry.Display.ToDto(),
            detail.Entry.Result.ToDto(),
            detail.Body,
            new SourceDto(detail.SourceStatus.ToValue(), detail.SourceStatus == SourceStatus.Ok ? detail.SourceText : null));

    public static OnlineValidationDto ToDto(this OnlineValidation validation) =>
        new(validation.FileName, validation.Content, validation.Result.ToDto());
}
