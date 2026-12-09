using System.Security.Cryptography;
using System.Text;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Registry;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Registry;
using SkillHub.UnitTests.TestSupport;

namespace SkillHub.UnitTests.Application.Registry;

// T082：contracts/registry-cli.md publish 步驟 1–9（假 git／store／converter；檢查與 YAML 用正式實作）
public class PublishUseCaseTests
{
    private const string Tag = "pr-check@1.3.0";

    private readonly FakeGitRepository _repo = new FakeGitRepository().WithRepositoryPolicy();
    private readonly PublishGit _git;
    private readonly MemoryReleaseStore _releases = new();
    private readonly MemoryIndexStore _index = new();
    private readonly FakeConverter _converter = new();

    public PublishUseCaseTests()
    {
        _git = new PublishGit(_repo);
        _repo.AddHead("skills/pr-check/SKILL.md", SkillText.Valid("pr-check", version: "1.3.0"));
    }

    private static SecretsInput CleanReport => new(false, 1, [], []);

    private Task<PublishResult> Run(string tag = Tag, SecretsInput? secrets = null) =>
        new PublishUseCase(
                _git,
                new GateUseCase(_git, new FileSkillDocumentReader(), new ExceptionListReader(), new FakePackageRegistry()),
                _converter,
                _releases,
                _index,
                new FixedTime(new DateTimeOffset(2026, 12, 4, 8, 15, 30, 500, TimeSpan.Zero)),
                "0.1.0")
            .RunAsync(new PublishRequest(tag, secrets ?? CleanReport, "octocat", TimeSpan.FromMinutes(10)), CancellationToken.None);

    private void AssertNothingWritten()
    {
        Assert.Empty(_releases.Releases);
        Assert.Null(_index.Content);
    }

    private static string Code(PublishResult result) => Assert.Single(result.Errors).Code;

    [Fact]
    public async Task Non_skill_tag_is_skipped()
    {
        var result = await Run("v0.2.0");
        Assert.Equal(PublishStatus.Skipped, result.Status);
        Assert.Equal(PublishFailure.None, result.Failure);
        Assert.Empty(_releases.Calls);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Build_metadata_is_E322()
    {
        var result = await Run("pr-check@1.3.0+build.1");
        Assert.Equal(ErrorCodes.TagHasBuildMetadata, Code(result));
        Assert.Equal(PublishFailure.Rejected, result.Failure);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Unknown_skill_is_E321()
    {
        Assert.Equal(ErrorCodes.TagSkillNotFound, Code(await Run("pr-chek@1.3.0")));
        AssertNothingWritten();
    }

    [Fact]
    public async Task Skill_is_found_by_name_not_folder()
    {
        _repo.RemoveHead("skills/pr-check");
        _repo.AddHead("skills/folder-name-differs/SKILL.md", SkillText.Valid("pr-check", version: "1.3.0"));
        Assert.Equal(PublishStatus.Published, (await Run()).Status);
    }

    [Fact]
    public async Task Version_mismatch_is_E320()
    {
        var result = await Run("pr-check@1.3.1");
        Assert.Equal(ErrorCodes.TagVersionMismatch, Code(result));
        Assert.Contains("1.3.0", result.Errors[0].Message, StringComparison.Ordinal);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Tag_not_on_main_is_E323()
    {
        _git.OnMain = false;
        Assert.Equal(ErrorCodes.TagNotOnMain, Code(await Run()));
        AssertNothingWritten();
    }

    [Fact]
    public async Task No_main_branch_is_E323()
    {
        _git.MissingRefs.UnionWith(MainBranch.DefaultRefs);
        Assert.Equal(ErrorCodes.TagNotOnMain, Code(await Run()));
    }

    [Fact]
    public async Task Already_published_is_E324_and_nothing_changes()
    {
        _releases.WithPublished(IndexSamples.Record("pr-check", "1.3.0"));
        var before = _releases.Releases[Tag].Assets[ReleaseRecord.FileName];
        var result = await Run();
        Assert.Equal(ErrorCodes.AlreadyPublished, Code(result));
        Assert.Same(before, _releases.Releases[Tag].Assets[ReleaseRecord.FileName]);
        Assert.Null(_index.Content);
        Assert.Equal(0, _converter.Calls);
    }

    [Fact]
    public async Task Owner_not_approved_is_E325_with_E309()
    {
        _repo.AddHead("skills/pr-check/SKILL.md", SkillText.Valid("pr-check", owner: "@example-org/ghost-team", version: "1.3.0"));
        var result = await Run();
        Assert.Equal(ErrorCodes.PrePublishCheckFailed, Code(result));
        Assert.Contains(result.CheckIssues, i => i.Code == ErrorCodes.OwnerNotApproved);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Missing_secrets_report_is_E325_with_E313()
    {
        var result = await Run(secrets: SecretsInput.None);
        Assert.Equal(ErrorCodes.PrePublishCheckFailed, Code(result));
        Assert.Contains(result.CheckIssues, i => i.Code == ErrorCodes.CheckIncomplete);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Secret_in_this_skill_is_E325_but_other_skills_are_ignored()
    {
        var inOther = new SecretsInput(false, 1, [new SecretFinding("skills/other/a.txt", 1, "generic-api-key")], []);
        Assert.Equal(PublishStatus.Published, (await Run(secrets: inOther)).Status);

        _releases.Releases.Clear();
        _index.Content = null;
        var inThis = new SecretsInput(false, 1, [new SecretFinding("skills/pr-check/SKILL.md", 7, "generic-api-key")], []);
        var result = await Run(secrets: inThis);
        Assert.Equal(ErrorCodes.PrePublishCheckFailed, Code(result));
    }

    [Fact]
    public async Task Skipped_secrets_do_not_fail_dry_run_publish() =>
        Assert.Equal(PublishStatus.Published, (await Run(secrets: SecretsInput.Skip)).Status);

    [Fact]
    public async Task Dangerous_command_is_E325()
    {
        _repo.AddHead("skills/pr-check/SKILL.md", SkillText.Valid("pr-check", version: "1.3.0", body: "rm -rf /"));
        Assert.Equal(ErrorCodes.PrePublishCheckFailed, Code(await Run()));
    }

    [Fact]
    public async Task Converter_error_is_E326_and_nothing_written()
    {
        _converter.Errors.Add(new ConverterMessage("SH-E212", "腳本語法錯誤"));
        var result = await Run();
        Assert.Equal(ErrorCodes.PackagingFailed, Code(result));
        Assert.Contains("SH-E212", result.Errors[0].Message, StringComparison.Ordinal);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Upload_failure_deletes_draft_with_E326()
    {
        _releases.FailUpload = true;
        var result = await Run();
        Assert.Equal(ErrorCodes.PackagingFailed, Code(result));
        Assert.Contains("delete " + Tag, _releases.Calls);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Sha_mismatch_after_upload_deletes_draft_with_E326()
    {
        _releases.CorruptDownload = true;
        var result = await Run();
        Assert.Equal(ErrorCodes.PackagingFailed, Code(result));
        Assert.Contains("sha256", result.Errors[0].Message, StringComparison.Ordinal);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Failed_draft_cleanup_is_still_E326_and_next_publish_overwrites_draft()
    {
        _releases.FailUpload = true;
        _releases.FailDeleteDraft = true;
        Assert.Equal(ErrorCodes.PackagingFailed, Code(await Run()));
        Assert.True(_releases.Releases[Tag].Draft);
        Assert.Null(_index.Content);

        _releases.FailUpload = false;
        _releases.FailDeleteDraft = false;
        var retry = await Run();
        Assert.Equal(PublishStatus.Published, retry.Status);
        Assert.False(_releases.Releases[Tag].Draft);
    }

    [Fact]
    public async Task Index_conflict_reverts_release_to_draft()
    {
        _index.ConflictsToInject = 3;
        var result = await Run();
        Assert.Equal(ErrorCodes.IndexWriteConflict, Code(result));
        Assert.Equal(PublishFailure.IndexConflict, result.Failure);
        Assert.True(_releases.Releases[Tag].Draft);
        Assert.Contains("revert " + Tag, _releases.Calls);
    }

    [Fact]
    public async Task Failed_compensation_is_E329()
    {
        _index.FailWrite = true;
        _releases.FailRevert = true;
        var result = await Run();
        Assert.Contains(result.Errors, e => e.Code == ErrorCodes.CompensationFailed);
        Assert.Equal(PublishFailure.Rejected, result.Failure);
    }

    [Fact]
    public async Task Lock_timeout_is_E327_and_release_stays_draft()
    {
        _index.LockTimesOut = true;
        var result = await Run();
        Assert.Equal(ErrorCodes.IndexWriteConflict, Code(result));
        Assert.Equal(PublishFailure.IndexConflict, result.Failure);
        Assert.True(_releases.Releases[Tag].Draft);
        Assert.Null(_index.Content);
    }

    [Fact]
    public async Task Converter_warning_becomes_W304_in_record()
    {
        _converter.Warnings.Add(new ConverterMessage("SH-W215", "SKILL.md 超過 24000 位元組"));
        var result = await Run();
        Assert.Equal(PublishStatus.Published, result.Status);
        var warning = Assert.Single(result.Record!.Warnings);
        Assert.Equal(ErrorCodes.ConverterWarning, warning.Code);
        Assert.Equal(ErrorCodes.ConverterWarning, Assert.Single(result.Warnings).Code);
        var stored = ReleaseRecordSerializer.Parse(_releases.Releases[Tag].Assets[ReleaseRecord.FileName], out _)!;
        Assert.Equal(warning, Assert.Single(stored.Warnings));
    }

    [Fact]
    public async Task Success_publishes_release_record_and_index()
    {
        var result = await Run();

        Assert.Equal(PublishStatus.Published, result.Status);
        Assert.Equal(PublishFailure.None, result.Failure);
        Assert.Equal(IndexUpdateStatus.Written, result.Index);
        var release = _releases.Releases[Tag];
        Assert.False(release.Draft);
        Assert.False(release.Prerelease);
        Assert.Equal(["pr-check-1.3.0-claude.zip", ReleaseRecord.FileName], release.Assets.Keys.Order(StringComparer.Ordinal));

        var record = result.Record!;
        Assert.Equal(Tag, record.Source.Tag);
        Assert.Equal("head", record.Source.Commit);
        Assert.Equal("octocat", record.PublishedBy);
        Assert.Equal("2026-12-04T08:15:30Z", DeterministicJson.Utc(record.PublishedAt));
        var package = Assert.Single(record.Packages);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(release.Assets[package.File])).ToLowerInvariant(), package.Sha256);
        Assert.Equal(release.Assets[package.File].Length, package.Size);

        var index = Encoding.UTF8.GetString(_index.Content!);
        Assert.Contains(package.Sha256, index, StringComparison.Ordinal);
        Assert.Contains("pr-check%401.3.0/pr-check-1.3.0-claude.zip", index, StringComparison.Ordinal);
        Assert.DoesNotContain("token", Encoding.UTF8.GetString(release.Assets[ReleaseRecord.FileName]), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Order_is_draft_upload_verify_then_publish()
    {
        await Run();
        Assert.Equal(["create " + Tag, "upload pr-check-1.3.0-claude.zip", "upload " + ReleaseRecord.FileName, "publish " + Tag], _releases.Calls);
    }

    [Fact]
    public async Task Prerelease_version_creates_prerelease()
    {
        _repo.AddHead("skills/pr-check/SKILL.md", SkillText.Valid("pr-check", version: "2.0.0-rc.1"));
        var result = await Run("pr-check@2.0.0-rc.1");
        Assert.Equal(PublishStatus.Published, result.Status);
        Assert.True(_releases.Releases["pr-check@2.0.0-rc.1"].Prerelease);
    }

    [Fact]
    public async Task Existing_draft_is_overwritten()
    {
        await _releases.CreateOrResetDraftAsync(Tag, "old", false, CancellationToken.None);
        await _releases.UploadAsync(Tag, "stale.zip", [1, 2, 3], CancellationToken.None);
        var result = await Run();
        Assert.Equal(PublishStatus.Published, result.Status);
        Assert.DoesNotContain("stale.zip", _releases.Releases[Tag].Assets.Keys);
    }

    [Fact]
    public async Task Index_includes_existing_releases()
    {
        _releases.WithPublished(IndexSamples.Record("pr-check", "1.2.0") with { Packages = [IndexSamples.Record("pr-check", "1.2.0").Packages[0]], Targets = [IndexSamples.AllTargets[0]] });
        await Run();
        var index = Encoding.UTF8.GetString(_index.Content!);
        Assert.Contains("\"1.2.0\"", index, StringComparison.Ordinal);
        Assert.Contains("\"1.3.0\"", index, StringComparison.Ordinal);
    }
}
