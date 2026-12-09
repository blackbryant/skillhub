using System.Net;
using System.Text;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;
using SkillHub.Infrastructure.Registry;

namespace SkillHub.UnitTests.Infrastructure.Registry;

/// <summary>假 HttpMessageHandler：依網址回傳設定的回應；記錄每次請求。</summary>
internal sealed class StubHandler : HttpMessageHandler
{
    public Dictionary<string, Queue<Func<HttpResponseMessage>>> Routes { get; } = new(StringComparer.Ordinal);

    public List<string> Requests { get; } = [];

    public StubHandler On(string url, params Func<HttpResponseMessage>[] responses)
    {
        Routes[url] = new Queue<Func<HttpResponseMessage>>(responses);
        return this;
    }

    public static Func<HttpResponseMessage> Json(string body) => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static Func<HttpResponseMessage> Status(HttpStatusCode code) => () => new HttpResponseMessage(code);

    public static Func<HttpResponseMessage> Timeout() => () => throw new TaskCanceledException("timeout", new TimeoutException());

    public static Func<HttpResponseMessage> ConnectionFailure() => () => throw new HttpRequestException("connection refused");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.AbsoluteUri;
        Requests.Add(url);
        if (!Routes.TryGetValue(url, out var queue) || queue.Count == 0)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        var next = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        return Task.FromResult(next());
    }
}

/// <summary>Task.Delay 立即完成並記錄等待時間，測試不實際等待（research R9、R16）。</summary>
internal sealed class RecordingTimeProvider : TimeProvider
{
    public List<TimeSpan> Delays { get; } = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (Delays)
        {
            Delays.Add(dueTime);
        }

        ThreadPool.QueueUserWorkItem(_ => callback(state));
        return new NoopTimer();
    }

    private sealed class NoopTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

// T032：npm／NuGet 授權查詢、重試、快取
public class PackageRegistryClientTests
{
    private const string Npm = "https://registry.npmjs.org/";
    private const string NuGet = "https://api.nuget.org/v3/registration5-gz-semver2/";

    private readonly StubHandler _handler = new();
    private readonly RecordingTimeProvider _time = new();

    private PackageRegistryClient Client() => PackageRegistryClient.Create(new HttpClient(_handler), _time);

    private Task<PackageLookupResult> Lookup(PackageEcosystem ecosystem, string name, string version) =>
        Client().LookupAsync(ecosystem, name, version, CancellationToken.None);

    [Theory]
    [InlineData("""{"license":"MIT"}""", "MIT")]
    [InlineData("""{"license":{"type":"Apache-2.0","url":"x"}}""", "Apache-2.0")]
    [InlineData("""{"name":"x"}""", null)]
    public async Task Npm_license_string_object_or_missing(string body, string? expected)
    {
        _handler.On(Npm + "left-pad/1.3.0", StubHandler.Json(body));
        var result = Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.Npm, "left-pad", "1.3.0"));
        Assert.Equal(expected, result.License);
    }

    [Fact]
    public async Task Npm_scoped_name_keeps_at_and_encodes_slash()
    {
        _handler.On(Npm + "@scope%2Fpkg/1.0.0", StubHandler.Json("""{"license":"MIT"}"""));
        Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.Npm, "@scope/pkg", "1.0.0"));
    }

    [Fact]
    public async Task NuGet_id_and_version_are_lowercased_and_license_expression_is_read()
    {
        _handler.On(NuGet + "newtonsoft.json/13.0.3-beta.json", StubHandler.Json("""{"catalogEntry":{"licenseExpression":"MIT"}}"""));
        var result = Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.NuGet, "Newtonsoft.Json", "13.0.3-Beta"));
        Assert.Equal("MIT", result.License);
    }

    [Fact]
    public async Task NuGet_catalog_entry_url_is_followed_on_api_nuget_org_only()
    {
        _handler.On(NuGet + "a/1.0.0.json", StubHandler.Json("""{"catalogEntry":"https://api.nuget.org/v3/catalog0/data/a.json"}"""))
            .On("https://api.nuget.org/v3/catalog0/data/a.json", StubHandler.Json("""{"licenseExpression":"Apache-2.0"}"""))
            .On(NuGet + "b/1.0.0.json", StubHandler.Json("""{"catalogEntry":"https://evil.example.invalid/b.json"}"""));
        Assert.Equal("Apache-2.0", Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.NuGet, "A", "1.0.0")).License);
        Assert.Null(Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.NuGet, "B", "1.0.0")).License);
        Assert.DoesNotContain(_handler.Requests, r => r.Contains("evil", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NuGet_license_url_only_is_unknown_license()
    {
        _handler.On(NuGet + "old/1.0.0.json", StubHandler.Json("""{"catalogEntry":{"licenseUrl":"https://x/license"}}"""));
        Assert.Null(Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.NuGet, "Old", "1.0.0")).License);
    }

    [Fact]
    public async Task Not_found_is_not_retried()
    {
        Assert.IsType<PackageLookupResult.NotFound>(await Lookup(PackageEcosystem.Npm, "reqeusts", "1.0.0"));
        Assert.Single(_handler.Requests);
        Assert.Empty(_time.Delays);
    }

    public static TheoryData<Func<HttpResponseMessage>> TransientFailures => new()
    {
        StubHandler.Timeout(),
        StubHandler.Status(HttpStatusCode.ServiceUnavailable),
        StubHandler.ConnectionFailure(),
    };

    [Theory]
    [MemberData(nameof(TransientFailures))]
    public async Task Transient_failures_retry_three_times_then_unavailable(Func<HttpResponseMessage> failure)
    {
        _handler.On(Npm + "x/1.0.0", failure);
        Assert.IsType<PackageLookupResult.Unavailable>(await Lookup(PackageEcosystem.Npm, "x", "1.0.0"));
        Assert.Equal(4, _handler.Requests.Count);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], _time.Delays);
    }

    [Fact]
    public async Task Recovery_after_one_failure_succeeds()
    {
        _handler.On(Npm + "x/1.0.0", StubHandler.Status(HttpStatusCode.BadGateway), StubHandler.Json("""{"license":"MIT"}"""));
        Assert.IsType<PackageLookupResult.Found>(await Lookup(PackageEcosystem.Npm, "x", "1.0.0"));
        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task Same_package_is_queried_once_per_run()
    {
        _handler.On(NuGet + "a/1.0.0.json", StubHandler.Json("""{"catalogEntry":{"licenseExpression":"MIT"}}"""));
        var client = Client();
        await client.LookupAsync(PackageEcosystem.NuGet, "A", "1.0.0", CancellationToken.None);
        await client.LookupAsync(PackageEcosystem.NuGet, "a", "1.0.0", CancellationToken.None);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public void Request_timeout_is_ten_seconds() => Assert.Equal(TimeSpan.FromSeconds(10), RetryingHttp.RequestTimeout);
}

public class PublishedVersionsReaderTests
{
    [Fact]
    public async Task Missing_file_means_nothing_published()
    {
        var result = await new PublishedVersionsReader(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"), null).ReadAsync(CancellationToken.None);
        Assert.Same(PublishedVersionsResult.Available.None, result);
    }

    [Fact]
    public async Task Url_404_means_nothing_published_and_503_is_unavailable()
    {
        var handler = new StubHandler().On("https://example.invalid/b.json", StubHandler.Status(HttpStatusCode.ServiceUnavailable));
        var http = new RetryingHttp(new HttpClient(handler), new RecordingTimeProvider());
        Assert.IsType<PublishedVersionsResult.Available>(await new PublishedVersionsReader("https://example.invalid/a.json", http).ReadAsync(CancellationToken.None));
        Assert.IsType<PublishedVersionsResult.Unavailable>(await new PublishedVersionsReader("https://example.invalid/b.json", http).ReadAsync(CancellationToken.None));
    }

    [Fact]
    public void Parse_reads_names_and_versions()
    {
        var result = (PublishedVersionsResult.Available)PublishedVersionsReader.Parse(Encoding.UTF8.GetBytes(
            """{"schemaVersion":"1.0","skills":[{"name":"pr-check","versions":[{"version":"1.2.0"},{"version":"1.3.0"}]}]}"""));
        Assert.True(result.HasVersion("pr-check", "1.3.0"));
        Assert.True(result.IsPublished("pr-check"));
        Assert.False(result.IsPublished("other"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"skills":{}}""")]
    public void Malformed_index_is_unavailable(string json) =>
        Assert.IsType<PublishedVersionsResult.Unavailable>(PublishedVersionsReader.Parse(Encoding.UTF8.GetBytes(json)));
}
