using System.Net;

namespace SkillHub.Infrastructure.Registry;

/// <summary>GET 的結果：成功（含內容）、404、重試後仍失敗。日誌與訊息不含回應內容。</summary>
public abstract record HttpFetchResult
{
    private HttpFetchResult()
    {
    }

    public sealed record Ok(byte[] Content) : HttpFetchResult;

    public sealed record NotFound : HttpFetchResult;

    public sealed record Failed(string Reason) : HttpFetchResult;
}

/// <summary>
/// research R9：逾時（由 HttpClient.Timeout 設 10 秒）、5xx、429、連線失敗時重試 3 次（1s、2s、4s），之後回報失敗。
/// 等待透過 <see cref="TimeProvider"/>，測試不實際等待。404 不重試。
/// </summary>
public sealed class RetryingHttp(HttpClient http, TimeProvider time)
{
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public static IReadOnlyList<TimeSpan> Delays { get; } = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    public async Task<HttpFetchResult> GetAsync(Uri uri, CancellationToken cancellationToken)
    {
        string reason = "";
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return new HttpFetchResult.NotFound();
                }

                if (response.IsSuccessStatusCode)
                {
                    return new HttpFetchResult.Ok(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
                }

                reason = $"HTTP {(int)response.StatusCode}";
                if ((int)response.StatusCode < 500 && response.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    return new HttpFetchResult.Failed(reason);
                }
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                reason = "逾時";
            }
            catch (HttpRequestException)
            {
                reason = "連線失敗";
            }

            if (attempt >= Delays.Count)
            {
                return new HttpFetchResult.Failed($"{reason}（已重試 {Delays.Count} 次）");
            }

            await Task.Delay(Delays[attempt], time, cancellationToken).ConfigureAwait(false);
        }
    }
}
