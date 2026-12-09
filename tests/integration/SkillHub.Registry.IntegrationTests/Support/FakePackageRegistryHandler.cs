using System.Net;
using System.Text;

namespace SkillHub.Registry.IntegrationTests.Support;

/// <summary>
/// 模擬 npm 與 NuGet registry（quickstart §3）：依 (名稱, 版本) 回傳授權；未登記的套件回 404。
/// <see cref="Unavailable"/> 為 true 時所有請求回 503（外部服務無法連線樣本）。
/// </summary>
public sealed class FakePackageRegistryHandler : HttpMessageHandler
{
    private readonly Dictionary<string, string?> _npm = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _nuget = new(StringComparer.OrdinalIgnoreCase);

    public bool Unavailable { get; init; }

    public List<string> Requests { get; } = [];

    public FakePackageRegistryHandler Npm(string name, string version, string? license)
    {
        _npm[$"{name}/{version}"] = license;
        return this;
    }

    public FakePackageRegistryHandler NuGet(string id, string version, string? license)
    {
        _nuget[$"{id.ToLowerInvariant()}/{version.ToLowerInvariant()}.json"] = license;
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        lock (Requests)
        {
            Requests.Add(uri.AbsoluteUri);
        }

        if (Unavailable)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }

        string? body = null;
        if (uri.Host == "registry.npmjs.org" && _npm.TryGetValue(Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')), out var npmLicense))
        {
            body = npmLicense is null ? """{"name":"x"}""" : $$"""{"license":"{{npmLicense}}"}""";
        }
        else if (uri.Host == "api.nuget.org")
        {
            var key = uri.AbsolutePath.Replace("/v3/registration5-gz-semver2/", "", StringComparison.Ordinal);
            if (_nuget.TryGetValue(key, out var nugetLicense))
            {
                body = nugetLicense is null
                    ? """{"catalogEntry":{"licenseUrl":"https://example.invalid/license"}}"""
                    : $$$"""{"catalogEntry":{"licenseExpression":"{{{nugetLicense}}}"}}""";
            }
        }

        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
