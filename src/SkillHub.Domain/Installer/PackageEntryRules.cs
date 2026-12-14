using SkillHub.Domain.Model;

namespace SkillHub.Domain.Installer;

public enum PackageEntryKind
{
    File,
    Directory,
    SymbolicLink,
    Other,
}

/// <summary>zip 中的一個項目（名稱原樣，未正規化）。</summary>
public sealed record PackageEntry(string Name, PackageEntryKind Kind);

/// <summary>
/// research R7、contracts/config-and-network.md §4：套件項目的名稱、類型、範圍與上限。任一不符 → SH-E003（不完整內容）。
/// 大小上限由讀取端以實際讀到的位元組計算（不相信 zip 標頭）。
/// </summary>
public static class PackageEntryRules
{
    public const long MaxPackageSize = 32L * 1024 * 1024;
    public const int MaxEntries = 1000;
    public const long MaxFileSize = 8L * 1024 * 1024;
    public const long MaxTotalSize = 32L * 1024 * 1024;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>單一項目名稱是否合法；不合法時回傳原因。</summary>
    public static string? CheckName(string name)
    {
        if (name.Length == 0)
        {
            return "空白的項目名稱";
        }

        if (name.Contains('\\', StringComparison.Ordinal))
        {
            return "含反斜線";
        }

        if (name.StartsWith('/'))
        {
            return "絕對路徑";
        }

        if (name.Length >= 2 && name[1] == ':' && char.IsAsciiLetter(name[0]))
        {
            return "含磁碟代號";
        }

        var trimmed = name.EndsWith('/') ? name[..^1] : name;
        foreach (var segment in trimmed.Split('/'))
        {
            if (segment.Length == 0)
            {
                return "含空段";
            }

            if (segment is "." or "..")
            {
                return "含 . 或 ..";
            }

            if (segment.Any(c => char.IsControl(c) || c is '<' or '>' or ':' or '"' or '|' or '?' or '*'))
            {
                return "含控制字元或 Windows 不允許的字元";
            }

            if (segment.EndsWith('.') || segment.EndsWith(' '))
            {
                return "段尾為 . 或空白";
            }

            var stem = segment.Split('.')[0];
            if (ReservedNames.Contains(stem))
            {
                return "Windows 保留名稱";
            }
        }

        return null;
    }

    /// <summary>
    /// 檢查整份套件的項目清單（不含大小）。回傳 null 表示通過；否則為 SH-E003 的原因（含項目名稱）。
    /// </summary>
    public static string? Check(IReadOnlyList<PackageEntry> entries, CliTarget cli, string skillName)
    {
        if (entries.Count > MaxEntries)
        {
            return $"項目數超過上限 {MaxEntries}";
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var reason = CheckName(entry.Name);
            if (reason is not null)
            {
                return $"套件含不允許的項目「{Sanitize(entry.Name)}」（{reason}）";
            }

            switch (entry.Kind)
            {
                case PackageEntryKind.Directory:
                    continue;
                case PackageEntryKind.SymbolicLink:
                    return $"套件含不允許的項目「{entry.Name}」（符號連結）";
                case PackageEntryKind.Other:
                    return $"套件含不允許的項目「{entry.Name}」（不是一般檔案）";
            }

            if (!ManagedScope.IsInScope(cli, skillName, entry.Name))
            {
                return $"套件含不允許的項目「{entry.Name}」（不在 {cli.ToValue()} 的範圍內）";
            }

            if (!seen.Add(entry.Name))
            {
                return $"套件含重複的項目「{entry.Name}」（不分大小寫）";
            }
        }

        var files = entries.Where(e => e.Kind == PackageEntryKind.File).Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        if (!files.Contains(ManagedScope.SkillManifest(cli, skillName)))
        {
            return $"套件缺少 {ManagedScope.SkillManifest(cli, skillName)}";
        }

        if (cli == CliTarget.Codex && !files.Contains(ManagedScope.AgentsMdBlockPath(skillName)))
        {
            return $"套件缺少 {ManagedScope.AgentsMdBlockPath(skillName)}";
        }

        return null;
    }

    private static string Sanitize(string name) => new(name.Select(c => char.IsControl(c) ? '?' : c).ToArray());
}
