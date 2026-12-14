using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Installer.Lock;

/// <summary>
/// 讀取結果。<see cref="Error"/> 不為 null → SH-E015。<see cref="IsNewerMinor"/>：<c>1.x</c>（x &gt; 0）以寬鬆讀取，只允許唯讀指令（QA F3）。
/// </summary>
public sealed record LockReadResult(LockFile? Lock, string? Error, bool IsNewerMinor)
{
    public bool IsValid => Error is null;
}

/// <summary>
/// contracts/lock-file.md「讀取時的檢查」：<c>1.0</c> 依 schema 嚴格讀取（任何層級的未知欄位 → SH-E015）；
/// <c>1.x</c>（x &gt; 0）忽略未知欄位、已知欄位照常檢查；主版號不是 1 → SH-E015。排序錯亂不算損毀。
/// </summary>
public static class LockFileReader
{
    private static readonly Regex InstalledAtPattern = new(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(Z|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly string[] RootKeys = ["lockVersion", "createdDirectories", "agentsMd", "skills"];
    private static readonly string[] SkillKeys = ["name", "installations"];
    private static readonly string[] InstallationKeys = ["cli", "mode", "version", "registry", "packageSha256", "minCli", "installedAt", "files", "agentsMdBlock"];
    private static readonly string[] FileKeys = ["path", "sha256"];
    private static readonly string[] BlockKeys = ["sha256", "separatorAdded"];
    private static readonly string[] AgentsMdKeys = ["createdBySkillHub"];

    public static LockReadResult Read(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        JsonDocument document;
        try
        {
            var text = new UTF8Encoding(false, true).GetString(content);
            document = JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            var line = (ex.LineNumber ?? 0) + 1;
            return new LockReadResult(null, $"skillhub.lock.json 第 {line} 行無法解析", false);
        }
        catch (DecoderFallbackException)
        {
            return new LockReadResult(null, "skillhub.lock.json 不是 UTF-8", false);
        }

        using (document)
        {
            try
            {
                var root = document.RootElement;
                Require(root.ValueKind == JsonValueKind.Object, "根節點必須是物件");
                Require(root.TryGetProperty("lockVersion", out var versionElement) && versionElement.ValueKind == JsonValueKind.String, "lockVersion 缺少或型別錯誤");
                var version = versionElement.GetString()!;
                var parts = version.Split('.');
                Require(parts.Length == 2 && parts[0] == "1" && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _), $"lockVersion {version} 不支援");
                var newerMinor = version != LockFile.CurrentVersion;
                var reader = new Reader(strict: !newerMinor);
                var lockFile = reader.ReadRoot(root, version);
                CheckInvariants(lockFile);
                return new LockReadResult(lockFile, null, newerMinor);
            }
            catch (LockFormatException ex)
            {
                return new LockReadResult(null, "skillhub.lock.json 不符合格式：" + ex.Message, false);
            }
        }
    }

    /// <summary>contracts/lock-file.md 第 2 點：相對、<c>/</c> 分隔、無 <c>..</c>、無空段、不在 <c>.git/</c> 下。</summary>
    public static bool IsValidRelativePath(string path)
    {
        if (path.Length == 0 || path.StartsWith('/') || path.Contains('\\', StringComparison.Ordinal) || path.Contains(':', StringComparison.Ordinal))
        {
            return false;
        }

        var segments = path.Split('/');
        if (segments.Any(s => s.Length == 0 || s is "." or ".."))
        {
            return false;
        }

        return !string.Equals(segments[0], ".git", StringComparison.OrdinalIgnoreCase);
    }

    private static void CheckInvariants(LockFile lockFile)
    {
        // 3. 同一路徑只能屬於一個 Skill
        var owner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var skill in lockFile.Skills)
        {
            foreach (var path in skill.Installations.SelectMany(i => i.Files).Select(f => f.Path).Distinct(StringComparer.Ordinal))
            {
                Require(!owner.TryGetValue(path, out var other) || other == skill.Name, $"{path} 同時屬於 {other} 與 {skill.Name}");
                owner[path] = skill.Name;
            }

            // 1. codex（原生）與 antigravity 同版本、檔案相同（FR-005a）
            var codex = skill.Find(CliTarget.Codex);
            var antigravity = skill.Find(CliTarget.Antigravity);
            if (codex is { Mode: InstallMode.Native } && antigravity is not null)
            {
                Require(codex.Version.CompareTo(antigravity.Version) == 0, $"{skill.Name} 的 codex 與 antigravity 版本不同");
                var a = codex.Files.Select(f => (f.Path, f.Sha256)).Order().ToList();
                var b = antigravity.Files.Select(f => (f.Path, f.Sha256)).Order().ToList();
                Require(a.SequenceEqual(b), $"{skill.Name} 的 codex 與 antigravity 檔案不同");
            }

            // 原生方式的檔案必須在該 CLI 的 Skill 資料夾內（移除時只會刪除這個範圍的檔案）
            foreach (var installation in skill.Installations.Where(i => i.Mode == InstallMode.Native))
            {
                var folder = ManagedScope.SkillFolder(installation.Cli, skill.Name);
                Require(installation.Files.All(f => f.Path.StartsWith(folder, StringComparison.Ordinal)), $"{skill.Name} 的 {installation.Cli.ToValue()} 檔案不在 {folder} 之下");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new LockFormatException(message);
        }
    }

    private sealed class LockFormatException(string message) : Exception(message);

    private sealed class Reader(bool strict)
    {
        public LockFile ReadRoot(JsonElement root, string version)
        {
            Keys(root, RootKeys, "根節點");
            var directories = Array(root, "createdDirectories", "根節點").Select(d =>
            {
                Require(d.ValueKind == JsonValueKind.String && IsValidRelativePath(d.GetString()!), "createdDirectories 含不合法的路徑");
                return d.GetString()!;
            }).ToList();
            Require(directories.Distinct(StringComparer.Ordinal).Count() == directories.Count, "createdDirectories 重複");

            AgentsMdState? agentsMd = null;
            if (root.TryGetProperty("agentsMd", out var am))
            {
                Require(am.ValueKind == JsonValueKind.Object, "agentsMd 型別錯誤");
                Keys(am, AgentsMdKeys, "agentsMd");
                agentsMd = new AgentsMdState(Bool(am, "createdBySkillHub", "agentsMd"));
            }

            var skills = Array(root, "skills", "根節點").Select((s, i) => ReadSkill(s, $"skills[{i}]")).ToList();
            Require(skills.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count() == skills.Count, "skills 名稱重複");
            return new LockFile(version, directories.Order(StringComparer.Ordinal).ToList(), agentsMd, skills.OrderBy(s => s.Name, StringComparer.Ordinal).ToList());
        }

        private LockedSkill ReadSkill(JsonElement e, string at)
        {
            Require(e.ValueKind == JsonValueKind.Object, $"{at} 必須是物件");
            Keys(e, SkillKeys, at);
            var name = String(e, "name", at);
            Require(FieldPatterns.IsValidName(name), $"{at}.name 格式不正確");
            var installations = Array(e, "installations", at).Select((x, i) => ReadInstallation(x, $"{at}.installations[{i}]")).ToList();
            Require(installations.Count is >= 1 and <= 3, $"{at}.installations 數量不正確");
            Require(installations.Select(i => i.Cli).Distinct().Count() == installations.Count, $"{at}.installations 的 cli 重複");
            return new LockedSkill(name, installations.OrderBy(i => i.Cli).ToList());
        }

        private Installation ReadInstallation(JsonElement e, string at)
        {
            Require(e.ValueKind == JsonValueKind.Object, $"{at} 必須是物件");
            Keys(e, InstallationKeys, at);
            Require(CliTargets.TryParse(String(e, "cli", at), out var cli), $"{at}.cli 不正確");
            Require(InstallModes.TryParse(String(e, "mode", at), out var mode), $"{at}.mode 不正確");
            var versionText = String(e, "version", at);
            var version = SemVersion.TryParse(versionText);
            Require(version is not null && !version.HasBuild, $"{at}.version 不正確");
            var registry = String(e, "registry", at);
            Require(registry.StartsWith("https://", StringComparison.Ordinal), $"{at}.registry 必須是 https");
            var packageSha = String(e, "packageSha256", at);
            Require(Sha256Hex.IsValid(packageSha), $"{at}.packageSha256 不正確");
            Require(e.TryGetProperty("minCli", out var minCliElement) && minCliElement.ValueKind is JsonValueKind.String or JsonValueKind.Null, $"{at}.minCli 缺少或型別錯誤");
            var minCli = minCliElement.ValueKind == JsonValueKind.String ? minCliElement.GetString() : null;
            var installedAt = String(e, "installedAt", at);
            Require(InstalledAtPattern.IsMatch(installedAt), $"{at}.installedAt 格式不正確");
            var files = Array(e, "files", at).Select((f, i) => ReadFile(f, $"{at}.files[{i}]")).ToList();
            Require(files.Select(f => f.Path).Distinct(StringComparer.Ordinal).Count() == files.Count, $"{at}.files 路徑重複");

            AgentsMdBlockRecord? block = null;
            if (e.TryGetProperty("agentsMdBlock", out var b))
            {
                Require(b.ValueKind == JsonValueKind.Object, $"{at}.agentsMdBlock 型別錯誤");
                Keys(b, BlockKeys, at + ".agentsMdBlock");
                var sha = String(b, "sha256", at + ".agentsMdBlock");
                Require(Sha256Hex.IsValid(sha), $"{at}.agentsMdBlock.sha256 不正確");
                block = new AgentsMdBlockRecord(sha, Bool(b, "separatorAdded", at + ".agentsMdBlock"));
            }

            if (mode == InstallMode.AgentsMd)
            {
                Require(cli == CliTarget.Codex, $"{at}：只有 codex 可以用 agents-md");
                Require(files.Count == 0 && block is not null, $"{at}：agents-md 方式必須有 agentsMdBlock 且 files 為空");
            }
            else
            {
                Require(files.Count > 0 && block is null, $"{at}：native 方式必須有 files 且沒有 agentsMdBlock");
            }

            return new Installation(cli, mode, version!, registry, packageSha, minCli, installedAt, files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList(), block);
        }

        private InstalledFile ReadFile(JsonElement e, string at)
        {
            Require(e.ValueKind == JsonValueKind.Object, $"{at} 必須是物件");
            Keys(e, FileKeys, at);
            var path = String(e, "path", at);
            Require(IsValidRelativePath(path), $"{at}.path「{path}」不合法");
            var sha = String(e, "sha256", at);
            Require(Sha256Hex.IsValid(sha), $"{at}.sha256 不正確");
            return new InstalledFile(path, sha);
        }

        private void Keys(JsonElement e, string[] known, string at)
        {
            if (!strict)
            {
                return;
            }

            foreach (var p in e.EnumerateObject())
            {
                Require(known.Contains(p.Name, StringComparer.Ordinal), $"{at} 有不認識的欄位「{p.Name}」");
            }
        }

        private static string String(JsonElement e, string name, string at)
        {
            Require(e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String, $"{at}.{name} 缺少或型別錯誤");
            return v.GetString()!;
        }

        private static bool Bool(JsonElement e, string name, string at)
        {
            Require(e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False, $"{at}.{name} 缺少或型別錯誤");
            return v.GetBoolean();
        }

        private static List<JsonElement> Array(JsonElement e, string name, string at)
        {
            Require(e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array, $"{at}.{name} 缺少或型別錯誤");
            return v.EnumerateArray().ToList();
        }
    }
}
