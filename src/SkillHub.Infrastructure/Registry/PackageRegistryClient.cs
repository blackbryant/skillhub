using System.Text.Json;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;

namespace SkillHub.Infrastructure.Registry;

/// <summary>依生態系分派到 npm／NuGet，並在同一次執行內快取 (生態系, 名稱, 版本) 的結果（research R9）。</summary>
public sealed class PackageRegistryClient(NpmRegistryClient npm, NuGetRegistryClient nuget) : IPackageRegistry
{
    private readonly Dictionary<(PackageEcosystem, string, string), PackageLookupResult> _cache = [];

    public static PackageRegistryClient Create(HttpClient http, TimeProvider time)
    {
        var retrying = new RetryingHttp(http, time);
        return new PackageRegistryClient(new NpmRegistryClient(retrying), new NuGetRegistryClient(retrying));
    }

    public async Task<PackageLookupResult> LookupAsync(PackageEcosystem ecosystem, string name, string version, CancellationToken cancellationToken)
    {
        var key = (ecosystem, ecosystem == PackageEcosystem.NuGet ? name.ToLowerInvariant() : name, version.ToLowerInvariant());
        if (_cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var result = ecosystem == PackageEcosystem.Npm
            ? await npm.LookupAsync(name, version, cancellationToken).ConfigureAwait(false)
            : await nuget.LookupAsync(name, version, cancellationToken).ConfigureAwait(false);
        _cache[key] = result;
        return result;
    }

    internal static PackageLookupResult FromFetch(HttpFetchResult fetch, Func<byte[], PackageLookupResult> onOk) => fetch switch
    {
        HttpFetchResult.Ok ok => onOk(ok.Content),
        HttpFetchResult.NotFound => new PackageLookupResult.NotFound(),
        HttpFetchResult.Failed failed => new PackageLookupResult.Unavailable(failed.Reason),
        _ => new PackageLookupResult.Unavailable("未知的回應"),
    };

    internal static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

/// <summary>npm：<c>https://registry.npmjs.org/&lt;name&gt;/&lt;version&gt;</c> 的 <c>license</c>（字串，或舊格式物件的 <c>type</c>）。</summary>
public sealed class NpmRegistryClient(RetryingHttp http)
{
    public static Uri BaseUri { get; } = new("https://registry.npmjs.org/");

    public static Uri UriFor(string name, string version) =>
        new(BaseUri, Uri.EscapeDataString(name).Replace("%40", "@", StringComparison.Ordinal) + "/" + Uri.EscapeDataString(version));

    public async Task<PackageLookupResult> LookupAsync(string name, string version, CancellationToken cancellationToken) =>
        PackageRegistryClient.FromFetch(await http.GetAsync(UriFor(name, version), cancellationToken).ConfigureAwait(false), content =>
        {
            try
            {
                using var document = JsonDocument.Parse(content);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("license", out var license))
                {
                    return new PackageLookupResult.Found(null);
                }

                return new PackageLookupResult.Found(license.ValueKind switch
                {
                    JsonValueKind.String => license.GetString(),
                    JsonValueKind.Object => PackageRegistryClient.Text(license, "type"),
                    _ => null,
                });
            }
            catch (JsonException)
            {
                return new PackageLookupResult.Unavailable("npm registry 回應不是合法的 JSON");
            }
        });
}

/// <summary>
/// NuGet：<c>https://api.nuget.org/v3/registration5-gz-semver2/&lt;id 小寫&gt;/&lt;version 小寫&gt;.json</c> → <c>catalogEntry</c> 的 <c>licenseExpression</c>。
/// <c>catalogEntry</c> 是網址時再讀一次（只接受 api.nuget.org）。只有 <c>licenseUrl</c> 或內嵌授權檔 → 授權為 null（查不到授權）。
/// </summary>
public sealed class NuGetRegistryClient(RetryingHttp http)
{
    public static Uri BaseUri { get; } = new("https://api.nuget.org/v3/registration5-gz-semver2/");

    public static Uri UriFor(string id, string version)
    {
        var normalized = version.Split('+')[0].ToLowerInvariant();
        return new Uri(BaseUri, Uri.EscapeDataString(id.ToLowerInvariant()) + "/" + Uri.EscapeDataString(normalized) + ".json");
    }

    public async Task<PackageLookupResult> LookupAsync(string id, string version, CancellationToken cancellationToken)
    {
        var fetch = await http.GetAsync(UriFor(id, version), cancellationToken).ConfigureAwait(false);
        if (fetch is not HttpFetchResult.Ok ok)
        {
            return PackageRegistryClient.FromFetch(fetch, _ => new PackageLookupResult.Found(null));
        }

        Uri? catalogUri;
        try
        {
            using var document = JsonDocument.Parse(ok.Content);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("catalogEntry", out var entry))
            {
                return new PackageLookupResult.Found(null);
            }

            if (entry.ValueKind == JsonValueKind.Object)
            {
                return new PackageLookupResult.Found(PackageRegistryClient.Text(entry, "licenseExpression"));
            }

            if (entry.ValueKind != JsonValueKind.String || !Uri.TryCreate(entry.GetString(), UriKind.Absolute, out catalogUri)
                || catalogUri.Scheme != Uri.UriSchemeHttps || !string.Equals(catalogUri.Host, BaseUri.Host, StringComparison.OrdinalIgnoreCase))
            {
                return new PackageLookupResult.Found(null);
            }
        }
        catch (JsonException)
        {
            return new PackageLookupResult.Unavailable("NuGet registry 回應不是合法的 JSON");
        }

        return PackageRegistryClient.FromFetch(await http.GetAsync(catalogUri, cancellationToken).ConfigureAwait(false), content =>
        {
            try
            {
                using var catalog = JsonDocument.Parse(content);
                return new PackageLookupResult.Found(PackageRegistryClient.Text(catalog.RootElement, "licenseExpression"));
            }
            catch (JsonException)
            {
                return new PackageLookupResult.Unavailable("NuGet catalog 回應不是合法的 JSON");
            }
        });
    }
}
