using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SkillHub.Domain.Installer;

public enum ConfigLevel
{
    Org,
    User,
    Project,
}

/// <summary>一層設定檔的讀取結果（contracts/config-and-network.md §1）。<see cref="Error"/> 不為 null 時整份無效。</summary>
public sealed record ConfigLayer(
    ConfigLevel Level,
    string DisplayPath,
    IReadOnlyList<RegistrySource> Registries,
    string? DefaultRegistry,
    bool? AllowUserRegistries,
    bool? DisableOfficial,
    string? ProjectRegistry,
    IReadOnlyList<string> IgnoredKeys,
    string? Error)
{
    public bool IsValid => Error is null;

    public static ConfigLayer Invalid(ConfigLevel level, string displayPath, string error) =>
        new(level, displayPath, [], null, null, null, null, [], error);
}

/// <summary>允許清單與選用的 Registry（research R4）。</summary>
public sealed record RegistryResolution(
    IReadOnlyDictionary<string, RegistrySource> Allowlist,
    RegistrySource? Selected,
    InstallerIssue? Error,
    bool ConfigInvalid,
    IReadOnlyList<InstallerIssue> Warnings)
{
    /// <summary>依 lock 檔記錄的 index URL 找允許清單中的 Registry（update、list，FR-020）。</summary>
    public RegistrySource? FindByIndexUrl(string indexUrl) =>
        Allowlist.Values.FirstOrDefault(s => string.Equals(s.IndexUrl.AbsoluteUri, indexUrl, StringComparison.Ordinal));
}

/// <summary>
/// contracts/config-and-network.md §1：三層設定。只有組織與使用者層級可以定義 Registry；專案只能以 <c>registry</c> 選名稱，其他鍵 SH-W007。
/// 選擇順序：<c>--registry</c> ＞ 專案 ＞ 使用者 <c>defaultRegistry</c> ＞ 組織 <c>defaultRegistry</c> ＞ <c>official</c>。
/// </summary>
public static class AllowlistResolver
{
    private static readonly Regex NamePattern = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex HostPattern = new("^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>解析一層設定檔；<paramref name="content"/> 為 null 表示檔案不存在（＝沒有設定）。</summary>
    public static ConfigLayer Parse(ConfigLevel level, string displayPath, byte[]? content)
    {
        if (content is null)
        {
            return new ConfigLayer(level, displayPath, [], null, null, null, null, [], null);
        }

        JsonDocument document;
        try
        {
            var text = new UTF8Encoding(false, true).GetString(content).TrimStart('﻿');
            document = JsonDocument.Parse(text);
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException)
        {
            return ConfigLayer.Invalid(level, displayPath, "不是有效的 JSON");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return ConfigLayer.Invalid(level, displayPath, "根節點必須是物件");
            }

            return level == ConfigLevel.Project ? ParseProject(displayPath, document.RootElement) : ParseShared(level, displayPath, document.RootElement);
        }
    }

    private static ConfigLayer ParseProject(string displayPath, JsonElement root)
    {
        string? registry = null;
        var ignored = new List<string>();
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name != "registry")
            {
                ignored.Add(property.Name);
                continue;
            }

            if (property.Value.ValueKind != JsonValueKind.String)
            {
                return ConfigLayer.Invalid(ConfigLevel.Project, displayPath, "registry 必須是字串");
            }

            registry = property.Value.GetString();
        }

        return new ConfigLayer(ConfigLevel.Project, displayPath, [], null, null, null, registry, ignored, null);
    }

    private static ConfigLayer ParseShared(ConfigLevel level, string displayPath, JsonElement root)
    {
        var registries = new List<RegistrySource>();
        string? defaultRegistry = null;
        bool? allowUser = null;
        bool? disableOfficial = null;
        var ignored = new List<string>();
        var origin = level == ConfigLevel.Org ? RegistryOrigin.Org : RegistryOrigin.User;

        foreach (var property in root.EnumerateObject())
        {
            switch (property.Name)
            {
                case "registries":
                    if (property.Value.ValueKind != JsonValueKind.Array)
                    {
                        return ConfigLayer.Invalid(level, displayPath, "registries 必須是陣列");
                    }

                    var index = 0;
                    foreach (var item in property.Value.EnumerateArray())
                    {
                        var (source, error) = ParseRegistry(item, origin, $"registries[{index}]");
                        if (error is not null)
                        {
                            return ConfigLayer.Invalid(level, displayPath, error);
                        }

                        if (registries.Any(r => r.Name == source!.Name))
                        {
                            return ConfigLayer.Invalid(level, displayPath, $"registries[{index}].name「{source!.Name}」重複");
                        }

                        registries.Add(source!);
                        index++;
                    }

                    break;
                case "defaultRegistry":
                    if (property.Value.ValueKind != JsonValueKind.String)
                    {
                        return ConfigLayer.Invalid(level, displayPath, "defaultRegistry 必須是字串");
                    }

                    defaultRegistry = property.Value.GetString();
                    break;
                case "allowUserRegistries" when level == ConfigLevel.Org:
                    if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        return ConfigLayer.Invalid(level, displayPath, "allowUserRegistries 必須是 true 或 false");
                    }

                    allowUser = property.Value.GetBoolean();
                    break;
                case "disableOfficial" when level == ConfigLevel.Org:
                    if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        return ConfigLayer.Invalid(level, displayPath, "disableOfficial 必須是 true 或 false");
                    }

                    disableOfficial = property.Value.GetBoolean();
                    break;
                default:
                    // 未知鍵忽略（向前相容）
                    break;
            }
        }

        return new ConfigLayer(level, displayPath, registries, defaultRegistry, allowUser, disableOfficial, null, ignored, null);
    }

    private static (RegistrySource? Source, string? Error) ParseRegistry(JsonElement item, RegistryOrigin origin, string at)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return (null, $"{at} 必須是物件");
        }

        string? Str(string name) => item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool Has(string name) => item.TryGetProperty(name, out _);

        var name = Str("name");
        if (name is null || !NamePattern.IsMatch(name) || name.Length > 64)
        {
            return (null, $"{at}.name 格式不正確");
        }

        if (name == RegistrySource.OfficialName)
        {
            return (null, $"{at}.name 不可為 official");
        }

        var indexText = Str("indexUrl");
        if (indexText is null || !Uri.TryCreate(indexText, UriKind.Absolute, out var indexUrl) || !IsSafeHttps(indexUrl) || indexUrl.Query.Length > 0 || indexUrl.Fragment.Length > 0)
        {
            return (null, $"{at}.indexUrl 不是 https（或含連接埠、使用者資訊、查詢字串、片段）");
        }

        string prefix;
        if (Has("packageUrlPrefix"))
        {
            var p = Str("packageUrlPrefix");
            if (p is null || !p.StartsWith("https://", StringComparison.Ordinal) || !p.EndsWith('/')
                || !Uri.TryCreate(p, UriKind.Absolute, out var prefixUri) || !IsSafeHttps(prefixUri)
                || prefixUri.Query.Length > 0 || prefixUri.Fragment.Length > 0)
            {
                return (null, $"{at}.packageUrlPrefix 必須以 https:// 開頭、以 / 結尾，且不含查詢字串或片段");
            }

            // 存正規化後的形式：套件網址也以正規化後的形式比對（QA R1）
            prefix = prefixUri.AbsoluteUri;
        }
        else
        {
            var segments = indexUrl.AbsoluteUri.Split('/');
            if (segments.Length < 5)
            {
                return (null, $"{at}.packageUrlPrefix 無法由 indexUrl 推得，請明確設定");
            }

            prefix = string.Join('/', segments[..^2]) + "/";
        }

        var hosts = new List<string>();
        if (Has("redirectHosts"))
        {
            if (!item.TryGetProperty("redirectHosts", out var array) || array.ValueKind != JsonValueKind.Array)
            {
                return (null, $"{at}.redirectHosts 必須是陣列");
            }

            foreach (var h in array.EnumerateArray())
            {
                var host = h.ValueKind == JsonValueKind.String ? h.GetString() : null;
                if (host is null || !HostPattern.IsMatch(host))
                {
                    return (null, $"{at}.redirectHosts 含不合法的主機（必須小寫、不含萬用字元與連接埠）");
                }

                hosts.Add(host);
            }
        }

        var auth = RegistryAuth.None;
        if (Has("auth"))
        {
            switch (Str("auth"))
            {
                case "none": auth = RegistryAuth.None; break;
                case "github": auth = RegistryAuth.GitHub; break;
                default: return (null, $"{at}.auth 只能是 none 或 github");
            }
        }

        return (new RegistrySource(name, indexUrl, prefix, hosts, auth, origin), null);
    }

    private static bool IsSafeHttps(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0;

    /// <summary>
    /// 組合允許清單並選出 Registry。組織或使用者設定無效 → <see cref="RegistryResolution.ConfigInvalid"/>＋SH-E004（呼叫端決定 list 改用 SH-W014）。
    /// </summary>
    public static RegistryResolution Resolve(ConfigLayer org, ConfigLayer user, ConfigLayer? project, string? cliRegistry)
    {
        var warnings = new List<InstallerIssue>();
        foreach (var layer in new[] { org, user })
        {
            if (!layer.IsValid)
            {
                var error = new InstallerIssue(
                    ErrorCodes.InstallSourceNotAllowed,
                    $"設定無效：{layer.DisplayPath}（{layer.Error}）",
                    "修正設定檔；設定無效時不會退回預設的允許清單");
                return new RegistryResolution(new Dictionary<string, RegistrySource>(), null, error, true, warnings);
            }
        }

        var allowlist = new Dictionary<string, RegistrySource>(StringComparer.Ordinal);
        if (org.DisableOfficial != true)
        {
            allowlist[RegistrySource.OfficialName] = RegistrySource.Official;
        }

        foreach (var source in org.Registries)
        {
            allowlist[source.Name] = source;
        }

        if (org.AllowUserRegistries == false)
        {
            if (user.Registries.Count > 0)
            {
                warnings.Add(new InstallerIssue(
                    ErrorCodes.InstallProjectConfigIgnored,
                    $"使用者設定中的「registries」不生效：組織設定不允許使用者自行加入 Registry（{user.DisplayPath}）",
                    "請組織管理者在組織層級設定中加入"));
            }
        }
        else
        {
            foreach (var source in user.Registries.Where(s => !allowlist.ContainsKey(s.Name)))
            {
                allowlist[source.Name] = source;
            }
        }

        if (project is { IsValid: true, IgnoredKeys.Count: > 0 })
        {
            warnings.Add(new InstallerIssue(
                ErrorCodes.InstallProjectConfigIgnored,
                $"專案設定中的「{string.Join("」「", project.IgnoredKeys)}」不生效：允許清單只能在使用者或組織層級設定",
                "專案設定只能用 registry 選擇允許清單中的名稱"));
        }

        if (project is { IsValid: false })
        {
            var error = new InstallerIssue(ErrorCodes.InstallSourceNotAllowed, $"設定無效：{project.DisplayPath}（{project.Error}）", "修正專案設定（只能有 registry）");
            return new RegistryResolution(allowlist, null, error, false, warnings);
        }

        var name = cliRegistry ?? project?.ProjectRegistry ?? user.DefaultRegistry ?? org.DefaultRegistry ?? RegistrySource.OfficialName;
        if (!allowlist.TryGetValue(name, out var selected))
        {
            var error = new InstallerIssue(
                ErrorCodes.InstallSourceNotAllowed,
                $"來源不被允許：Registry「{name}」不在允許清單",
                "由使用者或組織層級設定加入 Registry（專案設定不能加入）");
            return new RegistryResolution(allowlist, null, error, false, warnings);
        }

        return new RegistryResolution(allowlist, selected, null, false, warnings);
    }
}
