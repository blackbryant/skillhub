using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Model;

namespace SkillHub.Domain.Rules;

/// <summary>
/// ★ 唯一的 Skill 格式規則（FR-008）。本機驗證與 CI 呼叫模式都經由這裡。
/// 規則全部跑完、不在第一個錯誤停下，並在同一輪檢查指令內容（FR-006、QA analyze F2）。
/// 訊息與建議依 contracts/error-codes.md。
/// </summary>
public static class SkillFormatRules
{
    public static IReadOnlyList<string> KnownKeys { get; } = ["name", "version", "description", "owner", "targets", "min_cli", "scripts"];

    private static readonly Dictionary<string, string> RequiredLabels = new(StringComparer.Ordinal)
    {
        ["name"] = "名稱",
        ["version"] = "版本",
        ["description"] = "說明",
        ["owner"] = "負責人",
        ["targets"] = "支援的 AI CLI",
    };

    private static readonly Dictionary<string, string> RequiredExamples = new(StringComparer.Ordinal)
    {
        ["name"] = "name: pr-check",
        ["version"] = "version: 1.0.0",
        ["description"] = "description: 一行說明",
        ["owner"] = "owner: @<組織>/<團隊>",
        ["targets"] = "targets: [claude, codex, antigravity]",
    };

    /// <param name="fileSystem"><see cref="ScriptCheckMode.FileSystem"/> 時必填；線上驗證（<see cref="ScriptCheckMode.SyntaxOnly"/>）不使用。</param>
    /// <param name="mode">腳本檢查方式（006 research R2）：預設照 F01 檢查檔案系統。</param>
    public static SkillValidationResult Validate(
        string path,
        string skillDirectory,
        SkillDocument document,
        ISkillFileSystem? fileSystem,
        ScriptCheckMode mode = ScriptCheckMode.FileSystem)
    {
        if (mode == ScriptCheckMode.FileSystem)
        {
            ArgumentNullException.ThrowIfNull(fileSystem);
        }

        var context = new RuleContext(document);

        var name = RequiredScalar(context, "name");
        if (name is not null && !FieldPatterns.IsValidName(name.Value))
        {
            context.Add(ErrorCodes.InvalidName, "name", name.Line,
                $"名稱「{name.Value}」只能用小寫英數和連字號（1–{FieldPatterns.NameMaxLength} 字元），不能以連字號開頭或結尾，也不能有連續連字號",
                "例如 pr-check");
        }

        var version = RequiredScalar(context, "version");
        if (version is not null && !FieldPatterns.IsValidVersion(version.Value))
        {
            context.Add(ErrorCodes.InvalidVersion, "version", version.Line,
                $"版本必須是「主版號.次版號.修訂號」，目前是「{version.Value}」",
                "例如 1.2.0、1.3.0-beta.1、1.2.0+build.1（不加 v，也不能有前導零）");
        }

        var description = RequiredScalar(context, "description");
        if (description is not null && !IsValidDescription(description.Value))
        {
            context.Add(ErrorCodes.InvalidDescription, "description", description.Line,
                $"說明不能是空白或含換行，長度 1–{FieldPatterns.DescriptionMaxLength} 字（目前 {FieldPatterns.CodePointLength(description.Value)} 字）",
                "用一行文字說明這個 Skill 做什麼");
        }

        var owner = RequiredScalar(context, "owner");
        if (owner is not null && !FieldPatterns.IsValidOwner(owner.Value))
        {
            var message = FieldPatterns.IsPersonalAccount(owner.Value)
                ? $"負責人必須是 GitHub 團隊，不接受個人帳號「{owner.Value}」"
                : $"負責人「{owner.Value}」格式不正確，必須是 GitHub 團隊";
            context.Add(ErrorCodes.InvalidOwner, "owner", owner.Line, message,
                "格式為 @<組織>/<團隊>，例如 @example-org/dev-team-a");
        }

        var targets = ReadTargets(context, out var declaredTargets);
        var minCli = ReadMinCli(context, declaredTargets);
        var scripts = ReadScripts(context, skillDirectory, fileSystem, mode);
        ReportUnknownKeys(context);

        if (BodyRules.Check(document.Body, document.BodyStartLine) is { } bodyIssue)
        {
            context.Add(bodyIssue);
        }

        SkillMetadata? metadata = null;
        if (!context.HasErrors && name is not null && version is not null && description is not null && owner is not null && targets is not null)
        {
            metadata = new SkillMetadata(name.Value, version.Value, description.Value, owner.Value, targets, minCli, scripts);
        }

        return new SkillValidationResult(path, metadata, context.Issues);
    }

    private static bool IsValidDescription(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && !value.Contains('\n')
        && !value.Contains('\r')
        && FieldPatterns.CodePointLength(value) <= FieldPatterns.DescriptionMaxLength;

    /// <summary>必填純量：不存在或 null → SH-E110；不是純量 → SH-E120。</summary>
    private static Located<string>? RequiredScalar(RuleContext context, string key)
    {
        var node = context.Find(key);
        if (IsMissing(node))
        {
            ReportMissing(context, key);
            return null;
        }

        if (node!.Kind != FieldKind.Scalar)
        {
            ReportType(context, key, node, "必須是單一的文字值");
            return null;
        }

        return new Located<string>(node.Scalar!, node.Line);
    }

    private static bool IsMissing(FieldNode? node) => node is null || (node.Kind == FieldKind.Scalar && node.Scalar is null);

    private static void ReportMissing(RuleContext context, string key) =>
        context.Add(ErrorCodes.RequiredMissing, key, context.Document.FrontmatterStartLine,
            $"缺少必填欄位「{RequiredLabels[key]}」（{key}）",
            $"加上 {RequiredExamples[key]}");

    private static void ReportType(RuleContext context, string field, FieldNode node, string expectation) =>
        context.Add(ErrorCodes.InvalidType, field, node.Line,
            $"「{field}」{expectation}",
            field.StartsWith("targets", StringComparison.Ordinal) ? "例如 targets: [claude, antigravity]"
            : field.StartsWith("min_cli", StringComparison.Ordinal) ? "例如 min_cli: { claude: \"2.0\" }"
            : field.StartsWith("scripts", StringComparison.Ordinal) ? "例如 scripts: [scripts/check.ps1]"
            : $"例如 {RequiredExamples.GetValueOrDefault(field, field + ": 值")}");

    private static IReadOnlyList<CliTarget>? ReadTargets(RuleContext context, out HashSet<CliTarget> declared)
    {
        declared = [];
        var node = context.Find("targets");
        if (IsMissing(node))
        {
            ReportMissing(context, "targets");
            return null;
        }

        if (node!.Kind != FieldKind.Sequence)
        {
            ReportType(context, "targets", node, "必須是清單");
            return null;
        }

        var allowed = string.Join("、", CliTargets.AllowedValues);
        if (node.Items.Count == 0)
        {
            context.Add(ErrorCodes.InvalidTargets, "targets", node.Line, "支援的 AI CLI 清單是空的，至少要有一個", $"可以用的值：{allowed}");
            return null;
        }

        var targets = new List<CliTarget>();
        var valid = true;
        for (var i = 0; i < node.Items.Count; i++)
        {
            var item = node.Items[i];
            var field = $"targets[{i}]";
            if (item.Kind != FieldKind.Scalar)
            {
                valid = false;
                ReportType(context, field, item, "必須是文字值");
                continue;
            }

            if (!CliTargets.TryParse(item.Scalar, out var target))
            {
                valid = false;
                context.Add(ErrorCodes.InvalidTargets, field, item.Line, $"「{item.Scalar ?? "（空值）"}」不在支援清單內", $"可以用的值：{allowed}");
                continue;
            }

            if (!declared.Add(target))
            {
                context.Add(ErrorCodes.DuplicateTarget, field, item.Line, $"支援清單中「{item.Scalar}」重複，已自動去除重複", $"移除重複的 {item.Scalar}");
                continue;
            }

            targets.Add(target);
        }

        return valid ? targets : null;
    }

    private static IReadOnlyList<KeyValuePair<CliTarget, string>> ReadMinCli(RuleContext context, HashSet<CliTarget> declared)
    {
        var result = new List<KeyValuePair<CliTarget, string>>();
        var node = context.Find("min_cli");
        if (IsMissing(node))
        {
            return result;
        }

        if (node!.Kind != FieldKind.Mapping)
        {
            ReportType(context, "min_cli", node, "必須是「CLI: 版本」的對應表");
            return result;
        }

        foreach (var entry in node.Entries)
        {
            var field = $"min_cli.{entry.Key}";
            var keyValid = CliTargets.TryParse(entry.Key, out var target) && declared.Contains(target);
            if (!keyValid)
            {
                context.Add(ErrorCodes.MinCliUndeclared, field, entry.KeyLine,
                    $"min_cli 的「{entry.Key}」沒有在 targets 宣告",
                    $"從 min_cli 移除 {entry.Key}，或把它加入 targets（可用的值：{string.Join("、", CliTargets.AllowedValues)}）");
            }

            if (entry.Value.Kind != FieldKind.Scalar)
            {
                ReportType(context, field, entry.Value, "必須是版本文字");
                continue;
            }

            var version = entry.Value.Scalar;
            if (string.IsNullOrEmpty(version) || !FieldPatterns.IsValidMinCliVersion(version))
            {
                context.Add(ErrorCodes.InvalidMinCliVersion, field, entry.Value.Line,
                    $"最低版本格式不正確：「{version ?? ""}」",
                    "格式為「主版號.次版號」或「主版號.次版號.修訂號」，例如 2.0 或 0.40.1");
                continue;
            }

            if (keyValid)
            {
                result.Add(new KeyValuePair<CliTarget, string>(target, version));
            }
        }

        return result;
    }

    private static IReadOnlyList<string> ReadScripts(RuleContext context, string skillDirectory, ISkillFileSystem? fileSystem, ScriptCheckMode mode)
    {
        var result = new List<string>();
        var node = context.Find("scripts");
        if (IsMissing(node))
        {
            return result;
        }

        if (node!.Kind != FieldKind.Sequence)
        {
            ReportType(context, "scripts", node, "必須是清單");
            return result;
        }

        const string Suggestion = "把腳本放進 Skill 資料夾，並用相對路徑，例如 scripts/check.ps1";
        var skillRoot = mode == ScriptCheckMode.FileSystem
            ? (fileSystem!.TryResolveRealPath(skillDirectory, out var resolvedRoot) ? resolvedRoot : Path.GetFullPath(skillDirectory))
            : "";
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < node.Items.Count; i++)
        {
            var item = node.Items[i];
            var field = $"scripts[{i}]";
            if (item.Kind != FieldKind.Scalar)
            {
                ReportType(context, field, item, "必須是文字路徑");
                continue;
            }

            var raw = item.Scalar ?? "";
            if (!ScriptPathRules.IsSyntaxValid(raw, out var reason))
            {
                context.Add(ErrorCodes.InvalidScriptPath, field, item.Line, reason, Suggestion);
                continue;
            }

            var normalized = ScriptPathRules.Normalize(raw);
            if (!seen.Add(normalized))
            {
                context.Add(ErrorCodes.DuplicateScript, field, item.Line, $"腳本「{normalized}」重複", $"移除重複的 {normalized}");
                continue;
            }

            if (mode == ScriptCheckMode.SyntaxOnly)
            {
                // FR-007：沒有 Skill 資料夾，存在與否、檔案或資料夾、符號連結指向都無法確認 → 警告，不判定失敗
                context.Add(ErrorCodes.ScriptUnverifiedOnline, field, item.Line,
                    $"線上驗證無法確認腳本檔案「{normalized}」是否存在、是不是檔案，以及符號連結指向哪裡",
                    "在 Skill 資料夾中執行 skillhub validate 確認腳本檔案");
                result.Add(normalized);
                continue;
            }

            var full = Path.GetFullPath(Path.Combine(skillDirectory, normalized));
            if (!fileSystem!.TryResolveRealPath(full, out var real))
            {
                context.Add(ErrorCodes.ScriptNotFile, field, item.Line, $"腳本「{normalized}」不存在", "確認檔案存在，且路徑指向檔案而不是資料夾");
                continue;
            }

            if (!PathContainment.IsUnder(real, skillRoot))
            {
                context.Add(ErrorCodes.InvalidScriptPath, field, item.Line, $"腳本「{normalized}」解析符號連結後指向 Skill 資料夾以外", Suggestion);
                continue;
            }

            if (fileSystem.DirectoryExists(real))
            {
                context.Add(ErrorCodes.ScriptNotFile, field, item.Line, $"腳本「{normalized}」是資料夾，不是檔案", "確認檔案存在，且路徑指向檔案而不是資料夾");
                continue;
            }

            result.Add(normalized);
        }

        return result;
    }

    private static void ReportUnknownKeys(RuleContext context)
    {
        foreach (var entry in context.Document.Root.Entries)
        {
            if (!KnownKeys.Contains(entry.Key, StringComparer.Ordinal))
            {
                context.Add(ErrorCodes.UnknownField, entry.Key, entry.KeyLine,
                    $"不在格式定義內的欄位「{entry.Key}」",
                    $"確認拼字；可用的鍵：{string.Join("、", KnownKeys)}");
            }
        }
    }

    private sealed record Located<T>(T Value, int Line);

    /// <summary>一次驗證的狀態：描述資訊頂層鍵與累積的問題。</summary>
    private sealed class RuleContext(SkillDocument document)
    {
        private readonly List<ValidationIssue> _issues = [];

        public SkillDocument Document { get; } = document;

        public IReadOnlyList<ValidationIssue> Issues => _issues;

        public bool HasErrors => _issues.Any(i => i.Severity == Severity.Error);

        public FieldNode? Find(string key) => Document.Root.Entries.FirstOrDefault(e => e.Key == key)?.Value;

        public void Add(string code, string field, int line, string message, string suggestion) =>
            _issues.Add(new ValidationIssue(code, field, line, message, suggestion));

        public void Add(ValidationIssue issue) => _issues.Add(issue);
    }
}
