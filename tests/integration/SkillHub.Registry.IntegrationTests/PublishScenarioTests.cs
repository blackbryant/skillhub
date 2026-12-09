using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkillHub.Application.Registry;
using SkillHub.Application.Registry.Ports;
using SkillHub.Domain;
using SkillHub.Domain.Model;
using SkillHub.Domain.Registry;
using SkillHub.Infrastructure;
using SkillHub.Infrastructure.Registry;
using SkillHub.Registry.Cli;
using SkillHub.Registry.Cli.Adapters;
using SkillHub.Registry.IntegrationTests.Support;

namespace SkillHub.Registry.IntegrationTests;

// T085：quickstart §5 每一列：暫存 git repo（main＋tag）＋ --dry-run --store；比對結束碼、錯誤碼、store 與 index.json 是否變更（SC-005）
public sealed class PublishScenarioTests : IDisposable
{
    private const string Tag = "pr-check@1.0.0";

    private readonly PublishRepo _repo = new("pr-check", "log-redact");

    public void Dispose() => _repo.Dispose();

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public async Task Valid_skill_is_published_with_packages_record_and_index()
    {
        _repo.Tag(Tag);
        var result = await _repo.PublishAsync(Tag);

        Assert.True(result.ExitCode == RegistryExitCodes.Success, result.Stdout + result.Stderr);
        Assert.Contains("發佈 pr-check@1.0.0：成功", result.Stdout, StringComparison.Ordinal);
        Assert.Equal(
            ["pr-check-1.0.0-antigravity.zip", "pr-check-1.0.0-claude.zip", "pr-check-1.0.0-codex.zip", ReleaseRecord.FileName, "release.json"],
            Directory.GetFiles(_repo.ReleaseDirectory(Tag)).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        var record = _repo.Record(Tag);
        Assert.Equal(_repo.Repo.Git("rev-parse", Tag + "^{commit}").Trim(), record.Source.Commit);
        Assert.Equal("local", record.PublishedBy);

        // SC-004：store 中每份 zip 重算 sha256 與 record、index.json 一致
        using var index = JsonDocument.Parse(_repo.IndexBytes()!);
        var packages = index.RootElement.GetProperty("skills")[0].GetProperty("versions")[0].GetProperty("packages").EnumerateArray().ToList();
        Assert.Equal(3, packages.Count);
        foreach (var package in record.Packages)
        {
            var zip = File.ReadAllBytes(Path.Combine(_repo.ReleaseDirectory(Tag), package.File));
            Assert.Equal(package.Sha256, Sha(zip));
            Assert.Equal(zip.Length, package.Size);
            var entry = packages.Single(p => p.GetProperty("cli").GetString() == package.Cli.ToValue());
            Assert.Equal(package.Sha256, entry.GetProperty("sha256").GetString());
            Assert.Equal($"{FileReleaseStore.LocalUrlBase}pr-check%401.0.0/{package.File}", entry.GetProperty("url").GetString());
        }

        using var claude = new ZipArchive(new MemoryStream(File.ReadAllBytes(Path.Combine(_repo.ReleaseDirectory(Tag), "pr-check-1.0.0-claude.zip"))));
        Assert.Equal([".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1"], claude.Entries.Select(e => e.FullName));
    }

    [Fact]
    public async Task Json_format_reports_record()
    {
        _repo.Tag(Tag);
        var result = await _repo.PublishAsync(Tag, "--format", "json");
        using var json = JsonDocument.Parse(result.Stdout);
        Assert.Equal("published", json.RootElement.GetProperty("result").GetString());
        Assert.Equal(3, json.RootElement.GetProperty("packages").GetArrayLength());
    }

    [Fact]
    public async Task Version_mismatch_is_E320_and_nothing_changes()
    {
        _repo.Tag("pr-check@1.3.0");
        var result = await _repo.PublishAsync("pr-check@1.3.0");
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains(ErrorCodes.TagVersionMismatch, result.Stdout, StringComparison.Ordinal);
        Assert.Empty(_repo.StoreSnapshot());
    }

    [Fact]
    public async Task Same_version_again_is_E324_and_bytes_unchanged()
    {
        _repo.Tag(Tag);
        Assert.Equal(0, (await _repo.PublishAsync(Tag)).ExitCode);
        var before = _repo.StoreSnapshot();

        var again = await _repo.PublishAsync(Tag);
        Assert.Equal(RegistryExitCodes.PublishFailed, again.ExitCode);
        Assert.Contains(ErrorCodes.AlreadyPublished, again.Stdout, StringComparison.Ordinal);
        Assert.Equal(before, _repo.StoreSnapshot());
    }

    [Fact]
    public async Task Upload_failure_leaves_index_unchanged_and_retry_succeeds()
    {
        _repo.Tag(Tag);
        var failing = new FailingUploadStore(_repo.ReleaseStore);
        var result = await RunUseCase(failing);
        Assert.Equal(ErrorCodes.PackagingFailed, Assert.Single(result.Errors).Code);
        Assert.Null(_repo.IndexBytes());
        Assert.False(Directory.Exists(_repo.ReleaseDirectory(Tag)));

        Assert.Equal(0, (await _repo.PublishAsync(Tag)).ExitCode);
        Assert.NotNull(_repo.IndexBytes());
    }

    [Fact]
    public async Task Tag_not_on_main_is_E323()
    {
        _repo.Repo.Git("checkout", "-q", "-b", "feature");
        _repo.SetVersion("pr-check", "1.1.0");
        _repo.Repo.Commit("feature");
        _repo.Tag("pr-check@1.1.0");
        _repo.Repo.Git("checkout", "-q", "main");

        var result = await _repo.PublishAsync("pr-check@1.1.0");
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains(ErrorCodes.TagNotOnMain, result.Stdout, StringComparison.Ordinal);
        Assert.Empty(_repo.StoreSnapshot());
    }

    [Fact]
    public async Task Build_metadata_is_E322()
    {
        _repo.Tag("pr-check@1.0.0+build.1");
        var result = await _repo.PublishAsync("pr-check@1.0.0+build.1");
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains(ErrorCodes.TagHasBuildMetadata, result.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_skill_tag_is_skipped()
    {
        _repo.Tag("v0.2.0");
        var result = await _repo.PublishAsync("v0.2.0");
        Assert.Equal(RegistryExitCodes.Success, result.ExitCode);
        Assert.Contains("略過：不是 Skill tag", result.Stdout, StringComparison.Ordinal);
        Assert.Empty(_repo.StoreSnapshot());
    }

    [Fact]
    public async Task Unknown_skill_is_E321()
    {
        _repo.Tag("pr-chek@1.0.0");
        var result = await _repo.PublishAsync("pr-chek@1.0.0");
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains(ErrorCodes.TagSkillNotFound, result.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Owner_not_approved_is_E325_with_E309()
    {
        var path = _repo.Repo.Path_("skills/pr-check/SKILL.md");
        File.WriteAllText(path, File.ReadAllText(path).Replace("@example-org/dev-team-a", "@example-org/ghost-team", StringComparison.Ordinal));
        _repo.Repo.Commit("owner");
        _repo.Tag(Tag);

        var result = await _repo.PublishAsync(Tag);
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains(ErrorCodes.PrePublishCheckFailed, result.Stdout, StringComparison.Ordinal);
        Assert.Contains(ErrorCodes.OwnerNotApproved, result.Stdout, StringComparison.Ordinal);
        Assert.Empty(_repo.StoreSnapshot());
    }

    [Fact]
    public async Task Skill_folder_name_may_differ_from_name()
    {
        _repo.Repo.Move("skills/log-redact/SKILL.md", "skills/redactor/SKILL.md");
        _repo.Repo.Commit("rename folder");
        _repo.Tag("log-redact@1.0.0");
        Assert.Equal(0, (await _repo.PublishAsync("log-redact@1.0.0")).ExitCode);
    }

    [Fact]
    public async Task Missing_secrets_report_is_E325_with_E313()
    {
        _repo.Tag(Tag);
        var args = _repo.PublishArgs(Tag);
        args[Array.IndexOf(args, _repo.EmptyReport)] = _repo.Sibling("missing.json");
        var result = await RegistryCliRunner.RunInProcessAsync(new FakePackageRegistryHandler(), args);
        Assert.Equal(RegistryExitCodes.PublishFailed, result.ExitCode);
        Assert.Contains(ErrorCodes.CheckIncomplete, result.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_mode_without_token_is_E390()
    {
        _repo.Tag(Tag);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exit = await RegistryCliApp.RunAsync(
            ["publish", "--repo", _repo.Repo.Root, "--tag", Tag, "--github", "example-org/skillhub", "--secrets-report", _repo.EmptyReport],
            stdout, stderr, dependencies: new RegistryDependencies(() => new FakePackageRegistryHandler(), new ImmediateTimeProvider(), _ => null));
        Assert.Equal(RegistryExitCodes.UsageError, exit);
        Assert.Contains(ErrorCodes.RegistryUsageError, stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("GITHUB_TOKEN", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Skip_secrets_requires_dry_run()
    {
        _repo.Tag(Tag);
        var result = await RegistryCliRunner.RunInProcessAsync(new FakePackageRegistryHandler(),
            "publish", "--repo", _repo.Repo.Root, "--tag", Tag, "--github", "example-org/skillhub", "--skip-secrets");
        Assert.Equal(RegistryExitCodes.UsageError, result.ExitCode);
    }

    [Fact]
    public async Task Step_summary_gets_publish_record()
    {
        _repo.Tag(Tag);
        var summary = _repo.Sibling("summary.md");
        try
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var env = new Dictionary<string, string> { ["GITHUB_STEP_SUMMARY"] = summary, ["GITHUB_ACTOR"] = "octocat" };
            var exit = await RegistryCliApp.RunAsync(_repo.PublishArgs(Tag), stdout, stderr,
                dependencies: new RegistryDependencies(() => new FakePackageRegistryHandler(), new ImmediateTimeProvider(), n => env.GetValueOrDefault(n)));
            Assert.Equal(0, exit);
            var text = File.ReadAllText(summary, Encoding.UTF8);
            Assert.Contains("pr-check@1.0.0", text, StringComparison.Ordinal);
            Assert.Contains("octocat", text, StringComparison.Ordinal);
            Assert.Contains(_repo.Record(Tag).Packages[0].Sha256, text, StringComparison.Ordinal);
            Assert.Equal("octocat", _repo.Record(Tag).PublishedBy);
        }
        finally
        {
            File.Delete(summary);
        }
    }

    private async Task<PublishResult> RunUseCase(IReleaseStore releases)
    {
        var git = new GitCli(_repo.Repo.Root);
        var gate = new GateUseCase(git, new FileSkillDocumentReader(), new ExceptionListReader(), new NoPackages());
        var secrets = await GitleaksReportReader.ReadAsync([_repo.EmptyReport], CancellationToken.None);
        return await new PublishUseCase(git, gate, new ConverterAdapter(git), releases, _repo.IndexStore, TimeProvider.System, "0.1.0")
            .RunAsync(new PublishRequest(Tag, secrets, "local", TimeSpan.FromMinutes(1)), CancellationToken.None);
    }

    private sealed class NoPackages : IPackageRegistry
    {
        public Task<PackageLookupResult> LookupAsync(PackageEcosystem ecosystem, string name, string version, CancellationToken cancellationToken) =>
            Task.FromResult<PackageLookupResult>(new PackageLookupResult.Found("MIT"));
    }

    /// <summary>上傳第一份 zip 後失敗（quickstart §5「上傳後模擬失敗」）。</summary>
    private sealed class FailingUploadStore(IReleaseStore inner) : IReleaseStore
    {
        private int _uploads;

        public string PackageUrlBase => inner.PackageUrlBase;

        public Task<StoredRelease?> GetAsync(string tag, CancellationToken cancellationToken) => inner.GetAsync(tag, cancellationToken);

        public Task<IReadOnlyList<byte[]>> ReadPublishedRecordsAsync(CancellationToken cancellationToken) => inner.ReadPublishedRecordsAsync(cancellationToken);

        public Task CreateOrResetDraftAsync(string tag, string commit, bool prerelease, CancellationToken cancellationToken) => inner.CreateOrResetDraftAsync(tag, commit, prerelease, cancellationToken);

        public Task UploadAsync(string tag, string assetName, byte[] content, CancellationToken cancellationToken) =>
            ++_uploads > 1 ? throw new RegistryStoreException("模擬上傳失敗") : inner.UploadAsync(tag, assetName, content, cancellationToken);

        public Task<byte[]?> DownloadAsync(string tag, string assetName, CancellationToken cancellationToken) => inner.DownloadAsync(tag, assetName, cancellationToken);

        public Task PublishAsync(string tag, CancellationToken cancellationToken) => inner.PublishAsync(tag, cancellationToken);

        public Task RevertToDraftAsync(string tag, CancellationToken cancellationToken) => inner.RevertToDraftAsync(tag, cancellationToken);

        public Task DeleteDraftAsync(string tag, CancellationToken cancellationToken) => inner.DeleteDraftAsync(tag, cancellationToken);
    }
}

// T086：同一 Skill 版本在兩個獨立 store 各發佈一次，所有 sha256 相同（SC-004）
public sealed class DeterministicPackageTests
{
    [Fact]
    public async Task Two_independent_publishes_give_identical_packages()
    {
        using var first = new PublishRepo("pr-check", "gherkin-to-tests");
        using var second = new PublishRepo("pr-check", "gherkin-to-tests");
        first.Tag("pr-check@1.0.0");
        second.Tag("pr-check@1.0.0");

        Assert.Equal(0, (await first.PublishAsync("pr-check@1.0.0")).ExitCode);
        Assert.Equal(0, (await second.PublishAsync("pr-check@1.0.0")).ExitCode);

        Assert.Equal(first.Record("pr-check@1.0.0").Packages, second.Record("pr-check@1.0.0").Packages);
        foreach (var package in first.Record("pr-check@1.0.0").Packages)
        {
            Assert.Equal(
                File.ReadAllBytes(Path.Combine(first.ReleaseDirectory("pr-check@1.0.0"), package.File)),
                File.ReadAllBytes(Path.Combine(second.ReleaseDirectory("pr-check@1.0.0"), package.File)));
        }
    }
}
