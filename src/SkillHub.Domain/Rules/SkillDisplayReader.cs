using SkillHub.Domain.Model;

namespace SkillHub.Domain.Rules;

/// <summary>盡量讀出顯示用的欄位（006 research R5）。通過與否只看 <see cref="SkillFormatRules"/>。</summary>
public static class SkillDisplayReader
{
    public static SkillDisplayInfo Read(SkillDocument? document)
    {
        if (document is null)
        {
            return SkillDisplayInfo.Empty;
        }

        var name = Scalar(document, "name");
        return new SkillDisplayInfo(
            name?.Scalar,
            name?.Line,
            Scalar(document, "version")?.Scalar,
            Scalar(document, "description")?.Scalar,
            Scalar(document, "owner")?.Scalar,
            Targets(document));
    }

    private static FieldNode? Scalar(SkillDocument document, string key)
    {
        var node = document.Root.Entries.FirstOrDefault(e => e.Key == key)?.Value;
        return node is { Kind: FieldKind.Scalar, Scalar: not null } ? node : null;
    }

    private static IReadOnlyList<CliTarget> Targets(SkillDocument document)
    {
        var node = document.Root.Entries.FirstOrDefault(e => e.Key == "targets")?.Value;
        if (node is not { Kind: FieldKind.Sequence })
        {
            return [];
        }

        var result = new List<CliTarget>();
        foreach (var item in node.Items)
        {
            if (item.Kind == FieldKind.Scalar && CliTargets.TryParse(item.Scalar, out var target) && !result.Contains(target))
            {
                result.Add(target);
            }
        }

        return result;
    }
}
