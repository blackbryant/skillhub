using SkillHub.Application.Ports;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Application;

/// <summary>一般模式與 CI 呼叫模式共用的唯一驗證入口（FR-008）。</summary>
public sealed class ValidateSkillsUseCase(ISkillLocator locator, ISkillDocumentReader reader, ISkillFileSystem fileSystem)
{
    public async Task<ValidationReport> ExecuteAsync(string path, CancellationToken cancellationToken)
    {
        var located = await locator.LocateAsync(path, cancellationToken).ConfigureAwait(false);
        var results = new List<SkillValidationResult>();

        if (located.Issue is not null)
        {
            results.Add(new SkillValidationResult(located.FailedPath ?? path, null, [located.Issue]));
        }

        foreach (var source in located.Sources)
        {
            var read = await reader.ReadAsync(source, cancellationToken).ConfigureAwait(false);
            results.Add(read.Document is null
                ? new SkillValidationResult(source.Path, null, read.Issues)
                : SkillFormatRules.Validate(source.Path, source.SkillDirectory, read.Document, fileSystem));
        }

        return new ValidationReport(results.OrderBy(r => r.Path, StringComparer.Ordinal).ToList());
    }
}
