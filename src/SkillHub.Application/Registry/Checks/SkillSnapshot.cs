using SkillHub.Application.Ports;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Rules;

namespace SkillHub.Application.Registry.Checks;

/// <summary>描述資訊中的一個純量值與它的行號（format 失敗時仍可能讀得到）。</summary>
public sealed record FieldValue(string Value, int Line);

/// <summary>
/// 一個 Skill 在某個 commit 的完整內容：所有檔案位元組、可解碼的文字、001 讀檔與驗證結果。
/// 檔案路徑相對 repo 根目錄、<c>/</c> 分隔、序數排序；巢狀在底下的其他 Skill 資料夾不算在內。
/// </summary>
public sealed class SkillSnapshot
{
    public required string SkillDirectory { get; init; }

    public string SkillFile => SkillDirectory + "/" + ChangedSkill.SkillFileName;

    public required IReadOnlyDictionary<string, byte[]> Files { get; init; }

    /// <summary>通過 encoding 檢查的檔案（UTF-8 文字，已去 BOM）。</summary>
    public required IReadOnlyDictionary<string, string> Texts { get; init; }

    public required DocumentReadResult Read { get; init; }

    public required SkillValidationResult Validation { get; init; }

    public FieldValue? Name => Scalar("name", FieldPatterns.IsValidName);

    public FieldValue? Owner => Scalar("owner", FieldPatterns.IsValidOwner);

    public FieldValue? Version => Scalar("version", FieldPatterns.IsValidVersion);

    private FieldValue? Scalar(string key, Func<string, bool> isValid)
    {
        var root = Read.Document?.Root;
        if (root is not { Kind: FieldKind.Mapping })
        {
            return null;
        }

        var entry = root.Entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.Ordinal));
        return entry?.Value is { Kind: FieldKind.Scalar, Scalar: { } value } node && isValid(value)
            ? new FieldValue(value, node.Line)
            : null;
    }

    /// <summary>從檔案清單建立快照：每個檔案做編碼判定，SKILL.md 以 001 讀取器與規則驗證（FileSystem 模式，腳本存在與否以快照判斷）。</summary>
    public static SkillSnapshot Create(
        string skillDirectory,
        IReadOnlyDictionary<string, byte[]> files,
        ISkillDocumentReader reader,
        SnapshotFileSystem fileSystem)
    {
        var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, bytes) in files)
        {
            if (TextEncodingRules.TryDecode(bytes) is { } text)
            {
                texts[path] = text;
            }
        }

        var skillFile = skillDirectory + "/" + ChangedSkill.SkillFileName;
        var read = files.TryGetValue(skillFile, out var content) ? reader.Read(content) : reader.Read([]);
        var validation = SkillValidator.Evaluate(
            fileSystem.ToFullPath(skillFile), fileSystem.ToFullPath(skillDirectory), read, fileSystem, ScriptCheckMode.FileSystem);

        return new SkillSnapshot
        {
            SkillDirectory = skillDirectory,
            Files = files,
            Texts = texts,
            Read = read,
            Validation = validation,
        };
    }
}
