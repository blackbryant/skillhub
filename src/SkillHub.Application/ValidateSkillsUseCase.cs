using SkillHub.Application.Ports;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;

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

        var validator = new SkillValidator(reader, fileSystem);
        foreach (var source in located.Sources)
        {
            var (result, _) = await validator.ValidateAsync(source, cancellationToken).ConfigureAwait(false);
            results.Add(result);
        }

        return new ValidationReport(results.OrderBy(r => r.Path, StringComparer.Ordinal).ToList());
    }
}
