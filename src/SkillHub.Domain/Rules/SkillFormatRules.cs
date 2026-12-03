using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;

namespace SkillHub.Domain.Rules;

/// <summary>
/// ★ 唯一的 Skill 格式規則（FR-008）。本機驗證與 CI 呼叫模式都經由這裡。
/// 規則全部跑完、不在第一個錯誤停下（FR-006）。
/// </summary>
public static class SkillFormatRules
{
    public static SkillValidationResult Validate(string path, string skillDirectory, SkillDocument document, ISkillFileSystem fileSystem)
    {
        var context = new RuleContext(document);

        var name = RequiredScalar(context, "name");
        if (name is not null && !FieldPatterns.IsValidName(name.Value))
        {
            context.Error(ErrorCodes.InvalidName, "name", name.Line,
                $"名稱「{name.Value}」只能用小寫英數和連字號（1–{FieldPatterns.NameMaxLength} 字元），不能以連字號開頭或結尾，也不能有連續連字號",
                "例如 pr-check");
        }

        var version = RequiredScalar(context, "version");
        if (version is not null && !FieldPatterns.IsValidVersion(version.Value))
        {
            context.Error(ErrorCodes.InvalidVersion, "version", version.Line,
                $"版本必須是「主版號.次版號.修訂號」，目前是「{version.Value}」",
                "例如 1.2.0、1.3.0-beta.1、1.2.0+build.1（不加 v，也不能有前導零）");
        }

        var description = RequiredScalar(context, "description");
        if (description is not null && !IsValidDescription(description.Value))
        {
            context.Error(ErrorCodes.InvalidDescription, "description", description.Line,
                $"說明不能是空白或含換行，長度 1–{FieldPatterns.DescriptionMaxLength} 字（目前 {FieldPatterns.CodePointLength(description.Value)} 字）",
                "用一行文字說明這個 Skill 做什麼");
        }

        var owner = RequiredScalar(context, "owner");
        if (owner is not null && !FieldPatterns.IsValidOwner(owner.Value))
        {
            var message = FieldPatterns.IsPersonalAccount(owner.Value)
                ? $"負責人必須是 GitHub 團隊，不接受個人帳號「{owner.Value}」"
                : $"負責人「{owner.Value}」格式不正確，必須是 GitHub 團隊";
            context.Error(ErrorCodes.InvalidOwner, "owner", owner.Line, message,
                "格式為 @<組織>/<團隊>，例如 @example-org/dev-team-a");
        }

        var targets = ReadTargets(context);
        var minCli = ReadMinCli(context, targets);
        var scripts = ReadScripts(context, skillDirectory, fileSystem);

        SkillMetadata? metadata = null;
        if (!context.HasErrors && name is not null && version is not null && description is not null && owner is not null && targets is not null)
        {
            metadata = new SkillMetadata(name.Value, version.Value, description.Value, owner.Value, targets, minCli, scripts);
        }

        return new SkillValidationResult(path, metadata, context.Issues);
    }

    private static bool IsValidDescription(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\n') || value.Contains('\r'))
        {
            return false;
        }

        return FieldPatterns.CodePointLength(value) <= FieldPatterns.DescriptionMaxLength;
    }

    private static Located<string>? RequiredScalar(RuleContext context, string key)
    {
        var node = context.Find(key);
        if (node is null || node.Scalar is null)
        {
            return null;
        }

        return new Located<string>(node.Scalar, node.Line);
    }

    private static IReadOnlyList<CliTarget>? ReadTargets(RuleContext context)
    {
        var node = context.Find("targets");
        if (node is null || node.Kind != FieldKind.Sequence)
        {
            return null;
        }

        var targets = new List<CliTarget>();
        var valid = true;
        for (var i = 0; i < node.Items.Count; i++)
        {
            var item = node.Items[i];
            if (!CliTargets.TryParse(item.Scalar, out var target))
            {
                valid = false;
                context.Error(ErrorCodes.InvalidTargets, $"targets[{i}]", item.Line,
                    $"「{item.Scalar}」不在支援清單內",
                    $"可以用的值：{string.Join("、", CliTargets.AllowedValues)}");
                continue;
            }

            if (!targets.Contains(target))
            {
                targets.Add(target);
            }
        }

        return valid ? targets : null;
    }

    private static IReadOnlyList<KeyValuePair<CliTarget, string>> ReadMinCli(RuleContext context, IReadOnlyList<CliTarget>? targets)
    {
        var node = context.Find("min_cli");
        var result = new List<KeyValuePair<CliTarget, string>>();
        if (node is null || node.Kind != FieldKind.Mapping)
        {
            return result;
        }

        foreach (var entry in node.Entries)
        {
            if (CliTargets.TryParse(entry.Key, out var target) && entry.Value.Scalar is { } value)
            {
                result.Add(new KeyValuePair<CliTarget, string>(target, value));
            }
        }

        return result;
    }

    private static IReadOnlyList<string> ReadScripts(RuleContext context, string skillDirectory, ISkillFileSystem fileSystem)
    {
        var node = context.Find("scripts");
        var result = new List<string>();
        if (node is null || node.Kind != FieldKind.Sequence)
        {
            return result;
        }

        for (var i = 0; i < node.Items.Count; i++)
        {
            var item = node.Items[i];
            if (item.Scalar is null)
            {
                continue;
            }

            var normalized = item.Scalar.Replace('\\', '/');
            var full = Path.GetFullPath(Path.Combine(skillDirectory, normalized));
            if (!fileSystem.FileExists(full))
            {
                context.Error(ErrorCodes.ScriptNotFile, $"scripts[{i}]", item.Line,
                    $"腳本「{normalized}」不存在", "確認檔案存在，且路徑指向檔案而不是資料夾");
                continue;
            }

            if (!result.Contains(normalized, StringComparer.Ordinal))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    private sealed record Located<T>(T Value, int Line);

    /// <summary>一次驗證的狀態：描述資訊的頂層鍵（第一次出現者）與累積的問題。</summary>
    private sealed class RuleContext(SkillDocument document)
    {
        private readonly List<ValidationIssue> _issues = [];

        public SkillDocument Document { get; } = document;

        public IReadOnlyList<ValidationIssue> Issues => _issues;

        public bool HasErrors => _issues.Any(i => i.Severity == Severity.Error);

        public FieldNode? Find(string key) => Document.Root.Entries.FirstOrDefault(e => e.Key == key)?.Value;

        public void Error(string code, string field, int line, string message, string suggestion) =>
            _issues.Add(new ValidationIssue(code, field, line, message, suggestion));
    }
}
