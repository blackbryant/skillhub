using SkillHub.Application.Registry.Ports;
using SkillHub.Infrastructure.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Infrastructure.Registry;

// T083：建立 draft、上傳、下載比對、公開、改回 draft、刪除 draft、覆寫既有 draft
public class GitHubReleaseStoreWriteTests
{
    private const string Tag = "pr-check@1.3.0";

    private readonly FakeGitHub _github = new();
    private readonly GitHubReleaseStore _store;

    public GitHubReleaseStoreWriteTests()
    {
        _store = new GitHubReleaseStore(new GitHubApiClient(new HttpClient(_github), FakeGitHub.Repo, FakeGitHub.Token, new RecordingTimeProvider()));
    }

    [Fact]
    public async Task Creates_draft_not_latest()
    {
        await _store.CreateOrResetDraftAsync(Tag, "abc", prerelease: false, CancellationToken.None);
        var release = _github.Find(Tag)!;
        Assert.True(release.Draft);
        Assert.False(release.Prerelease);
    }

    [Fact]
    public async Task Prerelease_follows_version()
    {
        await _store.CreateOrResetDraftAsync("pr-check@2.0.0-rc.1", "abc", prerelease: true, CancellationToken.None);
        Assert.True(_github.Find("pr-check@2.0.0-rc.1")!.Prerelease);
    }

    [Fact]
    public async Task Upload_then_download_round_trips_without_token_on_redirect()
    {
        await _store.CreateOrResetDraftAsync(Tag, "abc", false, CancellationToken.None);
        await _store.UploadAsync(Tag, "pr-check-1.3.0-claude.zip", [1, 2, 3], CancellationToken.None);
        Assert.Equal([1, 2, 3], await _store.DownloadAsync(Tag, "pr-check-1.3.0-claude.zip", CancellationToken.None));
        Assert.Null(await _store.DownloadAsync(Tag, "missing.zip", CancellationToken.None));
        Assert.False(_github.SawTokenOutsideApi);
    }

    [Fact]
    public async Task Publish_and_revert()
    {
        await _store.CreateOrResetDraftAsync(Tag, "abc", false, CancellationToken.None);
        await _store.PublishAsync(Tag, CancellationToken.None);
        Assert.False(_github.Find(Tag)!.Draft);
        Assert.False((await _store.GetAsync(Tag, CancellationToken.None))!.IsDraft);

        await _store.RevertToDraftAsync(Tag, CancellationToken.None);
        Assert.True(_github.Find(Tag)!.Draft);
    }

    [Fact]
    public async Task Delete_draft()
    {
        await _store.CreateOrResetDraftAsync(Tag, "abc", false, CancellationToken.None);
        await _store.DeleteDraftAsync(Tag, CancellationToken.None);
        Assert.Null(_github.Find(Tag));
        await _store.DeleteDraftAsync(Tag, CancellationToken.None);
    }

    [Fact]
    public async Task Public_release_is_never_deleted_or_reset()
    {
        _github.Add(Tag);
        await Assert.ThrowsAsync<RegistryStoreException>(() => _store.DeleteDraftAsync(Tag, CancellationToken.None));
        await Assert.ThrowsAsync<RegistryStoreException>(() => _store.CreateOrResetDraftAsync(Tag, "abc", false, CancellationToken.None));
        Assert.NotNull(_github.Find(Tag));
    }

    [Fact]
    public async Task Existing_draft_assets_are_replaced()
    {
        var draft = _github.Add(Tag, draft: true, prerelease: true);
        _github.AddAsset(draft, "pr-check-1.3.0-claude.zip", [9]);

        await _store.CreateOrResetDraftAsync(Tag, "abc", prerelease: false, CancellationToken.None);
        Assert.Empty(draft.Assets);
        Assert.False(draft.Prerelease);
        await _store.UploadAsync(Tag, "pr-check-1.3.0-claude.zip", [1], CancellationToken.None);
        Assert.Equal([1], await _store.DownloadAsync(Tag, "pr-check-1.3.0-claude.zip", CancellationToken.None));
        Assert.Single(_github.Releases);
    }

    [Fact]
    public async Task Upload_failure_is_store_exception_without_token()
    {
        await _store.CreateOrResetDraftAsync(Tag, "abc", false, CancellationToken.None);
        _github.Fail = r => r.RequestUri!.Host == "uploads.github.com";
        var ex = await Assert.ThrowsAsync<RegistryStoreException>(() => _store.UploadAsync(Tag, "a.zip", [1], CancellationToken.None));
        Assert.DoesNotContain(FakeGitHub.Token, ex.ToString(), StringComparison.Ordinal);
    }
}
