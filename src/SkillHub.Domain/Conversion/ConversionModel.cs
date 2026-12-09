using SkillHub.Domain.Model;

namespace SkillHub.Domain.Conversion;

/// <summary>一個附帶腳本。<see cref="RelativePath"/> 以 <c>/</c> 分隔、相對 Skill 資料夾；<see cref="Content"/> 原樣位元組。</summary>
public sealed record ScriptFile(string RelativePath, byte[] Content, int DeclaredLine);

/// <summary>
/// data-model §1：001 驗證通過後組成，轉換只看這個物件（Domain 不讀檔）。
/// <see cref="SourceText"/> 與 <see cref="Body"/> 已經過 <see cref="TextNormalizer"/>。
/// </summary>
public sealed record SkillSnapshot
{
    public SkillSnapshot(SkillMetadata metadata, SkillDocument document, string sourceText, IReadOnlyList<ScriptFile> scripts)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(scripts);
        Metadata = metadata;
        Document = document;
        SourceText = TextNormalizer.Normalize(sourceText);
        Body = TextNormalizer.Normalize(document.Body);
        Scripts = scripts;
    }

    public SkillMetadata Metadata { get; }

    public SkillDocument Document { get; }

    /// <summary>來源 SKILL.md 全文（正規化後）。</summary>
    public string SourceText { get; }

    /// <summary>指令內容（正規化後），第 1 行的行號＝<see cref="SkillDocument.BodyStartLine"/>。</summary>
    public string Body { get; }

    public IReadOnlyList<ScriptFile> Scripts { get; }

    public string Name => Metadata.Name;

    /// <summary>描述資訊最上層的鍵（含行號）。</summary>
    public FieldEntry? TopLevelKey(string key) =>
        Document.Root.Entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.Ordinal));
}

/// <summary>spec Key Entity「轉換輸出」的一個檔案；路徑以 <c>/</c> 分隔、相對輸出資料夾。</summary>
public sealed record OutputFile(string RelativePath, byte[] Content);

public enum ManagedUnitKind
{
    Directory,
    File,
}

/// <summary>contracts/output-formats.md §1：成功時整份替換的範圍。</summary>
public sealed record ManagedUnit(string RelativePath, ManagedUnitKind Kind);

/// <summary>一個 renderer 的結果。有錯誤時 <see cref="Files"/> 為空。</summary>
public sealed record RenderResult(
    IReadOnlyList<OutputFile> Files,
    IReadOnlyList<ManagedUnit> Units,
    IReadOnlyList<ValidationIssue> Errors,
    IReadOnlyList<ValidationIssue> Warnings)
{
    public static RenderResult Failed(IReadOnlyList<ValidationIssue> errors, IReadOnlyList<ValidationIssue> warnings) =>
        new([], [], errors, warnings);
}

/// <summary>data-model §2：每種輸出格式一個實作。</summary>
public interface ITargetRenderer
{
    RenderResult Render(SkillSnapshot skill);
}
