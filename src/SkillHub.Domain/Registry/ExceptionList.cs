using SkillHub.Domain.Model;

namespace SkillHub.Domain.Registry;

/// <summary>YAML 解析後的原始項目（解析在 Infrastructure，Domain 不可參考 YamlDotNet）。值不是純量或缺少時為 null。</summary>
public sealed record RawExceptionEntry(int SourceLine, string? File, string? Line, string? Reason, IReadOnlyList<string> UnknownKeys);

/// <summary>一筆已驗證的例外（contracts/registry-files.md §1）。<see cref="File"/> 相對 Skill 資料夾、<c>/</c> 分隔。</summary>
public sealed record ExceptionEntry(string File, string Line, string Reason, int SourceLine);

/// <summary>危險指令例外清單。任何一筆格式錯誤 → 整份不生效（SH-E303）。</summary>
public sealed class ExceptionList
{
    private ExceptionList(IReadOnlyList<ExceptionEntry> entries) => Entries = entries;

    public IReadOnlyList<ExceptionEntry> Entries { get; }

    public static ExceptionList Empty { get; } = new([]);

    /// <param name="exceptionsFile">例外清單相對 repo 根目錄的路徑（錯誤位置）。</param>
    public static (ExceptionList? List, IReadOnlyList<GateIssue> Errors) Create(IReadOnlyList<RawExceptionEntry> raw, string exceptionsFile)
    {
        var errors = new List<GateIssue>();
        var entries = new List<ExceptionEntry>();
        var seen = new HashSet<(string, string)>();

        foreach (var item in raw)
        {
            GateIssue Error(string message) => Invalid(exceptionsFile, item.SourceLine, message);

            if (item.UnknownKeys.Count > 0)
            {
                errors.Add(Error($"例外清單第 {item.SourceLine} 行有不允許的鍵：{string.Join("、", item.UnknownKeys)}"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(item.File))
            {
                errors.Add(Error($"例外清單第 {item.SourceLine} 行格式錯誤：缺少 file"));
                continue;
            }

            if (item.Line is null)
            {
                errors.Add(Error($"例外清單第 {item.SourceLine} 行格式錯誤：缺少 line"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(item.Reason))
            {
                errors.Add(Error($"例外清單第 {item.SourceLine} 行格式錯誤：缺少 reason 或 reason 是空白"));
                continue;
            }

            var file = item.File.Replace('\\', '/');
            if (file.StartsWith('/') || (file.Length >= 2 && file[1] == ':') || file.Split('/').Contains(".."))
            {
                errors.Add(Error($"例外清單第 {item.SourceLine} 行格式錯誤：file 必須是 Skill 資料夾內的相對路徑，不可是絕對路徑或含 .."));
                continue;
            }

            if (!seen.Add((file, item.Line)))
            {
                errors.Add(Error($"例外清單第 {item.SourceLine} 行與前面的項目重複"));
                continue;
            }

            entries.Add(new ExceptionEntry(file, item.Line, item.Reason, item.SourceLine));
        }

        return errors.Count > 0 ? (null, errors) : (new ExceptionList(entries), []);
    }

    public static GateIssue Invalid(string exceptionsFile, int line, string message) =>
        new(ErrorCodes.InvalidExceptionList, exceptionsFile, line, message, "依發佈指南的格式修正；格式錯誤時整份例外清單不生效，所有命中都當作未登記");
}
