using System.Text.RegularExpressions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Registry.Index;

/// <summary>
/// 寫入前的不變條件（contracts/index.md「不變條件」、index.schema.json 的欄位規則）。任何一條違反 → SH-E328，不寫入。
/// 這是程式錯誤或來源資料損毀的保護網：正常流程產生的 index 一定通過。
/// </summary>
public static partial class IndexInvariants
{
    /// <summary>index.schema.json 的 <c>package.url</c> 規則。</summary>
    [GeneratedRegex(@"^https://github\.com/[^/]+/[^/]+/releases/download/[^/]+/[^/]+\.zip$", RegexOptions.CultureInvariant)]
    private static partial Regex PackageUrlPattern();

    public static IReadOnlyList<string> Check(RegistryIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        var errors = new List<string>();

        for (var i = 1; i < index.Skills.Count; i++)
        {
            if (string.CompareOrdinal(index.Skills[i - 1].Name, index.Skills[i].Name) >= 0)
            {
                errors.Add($"skills 未依名稱序數排序或名稱重複：{index.Skills[i - 1].Name}、{index.Skills[i].Name}");
            }
        }

        foreach (var skill in index.Skills)
        {
            var at = skill.Name;
            if (!FieldPatterns.IsValidName(skill.Name))
            {
                errors.Add($"{at}：name 格式錯誤");
            }

            if (string.IsNullOrWhiteSpace(skill.Description) || FieldPatterns.CodePointLength(skill.Description) > 200)
            {
                errors.Add($"{at}：description 必須是 1–200 字");
            }

            if (!FieldPatterns.IsValidOwner(skill.Owner))
            {
                errors.Add($"{at}：owner 格式錯誤");
            }

            if (skill.Versions.Count == 0)
            {
                errors.Add($"{at}：versions 不可為空");
                continue;
            }

            for (var i = 1; i < skill.Versions.Count; i++)
            {
                if (skill.Versions[i - 1].Version.CompareTo(skill.Versions[i].Version) >= 0)
                {
                    errors.Add($"{at}：versions 未依語意化版本排序或版本重複：{skill.Versions[i - 1].Version}、{skill.Versions[i].Version}");
                }
            }

            if (skill.AllDeprecated != skill.Versions.All(v => v.Deprecated))
            {
                errors.Add($"{at}：allDeprecated 與各版本的 deprecated 不一致");
            }

            if (skill.AllDeprecated && skill.Stale)
            {
                errors.Add($"{at}：全部下架時 stale 必須為 false");
            }

            foreach (var version in skill.Versions)
            {
                CheckVersion($"{at}@{version.Version}", version, errors);
            }
        }

        return errors;
    }

    private static void CheckVersion(string at, IndexVersion version, List<string> errors)
    {
        if (version.Version.HasBuild)
        {
            errors.Add($"{at}：版本不可帶有建置資訊");
        }

        if (version.Deprecation is { } deprecation && string.IsNullOrWhiteSpace(deprecation.Reason))
        {
            errors.Add($"{at}：下架原因不可空白");
        }

        if (version.Targets.Count == 0 || version.Targets.Distinct().Count() != version.Targets.Count)
        {
            errors.Add($"{at}：targets 不可為空或重複");
        }

        if (version.MinCli.Select(p => p.Key).Distinct().Count() != version.MinCli.Count)
        {
            errors.Add($"{at}：minCli 的 CLI 重複");
        }

        var packageClis = version.Packages.Select(p => p.Cli).ToList();
        if (!new HashSet<CliTarget>(packageClis).SetEquals(version.Targets) || packageClis.Count != version.Targets.Count)
        {
            errors.Add($"{at}：packages 的 cli 必須與 targets 相同");
        }

        var ordered = version.Packages.Select(p => p.Cli.ToValue()).ToList();
        if (!ordered.SequenceEqual(ordered.Order(StringComparer.Ordinal)))
        {
            errors.Add($"{at}：packages 未依 cli 排序");
        }

        foreach (var package in version.Packages)
        {
            if (!ReleaseRecordSerializer.IsSha256(package.Sha256))
            {
                errors.Add($"{at}：{package.Cli.ToValue()} 的 sha256 格式錯誤");
            }

            if (package.Size <= 0)
            {
                errors.Add($"{at}：{package.Cli.ToValue()} 的 size 必須大於 0");
            }

            if (!PackageUrlPattern().IsMatch(package.Url))
            {
                errors.Add($"{at}：{package.Cli.ToValue()} 的 url 不是 GitHub Release 的下載網址");
            }
        }
    }
}
