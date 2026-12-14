using System.Text;
using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Domain.Rules;

namespace SkillHub.Domain.Installer.Catalog;

/// <summary>讀取結果：成功有 <see cref="Catalog"/>；失敗有 <see cref="Error"/>（SH-E017 的原因）。</summary>
public sealed record IndexReadResult(RegistryCatalog? Catalog, string? Error);

/// <summary>
/// data-model §2「RegistryIndexReader 的驗證」：不信任輸入。必要欄位與型別依 003 index.schema.json；
/// <c>schemaVersion</c> 主版號必須是 1；未知欄位忽略（向前相容）。
/// </summary>
public static class RegistryIndexReader
{
    public static IndexReadResult Read(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        JsonDocument document;
        try
        {
            var text = new UTF8Encoding(false, true).GetString(content);
            document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException or ArgumentException)
        {
            return Fail("無法解析（不是有效的 JSON）");
        }

        using (document)
        {
            try
            {
                return new IndexReadResult(ReadRoot(document.RootElement), null);
            }
            catch (IndexFormatException ex)
            {
                return Fail(ex.Message);
            }
        }
    }

    private static IndexReadResult Fail(string reason) => new(null, reason);

    private static RegistryCatalog ReadRoot(JsonElement root)
    {
        Require(root.ValueKind == JsonValueKind.Object, "根節點必須是物件");
        var schemaVersion = String(root, "schemaVersion", "schemaVersion");
        // QA R4：只接受 1.<次版號>（例如 1.0、1.1），不接受 "1"、"1.abc"、"1.01"
        Require(VersionFormat.IsSupportedMajorOne(schemaVersion), $"格式版本 {schemaVersion} 不支援");
        _ = String(root, "asOf", "asOf");
        Require(root.TryGetProperty("staleAfterDays", out var stale) && stale.ValueKind == JsonValueKind.Number, "staleAfterDays 缺少或型別錯誤");
        var skills = Array(root, "skills", "skills").Select((s, i) => ReadSkill(s, $"skills[{i}]")).ToList();
        Require(skills.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count() == skills.Count, "skills 名稱重複");
        return new RegistryCatalog(schemaVersion, skills);
    }

    private static CatalogSkill ReadSkill(JsonElement e, string at)
    {
        Require(e.ValueKind == JsonValueKind.Object, $"{at} 必須是物件");
        var name = String(e, "name", at);
        Require(FieldPatterns.IsValidName(name), $"{at}.name 格式不正確");
        var description = String(e, "description", at);
        var owner = String(e, "owner", at);
        var stale = Bool(e, "stale", at);
        var allDeprecated = Bool(e, "allDeprecated", at);
        _ = String(e, "lastPublishedAt", at);
        var versions = Array(e, "versions", at).Select((v, i) => ReadVersion(v, $"{at}.versions[{i}]")).ToList();
        Require(versions.Count > 0, $"{at}.versions 不可為空");
        Require(versions.Select(v => v.Version.ToString()).Distinct(StringComparer.Ordinal).Count() == versions.Count, $"{at}.versions 版本重複");
        return new CatalogSkill(name, description, owner, stale, allDeprecated, versions);
    }

    private static CatalogVersion ReadVersion(JsonElement e, string at)
    {
        Require(e.ValueKind == JsonValueKind.Object, $"{at} 必須是物件");
        var text = String(e, "version", at);
        var version = SemVersion.TryParse(text);
        Require(version is not null && !version.HasBuild, $"{at}.version「{text}」不是 SemVer");
        var prerelease = Bool(e, "prerelease", at);
        var deprecated = Bool(e, "deprecated", at);
        Require(e.TryGetProperty("deprecation", out var dep), $"{at}.deprecation 缺少");
        CatalogDeprecation? deprecation = null;
        if (dep.ValueKind == JsonValueKind.Object)
        {
            deprecation = new CatalogDeprecation(String(dep, "reason", at + ".deprecation"), String(dep, "deprecatedAt", at + ".deprecation"));
        }
        else
        {
            Require(dep.ValueKind == JsonValueKind.Null, $"{at}.deprecation 型別錯誤");
        }

        var targets = Array(e, "targets", at).Select(t => Cli(t, $"{at}.targets")).ToList();
        Require(targets.Count > 0 && targets.Distinct().Count() == targets.Count, $"{at}.targets 不可為空或重複");

        Require(e.TryGetProperty("minCli", out var minCliElement) && minCliElement.ValueKind == JsonValueKind.Object, $"{at}.minCli 缺少或型別錯誤");
        var minCli = new Dictionary<CliTarget, string>();
        foreach (var p in minCliElement.EnumerateObject())
        {
            if (CliTargets.TryParse(p.Name, out var cli))
            {
                Require(p.Value.ValueKind == JsonValueKind.String, $"{at}.minCli.{p.Name} 必須是字串");
                minCli[cli] = p.Value.GetString()!;
            }
        }

        var publishedAt = String(e, "publishedAt", at);
        var packages = Array(e, "packages", at).Select((p, i) => ReadPackage(p, $"{at}.packages[{i}]")).ToList();
        Require(
            packages.Select(p => p.Cli).Distinct().Count() == packages.Count && packages.Select(p => p.Cli).ToHashSet().SetEquals(targets),
            $"{at}.packages 與 targets 不一致");

        return new CatalogVersion(version!, prerelease, deprecated, deprecation, targets, minCli, publishedAt, packages);
    }

    private static CatalogPackage ReadPackage(JsonElement e, string at)
    {
        Require(e.ValueKind == JsonValueKind.Object, $"{at} 必須是物件");
        Require(e.TryGetProperty("cli", out var cliElement), $"{at}.cli 缺少");
        var cli = Cli(cliElement, at + ".cli");
        var url = String(e, "url", at);
        var sha = String(e, "sha256", at);
        Require(Sha256Hex.IsValid(sha), $"{at}.sha256 格式不正確");
        Require(e.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out var bytes) && bytes >= 1, $"{at}.size 缺少或不正確");
        return new CatalogPackage(cli, url, sha, size.GetInt64());
    }

    private static CliTarget Cli(JsonElement e, string at)
    {
        Require(e.ValueKind == JsonValueKind.String && CliTargets.TryParse(e.GetString(), out _), $"{at} 含不認識的 CLI");
        CliTargets.TryParse(e.GetString(), out var cli);
        return cli;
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

    private static IEnumerable<JsonElement> Array(JsonElement e, string name, string at)
    {
        Require(e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array, $"{at}.{name} 缺少或型別錯誤");
        return v.EnumerateArray().ToList();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new IndexFormatException(message);
        }
    }

    private sealed class IndexFormatException(string message) : Exception(message);
}
