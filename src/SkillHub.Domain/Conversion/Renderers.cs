using System.Globalization;
using System.Text;
using SkillHub.Domain.Model;

namespace SkillHub.Domain.Conversion;

/// <summary>contracts/output-formats.md §1 的輸出路徑（相對輸出資料夾、<c>/</c> 分隔）。</summary>
public static class ConversionPaths
{
    public static string ClaudeSkillDirectory(string name) => $".claude/skills/{name}";

    public static string AgentSkillDirectory(string name) => $".agents/skills/{name}";

    public static string AgentsMdBlock(string name) => $".skillhub/agents-md/{name}.md";
}

internal static class RenderText
{
    /// <summary>UTF-8 無 BOM（research R7）。</summary>
    public static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string EnsureTrailingNewline(string text) => text.EndsWith('\n') ? text : text + "\n";

    /// <summary>附帶腳本放到 <paramref name="directory"/> 之下，位元組原樣；路徑重複只保留一份。</summary>
    public static IEnumerable<OutputFile> Scripts(string directory, SkillSnapshot skill) =>
        skill.Scripts
            .DistinctBy(s => s.RelativePath, StringComparer.Ordinal)
            .Select(s => new OutputFile($"{directory}/{s.RelativePath}", s.Content));

    public static IReadOnlyList<OutputFile> Sorted(IEnumerable<OutputFile> files) =>
        files.OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToList();

    public static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>contracts/output-formats.md §2：<c>SKILL.md</c>＝來源全文（只做正規化）＋附帶腳本（FR-003）。</summary>
public sealed class ClaudeRenderer : ITargetRenderer
{
    public RenderResult Render(SkillSnapshot skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var directory = ConversionPaths.ClaudeSkillDirectory(skill.Name);
        var files = RenderText.Scripts(directory, skill)
            .Prepend(new OutputFile($"{directory}/SKILL.md", RenderText.Utf8.GetBytes(skill.SourceText)));
        return new RenderResult(RenderText.Sorted(files), [new ManagedUnit(directory, ManagedUnitKind.Directory)], [], []);
    }
}

/// <summary>
/// contracts/output-formats.md §3a：Agent Skills 開放標準格式，Codex 原生 Skill 與 Antigravity Skill 共用同一份輸出（FR-004、FR-005）。
/// </summary>
/// <param name="warnAntigravityPreload">本次目標含 antigravity 時為 true：<c>SKILL.md</c> 超過 <see cref="AntigravityPreloadLimitBytes"/> 時警告 SH-W215。</param>
public sealed class AgentSkillRenderer(bool warnAntigravityPreload) : ITargetRenderer
{
    /// <summary>research R4：Antigravity 預先載入的本文上限。</summary>
    public const int AntigravityPreloadLimitBytes = 24_000;

    public RenderResult Render(SkillSnapshot skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var metadata = skill.Metadata;
        var text = new StringBuilder()
            .Append("---\n")
            .Append("name: ").Append(metadata.Name).Append('\n')
            .Append("description: ").Append(YamlScalar.DoubleQuoted(metadata.Description)).Append('\n')
            .Append("metadata:\n")
            .Append("  version: ").Append(YamlScalar.DoubleQuoted(metadata.Version)).Append('\n')
            .Append("  owner: ").Append(YamlScalar.DoubleQuoted(metadata.Owner)).Append('\n')
            .Append("---\n")
            .Append(RenderText.EnsureTrailingNewline(skill.Body))
            .ToString();
        var bytes = RenderText.Utf8.GetBytes(text);

        var warnings = new List<ValidationIssue>();
        if (warnAntigravityPreload && bytes.Length > AntigravityPreloadLimitBytes)
        {
            warnings.Add(new ValidationIssue(
                ErrorCodes.ConversionAntigravityPreloadLimit,
                ErrorCodes.FileField,
                0,
                $"antigravity：SKILL.md {RenderText.Count(bytes.Length)} 位元組，Antigravity 只預先載入前 {RenderText.Count(AntigravityPreloadLimitBytes)} 位元組",
                "縮短指令內容，或把細節移到附帶檔案並在指令內容中說明何時讀取"));
        }

        var directory = ConversionPaths.AgentSkillDirectory(skill.Name);
        var files = RenderText.Scripts(directory, skill).Prepend(new OutputFile($"{directory}/SKILL.md", bytes));
        return new RenderResult(RenderText.Sorted(files), [new ManagedUnit(directory, ManagedUnitKind.Directory)], [], warnings);
    }
}

/// <summary>contracts/output-formats.md §3b：Codex <c>AGENTS.md</c> 備援區塊（由 004 附加進使用者的 AGENTS.md）。</summary>
public sealed class AgentsMdBlockRenderer : ITargetRenderer
{
    /// <summary>research R3：Codex <c>project_doc_max_bytes</c> 預設值。</summary>
    public const int CodexProjectDocMaxBytes = 32_768;

    public RenderResult Render(SkillSnapshot skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var metadata = skill.Metadata;
        var text = new StringBuilder()
            .Append("<!-- skillhub:").Append(metadata.Name).Append(" -->\n")
            .Append("<!-- ").Append(metadata.Name).Append(' ').Append(metadata.Version).Append("｜由 SkillHub 產生，請勿手動修改 -->\n")
            .Append("## ").Append(metadata.Name).Append('\n')
            .Append('\n')
            .Append(metadata.Description).Append('\n')
            .Append('\n')
            .Append(RenderText.EnsureTrailingNewline(skill.Body))
            .Append("<!-- /skillhub:").Append(metadata.Name).Append(" -->\n")
            .ToString();
        var bytes = RenderText.Utf8.GetBytes(text);

        var warnings = new List<ValidationIssue>();
        if (skill.Scripts.Count > 0)
        {
            warnings.Add(new ValidationIssue(
                ErrorCodes.ConversionCodexScriptsNotInAgentsMd,
                "scripts",
                skill.TopLevelKey("scripts")?.KeyLine ?? 0,
                "codex：AGENTS.md 備援方式不會自動提供腳本，請改用原生 Skill 或由 004 安裝腳本",
                "優先使用原生 Skill"));
        }

        if (bytes.Length > CodexProjectDocMaxBytes)
        {
            warnings.Add(new ValidationIssue(
                ErrorCodes.ConversionAgentsMdTooLarge,
                ErrorCodes.FileField,
                0,
                $"codex：AGENTS.md 區塊 {RenderText.Count(bytes.Length)} 位元組，超過 Codex 預設讀取上限 {RenderText.Count(CodexProjectDocMaxBytes)} 位元組",
                "優先使用原生 Skill，或縮短指令內容"));
        }

        var path = ConversionPaths.AgentsMdBlock(skill.Name);
        return new RenderResult([new OutputFile(path, bytes)], [new ManagedUnit(path, ManagedUnitKind.File)], [], warnings);
    }
}
