using System.Net;

namespace SkillHub.Registry.Cli;

/// <summary>
/// 組合根的外部相依。正式執行用 <see cref="Default"/>；整合測試以假 <see cref="HttpMessageHandler"/> 取代 npm／NuGet／index 連線，
/// 不經由環境變數改網址（避免 CI 中被改指向其他服務）。
/// </summary>
public sealed record RegistryDependencies(Func<HttpMessageHandler> CreateHandler, TimeProvider Time, Func<string, string?>? EnvironmentVariables = null)
{
    /// <summary>讀環境變數（<c>GITHUB_TOKEN</c>、<c>GITHUB_ACTOR</c>、<c>GITHUB_STEP_SUMMARY</c>）；測試可替換。</summary>
    public string? Environment(string name) => (EnvironmentVariables ?? System.Environment.GetEnvironmentVariable)(name);

    public static RegistryDependencies Default { get; } = new(
        () => new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) },
        TimeProvider.System);
}
