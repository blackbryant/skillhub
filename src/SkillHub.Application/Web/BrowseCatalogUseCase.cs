using SkillHub.Application.Ports;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Application.Web;

/// <summary>目錄：F01 掃描 → F01 驗證 → 顯示欄位 → SH-W105（006 data-model）。每次重新讀取，不快取（research R17）。</summary>
public sealed class BrowseCatalogUseCase(ISkillLocator locator, SkillValidator validator, ISkillFileSystem fileSystem)
{
    public async Task<Catalog> ExecuteAsync(string skillsRoot, CancellationToken cancellationToken)
    {
        if (!fileSystem.DirectoryExists(skillsRoot))
        {
            return new Catalog(skillsRoot, false, []);
        }

        var located = await locator.LocateAsync(skillsRoot, cancellationToken).ConfigureAwait(false);
        var realRoot = fileSystem.TryResolveRealPath(skillsRoot, out var resolved) ? resolved : skillsRoot;

        var entries = new List<CatalogEntry>();
        foreach (var source in located.Sources)
        {
            // FR-008：SKILL.md 本身是符號連結且指到 Skill 資料夾外 → 不列入
            if (fileSystem.TryResolveRealPath(source.Path, out var realFile) && !PathContainment.IsUnder(realFile, realRoot))
            {
                continue;
            }

            var (result, read) = await validator.ValidateAsync(source, cancellationToken).ConfigureAwait(false);
            var relative = Path.GetRelativePath(skillsRoot, source.Path).Replace('\\', '/');
            entries.Add(new CatalogEntry(relative, SkillDisplayReader.Read(read.Document), result, read));
        }

        var duplicates = CatalogRules.FindDuplicateNames(entries.Select(e => (e.RelativePath, e.Display)).ToList());
        var withWarnings = entries
            .Select(e => duplicates.TryGetValue(e.RelativePath, out var warning)
                ? e with { Result = new SkillValidationResult(e.Result.Path, e.Result.Skill, [.. e.Result.Errors, .. e.Result.Warnings, warning]) }
                : e)
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .ToList();

        return new Catalog(skillsRoot, true, withWarnings);
    }
}
