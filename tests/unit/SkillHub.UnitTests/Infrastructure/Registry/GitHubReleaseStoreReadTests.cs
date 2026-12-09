using System.Text;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain.Registry;
using SkillHub.Infrastructure.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Infrastructure.Registry;

// T070：列出 Releases 分頁、只取公開 Skill tag、下載 release-record.json；GitHubIndexStore 讀取、版本標記、替換步驟（research R18）
public class GitHubReleaseStoreReadTests
{
    private readonly FakeGitHub _github = new();

    private GitHubApiClient Api() => new(new HttpClient(_github), FakeGitHub.Repo, FakeGitHub.Token, new RecordingTimeProvider());

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task Reads_records_of_public_skill_releases_across_pages()
    {
        for (var i = 0; i < 150; i++)
        {
            var release = _github.Add($"skill-{i:D3}@1.0.0");
            _github.AddAsset(release, ReleaseRecord.FileName, Utf8($"record {i}"));
        }

        _github.AddAsset(_github.Add("draft-skill@1.0.0", draft: true), ReleaseRecord.FileName, Utf8("draft"));
        _github.Add("v0.2.0");
        _github.Add("registry-index");

        var records = await new GitHubReleaseStore(Api()).ReadPublishedRecordsAsync(CancellationToken.None);

        Assert.Equal(150, records.Count);
        Assert.Equal("record 0", Encoding.UTF8.GetString(records[0]));
        Assert.DoesNotContain(records, r => Encoding.UTF8.GetString(r) == "draft");
        Assert.Contains(_github.Log, l => l.Contains("/releases", StringComparison.Ordinal) && l.StartsWith("GET", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Public_release_without_record_is_an_error()
    {
        _github.Add("pr-check@1.0.0");
        await Assert.ThrowsAsync<RegistryStoreException>(() => new GitHubReleaseStore(Api()).ReadPublishedRecordsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Get_finds_drafts()
    {
        _github.AddAsset(_github.Add("pr-check@1.3.0", draft: true), "a.zip", [1]);
        var release = await new GitHubReleaseStore(Api()).GetAsync("pr-check@1.3.0", CancellationToken.None);
        Assert.NotNull(release);
        Assert.True(release.IsDraft);
        Assert.Equal(["a.zip"], release.AssetNames);
        Assert.Null(await new GitHubReleaseStore(Api()).GetAsync("pr-check@9.9.9", CancellationToken.None));
    }

    [Fact]
    public void Package_url_base_uses_repository() =>
        Assert.Equal("https://github.com/example-org/skillhub/releases/download/", new GitHubReleaseStore(Api()).PackageUrlBase);

    [Fact]
    public async Task Index_read_missing_release_is_missing()
    {
        var snapshot = await new GitHubIndexStore(Api()).ReadAsync(CancellationToken.None);
        Assert.Null(snapshot.Content);
        Assert.Null(snapshot.VersionToken);
    }

    [Fact]
    public async Task Index_read_returns_content_and_token()
    {
        var asset = _github.AddAsset(_github.Add("registry-index"), "index.json", Utf8("{}"));
        var snapshot = await new GitHubIndexStore(Api()).ReadAsync(CancellationToken.None);
        Assert.Equal("{}", Encoding.UTF8.GetString(snapshot.Content!));
        Assert.Equal($"{asset.Id}:{asset.UpdatedAt}", snapshot.VersionToken);
        Assert.False(_github.SawTokenOutsideApi);
    }

    [Fact]
    public async Task First_write_creates_public_registry_index_release()
    {
        var outcome = await new GitHubIndexStore(Api()).WriteAsync(Utf8("{\"skills\": []}"), null, CancellationToken.None);
        Assert.Equal(IndexWriteOutcome.Written, outcome);
        var release = _github.Find("registry-index")!;
        Assert.False(release.Draft);
        Assert.False(release.Prerelease);
        Assert.Equal("index.json", Assert.Single(release.Assets).Name);
    }

    [Fact]
    public async Task Write_replaces_index_via_next_file()
    {
        var store = new GitHubIndexStore(Api());
        await store.WriteAsync(Utf8("v1"), null, CancellationToken.None);
        var token = (await store.ReadAsync(CancellationToken.None)).VersionToken;
        _github.Log.Clear();

        Assert.Equal(IndexWriteOutcome.Written, await store.WriteAsync(Utf8("v2"), token, CancellationToken.None));
        Assert.Equal("v2", Encoding.UTF8.GetString((await store.ReadAsync(CancellationToken.None)).Content!));
        var asset = Assert.Single(_github.Find("registry-index")!.Assets);
        Assert.Equal("index.json", asset.Name);

        var upload = _github.Log.FindIndex(l => l.StartsWith("POST uploads.github.com", StringComparison.Ordinal));
        var rename = _github.Log.FindLastIndex(l => l.StartsWith("PATCH", StringComparison.Ordinal));
        var delete = _github.Log.FindLastIndex(l => l.StartsWith("DELETE", StringComparison.Ordinal));
        Assert.True(upload >= 0 && upload < delete && delete < rename);
    }

    [Fact]
    public async Task Token_mismatch_is_conflict_and_cleans_up_next_file()
    {
        var store = new GitHubIndexStore(Api());
        await store.WriteAsync(Utf8("v1"), null, CancellationToken.None);

        Assert.Equal(IndexWriteOutcome.Conflict, await store.WriteAsync(Utf8("v2"), "1:stale", CancellationToken.None));
        var asset = Assert.Single(_github.Find("registry-index")!.Assets);
        Assert.Equal("v1", Encoding.UTF8.GetString(asset.Content));
    }

    [Fact]
    public async Task Concurrent_replacement_between_upload_and_recheck_is_conflict()
    {
        var store = new GitHubIndexStore(Api());
        await store.WriteAsync(Utf8("v1"), null, CancellationToken.None);
        var token = (await store.ReadAsync(CancellationToken.None)).VersionToken;
        var injected = false;
        _github.Before = request =>
        {
            // 上傳 index.next.json 之後、再讀版本標記之前，別人改掉了 index.json
            if (!injected && request.RequestUri!.AbsolutePath.EndsWith("/tags/registry-index", StringComparison.Ordinal)
                && _github.Find("registry-index")!.Assets.Any(a => a.Name == GitHubIndexStore.NextFileName))
            {
                injected = true;
                _github.Find("registry-index")!.Assets.Single(a => a.Name == "index.json").UpdatedAt = "2099-01-01T00:00:00Z";
            }
        };

        Assert.Equal(IndexWriteOutcome.Conflict, await store.WriteAsync(Utf8("v2"), token, CancellationToken.None));
        Assert.DoesNotContain(_github.Find("registry-index")!.Assets, a => a.Name == GitHubIndexStore.NextFileName);
    }

    [Fact]
    public async Task Leftover_next_file_is_deleted_before_upload()
    {
        var release = _github.Add("registry-index");
        _github.AddAsset(release, GitHubIndexStore.NextFileName, Utf8("leftover"));

        Assert.Equal(IndexWriteOutcome.Written, await new GitHubIndexStore(Api()).WriteAsync(Utf8("v1"), null, CancellationToken.None));
        var asset = Assert.Single(release.Assets);
        Assert.Equal("index.json", asset.Name);
        Assert.Equal("v1", Encoding.UTF8.GetString(asset.Content));
    }

    [Fact]
    public async Task Interruption_after_delete_before_rename_recovers_next_time()
    {
        var store = new GitHubIndexStore(Api());
        await store.WriteAsync(Utf8("v1"), null, CancellationToken.None);
        var token = (await store.ReadAsync(CancellationToken.None)).VersionToken;
        _github.Fail = r => r.Method == HttpMethod.Patch;

        await Assert.ThrowsAsync<RegistryStoreException>(() => store.WriteAsync(Utf8("v2"), token, CancellationToken.None));
        var broken = await store.ReadAsync(CancellationToken.None);
        Assert.Null(broken.Content);

        _github.Fail = null;
        Assert.Equal(IndexWriteOutcome.Written, await store.WriteAsync(Utf8("v3"), broken.VersionToken, CancellationToken.None));
        var asset = Assert.Single(_github.Find("registry-index")!.Assets);
        Assert.Equal(("index.json", "v3"), (asset.Name, Encoding.UTF8.GetString(asset.Content)));
    }

    [Fact]
    public async Task Errors_do_not_contain_token()
    {
        _github.Fail = _ => true;
        var ex = await Assert.ThrowsAsync<RegistryStoreException>(() => new GitHubReleaseStore(Api()).ReadPublishedRecordsAsync(CancellationToken.None));
        Assert.DoesNotContain(FakeGitHub.Token, ex.ToString(), StringComparison.Ordinal);
        Assert.Contains("HTTP 500", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requests_send_api_version_and_bearer_token()
    {
        var handler = new RecordingHandler();
        await new GitHubIndexStore(new GitHubApiClient(new HttpClient(handler), FakeGitHub.Repo, FakeGitHub.Token, new RecordingTimeProvider()))
            .ReadAsync(CancellationToken.None);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("2022-11-28", request.Headers.GetValues("X-GitHub-Api-Version").Single());
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }
}
