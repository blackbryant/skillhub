using SkillHub.Application.Installer;
using SkillHub.Application.Installer.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Installer;
using SkillHub.Domain.Installer.Catalog;
using SkillHub.Domain.Model;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Installer;

// 004 T047、QA R1（PR #9 審查）：套件網址以正規化後的網址比對 packageUrlPrefix，路徑穿越不能繞過 FR-007a
public sealed class RegistryAccessTests
{
    private const string Prefix = "https://github.com/blackbryant/skillhub/releases/download/";
    private readonly CountingClient _client = new();
    private readonly NoCache _cache = new();

    private Task<PackageFetchResult> Get(string url, byte[]? content = null)
    {
        content ??= [1, 2, 3];
        _client.Content = content;
        var package = new CatalogPackage(CliTarget.Claude, url, Sha256Hex.Of(content), content.Length);
        return new RegistryAccess(_client, _cache, _cache, new InstantTimeProvider()).GetPackageAsync(RegistrySource.Official, package, "pr-check-1.2.0-claude.zip", CancellationToken.None);
    }

    [Fact]
    public async Task Package_under_prefix_is_downloaded()
    {
        var result = await Get(Prefix + "pr-check%401.2.0/pr-check-1.2.0-claude.zip");

        Assert.Null(result.Error);
        Assert.Equal(Prefix + "pr-check%401.2.0/pr-check-1.2.0-claude.zip", Assert.Single(_client.Requested).AbsoluteUri);
    }

    [Fact]
    public async Task Single_dot_segment_is_normalized_and_the_normalized_url_is_requested()
    {
        var result = await Get(Prefix + "./v1/p.zip");

        Assert.Null(result.Error);
        Assert.Equal(Prefix + "v1/p.zip", Assert.Single(_client.Requested).AbsoluteUri);
    }

    [Theory]
    [InlineData(Prefix + "../../../attacker/evil/releases/download/v1/p.zip")]
    [InlineData(Prefix + "v1/../../../../attacker/evil/releases/download/v1/p.zip")]
    [InlineData(Prefix + "%2e%2e/%2e%2e/%2e%2e/attacker/evil/releases/download/v1/p.zip")]
    [InlineData(Prefix + "%2E%2E/%2E%2E/%2E%2E/attacker/evil/releases/download/v1/p.zip")]
    [InlineData(Prefix + "v1/..%2f..%2f..%2fattacker/p.zip")]
    [InlineData("https://user@github.com/blackbryant/skillhub/releases/download/v1/p.zip")]
    [InlineData("https://github.com:443/blackbryant/skillhub/releases/download/v1/p.zip#x")]
    [InlineData("https://github.com/blackbryant/skillhub/releases/download")]
    [InlineData("not a url")]
    public async Task Path_traversal_or_non_canonical_url_is_e004_without_connecting(string url)
    {
        var result = await Get(url);

        Assert.Equal(ErrorCodes.InstallSourceNotAllowed, result.Error?.Code);
        Assert.Empty(_client.Requested);
        Assert.DoesNotContain("attacker/evil", result.Error!.Message, StringComparison.Ordinal);
    }

    private sealed class CountingClient : IRegistryClient
    {
        public byte[] Content { get; set; } = [];

        public List<Uri> Requested { get; } = [];

        public Task<RegistryFetch> GetIndexAsync(RegistrySource source, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RegistryFetch> GetPackageAsync(RegistrySource source, Uri url, long expectedSize, CancellationToken cancellationToken)
        {
            Requested.Add(url);
            return Task.FromResult(RegistryFetch.Ok(Content));
        }
    }

    private sealed class NoCache : IIndexCache, IPackageCache
    {
        public Task<CachedIndex?> LoadAsync(RegistrySource source, CancellationToken cancellationToken) => Task.FromResult<CachedIndex?>(null);

        public Task SaveAsync(RegistrySource source, byte[] content, DateTimeOffset fetchedAt, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<byte[]?> LoadAsync(RegistrySource source, string sha256, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

        public Task SaveAsync(RegistrySource source, string sha256, byte[] content, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(RegistrySource source, string sha256, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
