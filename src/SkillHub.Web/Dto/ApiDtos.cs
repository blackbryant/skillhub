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
}
