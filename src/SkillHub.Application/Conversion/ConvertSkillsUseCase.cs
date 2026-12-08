using System.Globalization;
using SkillHub.Application.Conversion.Ports;
using SkillHub.Application.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Abstractions;
using SkillHub.Domain.Conversion;
using SkillHub.Domain.Model;
using SkillHub.Domain.Rules;

namespace SkillHub.Application.Conversion;

/// <summary>
/// 002 的唯一轉換入口（contracts/cli-convert.md 處理順序、research R6）。一般模式、CI 模式與 003 的 <see cref="ConvertInMemoryAsync"/> 共用同一套步驟。
/// </summary>
public sealed class ConvertSkillsUseCase(
    ISkillLocator locator,
    ISkillDocumentReader reader,
    ISkillFileSystem fileSystem,
    IScriptContentReader scriptReader,
    IConversionOutputWriter writer,
    IOutputPathGuard outputPathGuard)
{
    public async Task<ConversionReport> ExecuteAsync(ConversionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 步驟 2：輸出路徑檢查，失敗時整個請求不轉換
        if (outputPathGuard.Check(request.SourcePath, request.OutputDirectory) is { } rejected)
        {
            return new ConversionReport(request.OutputDirectory, [new SkillConversionResult(request.OutputDirectory, null, null, [], [rejected], [])]);
        }

        // 步驟 3：找出 Skill（與 001 validate 相同）
        var located = await locator.LocateAsync(request.SourcePath, cancellationToken).ConfigureAwait(false);
        var results = new List<SkillConversionResult>();
        if (located.Issue is not null)
        {
            results.Add(new SkillConversionResult(located.FailedPath ?? request.SourcePath, null, null, [], [located.Issue], []));
        }

        // 步驟 4：001 驗證
        var validator = new SkillValidator(reader, fileSystem);
        var validated = new List<Validated>();
        foreach (var source in located.Sources.OrderBy(s => s.Path, StringComparer.Ordinal))
        {
            var (result, read) = await validator.ValidateAsync(source, cancellationToken).ConfigureAwait(false);
            if (result.Passed && read.Document is not null)
            {
                validated.Add(new Validated(source, result, read));
            }
            else
            {
                results.Add(new SkillConversionResult(source.Path, null, null, [], result.Errors, result.Warnings));
            }
        }

        // 步驟 5：同名檢查——所有通過 001 的 Skill 之間，不受目標檢查與 --target 影響（FR-009）
        var duplicates = DuplicateNameIssues(validated, request.SourcePath);

        // 步驟 4（目標檢查）與步驟 6：每份 Skill 各自全有或全無
        foreach (var skill in validated)
        {
            duplicates.TryGetValue(skill.Source.Path, out var duplicateIssue);
            var prepared = await PrepareAsync(skill, request.Targets, duplicateIssue, cancellationToken).ConfigureAwait(false);
            if (prepared.Output is null)
            {
                results.Add(prepared.Result);
                continue;
            }

            var outcome = await writer.WriteAsync(request.OutputDirectory, prepared.Output.Units, prepared.Output.AllFiles, cancellationToken).ConfigureAwait(false);
            results.Add(outcome.Succeeded
                ? prepared.Result with { Targets = prepared.Output.Targets }
                : WithError(prepared.Result, new ValidationIssue(
                    ErrorCodes.ConversionWriteFailed,
                    ErrorCodes.FileField,
                    0,
                    "無法寫入輸出資料夾，這份 Skill 的輸出已還原",
                    "確認輸出資料夾可寫入後重新執行")));
        }

        return new ConversionReport(request.OutputDirectory, results.OrderBy(r => r.Path, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// data-model §3：給 003 的程式介面。不寫磁碟、不做輸出路徑與同名檢查（003 gate 已有 SH-E308）。
    /// codex 與 antigravity 的清單中 <c>.agents/skills/&lt;name&gt;/…</c> 是同一個 <see cref="OutputFile"/> 物件。
    /// </summary>
    public async Task<InMemoryConversion> ConvertInMemoryAsync(SkillSource source, IReadOnlyList<CliTarget>? targets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (result, read) = await new SkillValidator(reader, fileSystem).ValidateAsync(source, cancellationToken).ConfigureAwait(false);
        if (!result.Passed || read.Document is null)
        {
            return new InMemoryConversion(new SkillConversionResult(source.Path, null, null, [], result.Errors, result.Warnings), new Dictionary<CliTarget, IReadOnlyList<OutputFile>>());
        }

        var prepared = await PrepareAsync(new Validated(source, result, read), targets, null, cancellationToken).ConfigureAwait(false);
        return prepared.Output is null
            ? new InMemoryConversion(prepared.Result, new Dictionary<CliTarget, IReadOnlyList<OutputFile>>())
            : new InMemoryConversion(prepared.Result with { Targets = prepared.Output.Targets }, prepared.Output.FilesByCli);
    }

    private async Task<Prepared> PrepareAsync(Validated skill, IReadOnlyList<CliTarget>? requestedTargets, ValidationIssue? duplicateIssue, CancellationToken cancellationToken)
    {
        var metadata = skill.Result.Skill!;
        var document = skill.Read.Document!;
        var warnings = new List<ValidationIssue>(skill.Result.Warnings);
        var errors = new List<ValidationIssue>();
        var targets = (requestedTargets ?? metadata.Targets).Distinct().Order().ToList();

        // 目標檢查（SH-E210）
        var targetsLine = document.Root.Entries.FirstOrDefault(e => e.Key == "targets")?.KeyLine ?? 0;
        foreach (var unsupported in targets.Where(t => !metadata.Targets.Contains(t)))
        {
            errors.Add(new ValidationIssue(
                ErrorCodes.ConversionTargetUnsupported,
                "targets",
                targetsLine,
                $"這個 Skill 不支援 {unsupported.ToValue()}（支援：{string.Join("、", metadata.Targets.Order().Select(t => t.ToValue()))}）",
                $"在 targets 加入 {unsupported.ToValue()}，或不要指定 {unsupported.ToValue()}"));
        }

        var targetCheckPassed = errors.Count == 0;
        if (duplicateIssue is not null)
        {
            errors.Add(duplicateIssue);
        }

        var failedTargets = targetCheckPassed ? Targets(metadata, targets, _ => []) : [];
        if (errors.Count > 0)
        {
            return Fail();
        }

        // 讀腳本（SH-E216）
        var scripts = new List<ScriptFile>();
        foreach (var declared in DeclaredScripts(document))
        {
            try
            {
                var content = await scriptReader.ReadAsync(skill.Source, declared.RelativePath, cancellationToken).ConfigureAwait(false);
                scripts.Add(new ScriptFile(declared.RelativePath, content, declared.Line));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add(new ValidationIssue(
                    ErrorCodes.ConversionScriptUnreadable,
                    declared.Field,
                    declared.Line,
                    $"無法讀取腳本 {declared.RelativePath}",
                    "確認檔案存在且可讀取後重新執行"));
            }
        }

        if (errors.Count > 0)
        {
            return Fail();
        }

        // 依本次目標做語法檢查（contracts/cli-syntax.md、SH-E213）
        var snapshot = new SkillSnapshot(metadata, document, skill.Read.SourceText ?? string.Empty, scripts);
        foreach (var target in targets)
        {
            var (syntaxErrors, syntaxWarnings) = CliSyntaxScanner.Scan(snapshot, target);
            errors.AddRange(syntaxErrors);
            warnings.AddRange(syntaxWarnings);
        }

        if (targets.Contains(CliTarget.Codex) && SkillHubMarkerScanner.Scan(snapshot) is { } markerIssue)
        {
            errors.Add(markerIssue);
        }

        if (errors.Count > 0)
        {
            return Fail();
        }

        // 產生所有目標的檔案；Agent Skill 只產生一次，codex 與 antigravity 共用（FR-005）
        var filesByCli = new Dictionary<CliTarget, IReadOnlyList<OutputFile>>();
        var renders = new List<RenderResult>();
        RenderResult? agentSkill = null;
        foreach (var target in targets)
        {
            var parts = new List<RenderResult>();
            switch (target)
            {
                case CliTarget.Claude:
                    parts.Add(new ClaudeRenderer().Render(snapshot));
                    break;
                case CliTarget.Codex:
                    parts.Add(agentSkill ??= new AgentSkillRenderer(targets.Contains(CliTarget.Antigravity)).Render(snapshot));
                    parts.Add(new AgentsMdBlockRenderer().Render(snapshot));
                    break;
                case CliTarget.Antigravity:
                    parts.Add(agentSkill ??= new AgentSkillRenderer(warnAntigravityPreload: true).Render(snapshot));
                    break;
            }

            filesByCli[target] = parts.SelectMany(p => p.Files).OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToList();
            renders.AddRange(parts.Where(p => !renders.Contains(p)));
        }

        warnings.AddRange(renders.SelectMany(r => r.Warnings));
        errors.AddRange(renders.SelectMany(r => r.Errors));
        if (errors.Count > 0)
        {
            return Fail();
        }

        var units = renders.SelectMany(r => r.Units).DistinctBy(u => u.RelativePath, StringComparer.Ordinal).ToList();
        var allFiles = renders.SelectMany(r => r.Files).DistinctBy(f => f.RelativePath, StringComparer.Ordinal).OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToList();
        var output = new PreparedOutput(units, allFiles, filesByCli, Targets(metadata, targets, cli => filesByCli[cli].Select(f => f.RelativePath).ToList()));
        return new Prepared(new SkillConversionResult(skill.Source.Path, metadata.Name, metadata.Version, failedTargets, errors, warnings), output);

        Prepared Fail() => new(new SkillConversionResult(skill.Source.Path, metadata.Name, metadata.Version, failedTargets, errors, warnings), null);
    }

    private static IReadOnlyList<TargetOutput> Targets(SkillMetadata metadata, IReadOnlyList<CliTarget> targets, Func<CliTarget, IReadOnlyList<string>> files) =>
        targets
            .Select(t => new TargetOutput(t, metadata.MinCli.FirstOrDefault(m => m.Key == t).Value, files(t)))
            .ToList();

    private static SkillConversionResult WithError(SkillConversionResult result, ValidationIssue error) =>
        new(result.Path, result.Name, result.Version, result.Targets, result.Errors.Append(error), result.Warnings);

    /// <summary>scripts 清單：<c>\</c> 轉 <c>/</c>、去掉 <c>.</c> 段、重複只保留第一個（001 已驗證位置與存在）。</summary>
    private static IEnumerable<(string RelativePath, string Field, int Line)> DeclaredScripts(SkillDocument document)
    {
        var node = document.Root.Entries.FirstOrDefault(e => e.Key == "scripts")?.Value;
        if (node is not { Kind: FieldKind.Sequence })
        {
            yield break;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < node.Items.Count; i++)
        {
            var raw = node.Items[i].Scalar;
            if (raw is null)
            {
                continue;
            }

            var path = string.Join('/', ScriptPathRules.Normalize(raw).Split('/').Where(p => p.Length > 0 && p != "."));
            if (seen.Add(path))
            {
                yield return (path, $"scripts[{i.ToString(CultureInfo.InvariantCulture)}]", node.Items[i].Line);
            }
        }
    }

    /// <summary>同名的每一份都得到 SH-E211，訊息列出所有同名來源（相對於轉換的資料夾）。</summary>
    private static Dictionary<string, ValidationIssue> DuplicateNameIssues(IReadOnlyList<Validated> skills, string sourcePath)
    {
        var root = Path.GetFullPath(sourcePath);
        var issues = new Dictionary<string, ValidationIssue>(StringComparer.Ordinal);
        foreach (var group in skills.GroupBy(s => s.Result.Skill!.Name, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            var paths = string.Join("、", group.Select(s => Path.GetRelativePath(root, s.Source.Path).Replace(Path.DirectorySeparatorChar, '/')).Order(StringComparer.Ordinal));
            foreach (var skill in group)
            {
                var nameLine = skill.Read.Document!.Root.Entries.FirstOrDefault(e => e.Key == "name")?.Value.Line ?? 0;
                issues[skill.Source.Path] = new ValidationIssue(
                    ErrorCodes.ConversionDuplicateName,
                    "name",
                    nameLine,
                    $"名稱「{group.Key}」重複：{paths}",
                    "改用不同名稱");
            }
        }

        return issues;
    }

    private sealed record Validated(SkillSource Source, SkillValidationResult Result, DocumentReadResult Read);

    private sealed record PreparedOutput(
        IReadOnlyList<ManagedUnit> Units,
        IReadOnlyList<OutputFile> AllFiles,
        IReadOnlyDictionary<CliTarget, IReadOnlyList<OutputFile>> FilesByCli,
        IReadOnlyList<TargetOutput> Targets);

    private sealed record Prepared(SkillConversionResult Result, PreparedOutput? Output);
}
