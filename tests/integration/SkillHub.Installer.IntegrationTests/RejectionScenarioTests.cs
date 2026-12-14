using System.Net;
using System.Text;
using System.Text.Json;
using SkillHub.Domain.Model;
using SkillHub.Infrastructure.Installer;
using SkillHub.Installer.IntegrationTests.Support;

namespace SkillHub.Installer.IntegrationTests;

/// <summary>
/// T042：US2-AS1～AS8；T043：SC-002 其餘情境。每個拒絕都以 <see cref="RepoSnapshot"/> 比對前後（專案沒有新增或變動的檔案），
/// 沒有殘留交易資料夾，並寫入失敗的稽核紀錄（T049）。
/// </summary>
public sealed class RejectionScenarioTests : IDisposable
{
    private static readonly CliTarget[] All = [CliTarget.Claude, CliTarget.Codex, CliTarget.Antigravity];
    private readonly TempGitRepo _repo = new();
    private readonly TestRegistry _registry = new();
    private readonly InstallerHost _host;

    public RejectionScenarioTests() => _host = new InstallerHost(_registry.Http);

    public void Dispose()
    {
        _host.Dispose();
        _repo.Dispose();
    }

    private async Task<CliRun> RunJson(params string[] args)
    {
        var run = await _host.RunAsync(_repo.Root, [.. args, "--format", "json"]);
        MiniJsonSchema.InstallerResult.AssertValid(run.Stdout);
        Assert.Equal(run.ExitCode, run.Json.GetProperty("exitCode").GetInt32());
        return run;
    }

    /// <summary>執行並確認：結束碼、錯誤碼、專案逐位元不變、沒有交易殘留、稽核有失敗紀錄。</summary>
    private async Task<CliRun> AssertRejected(int exitCode, string code, params string[] args)
    {
        var before = RepoSnapshot.Take(_repo.Root);
        var auditBefore = _host.AuditLines().Count;

        var run = await RunJson(args);

        Assert.Equal(exitCode, run.ExitCode);
        Assert.Contains(code, run.ErrorCodes);
        RepoSnapshot.Take(_repo.Root).AssertSameAs(before);
        RepoSnapshot.AssertNoTransactions(_repo.GitDir);
        var audit = _host.AuditLines().Skip(auditBefore).Select(l => JsonDocument.Parse(l).RootElement).ToList();
        Assert.NotEmpty(audit);
        Assert.Contains(audit, e => e.GetProperty("result").GetString() == "failed" && e.GetProperty("code").GetString() == code);
        return run;
    }

    private static string Messages(CliRun run) =>
        string.Join("\n", run.Json.GetProperty("errors").EnumerateArray()
            .Concat(run.Json.GetProperty("results").EnumerateArray().SelectMany(r => r.GetProperty("errors").EnumerateArray()))
            .Select(e => e.GetProperty("message").GetString()));

    // ---- US2-AS1：sha256 不符 ----

    [Fact]
    public async Task AS1_sha256_mismatch_is_rejected_without_writing()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        var url = TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude);
        var tampered = (byte[])_registry.Packages[url].Clone();
        tampered[^1] ^= 0xFF;
        _registry.Http.Serve(url, tampered);

        var run = await AssertRejected(3, "SH-E003", "install", "pr-check", "--target", "claude");

        Assert.Contains("sha256", Messages(run), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_host.Home, "cache")) && Directory.GetFiles(Path.Combine(_host.Home, "cache"), "*.zip", SearchOption.AllDirectories).Length > 0, "竄改的套件不可寫入快取");
    }

    // ---- US2-AS2：非允許來源 ----

    [Fact]
    public async Task AS2_registry_not_in_allowlist_is_rejected_without_connecting()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();

        await AssertRejected(4, "SH-E004", "install", "pr-check", "--target", "claude", "--registry", "contoso-internal");

        Assert.Empty(_registry.Http.Requests);
    }

    [Fact]
    public async Task AS2_package_outside_registry_prefix_is_rejected_without_connecting_to_it()
    {
        _registry.Http.Serve(TestRegistry.IndexUrl, BuildIndexWithForeignUrl());

        var run = await AssertRejected(4, "SH-E004", "install", "pr-check", "--target", "claude");

        Assert.DoesNotContain(_registry.Http.Requests, r => r.Host == "downloads.example.net");
        Assert.Contains("downloads.example.net", Messages(run), StringComparison.Ordinal);
        Assert.DoesNotContain("sig=", Messages(run), StringComparison.Ordinal);
    }

    private byte[] BuildIndexWithForeignUrl()
    {
        var foreign = new IndexBuilder();
        var zip = PackageBuilder.Build("pr-check", "pr-check", CliTarget.Claude);
        foreign.AddVersion("pr-check", "1.2.0", [CliTarget.Claude]).Packages
            .Add(new IndexBuilder.PackageSpec(CliTarget.Claude, "https://downloads.example.net/pr-check-1.2.0-claude.zip?sig=not-a-real-signature", IndexBuilder.Sha256(zip), zip.Length));
        _registry.Http.Serve("https://downloads.example.net/pr-check-1.2.0-claude.zip?sig=not-a-real-signature", zip);
        return foreign.Build();
    }

    [Theory]
    [InlineData("../../../attacker/evil/releases/download/v1/pr-check-1.2.0-claude.zip")]
    [InlineData("%2e%2e/%2e%2e/%2e%2e/attacker/evil/releases/download/v1/pr-check-1.2.0-claude.zip")]
    public async Task AS2_package_url_escaping_the_prefix_with_dot_segments_is_e004(string suffix)
    {
        // QA R1：字串上以 packageUrlPrefix 開頭，但正規化後是同一主機上的其他 repo（FR-007a）
        var zip = PackageBuilder.Build("pr-check", "pr-check", CliTarget.Claude);
        var index = new IndexBuilder();
        index.AddVersion("pr-check", "1.2.0", [CliTarget.Claude]).Packages
            .Add(new IndexBuilder.PackageSpec(CliTarget.Claude, TestRegistry.DownloadPrefix + suffix, IndexBuilder.Sha256(zip), zip.Length));
        _registry.Http.Serve(TestRegistry.IndexUrl, index.Build());
        _registry.Http.Serve("https://github.com/attacker/evil/releases/download/v1/pr-check-1.2.0-claude.zip", zip);

        await AssertRejected(4, "SH-E004", "install", "pr-check", "--target", "claude");

        Assert.DoesNotContain(_registry.Http.Requests, r => r.Url.Contains("attacker", StringComparison.Ordinal) || r.Url.Contains("%2e", StringComparison.OrdinalIgnoreCase));
        Assert.Single(_registry.Http.Requests);
    }

    [Fact]
    public async Task Unexpected_error_with_json_format_writes_top_level_e199()
    {
        // QA R3：contracts/error-codes.md §2 頂層錯誤含 SH-E199（結束碼 70）
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _host.DecorateFileSystem = fs => new ThrowingFileSystem(fs);

        foreach (var flag in new[] { "--format", "--ci" })
        {
            var args = flag == "--ci" ? new[] { "install", "pr-check", "--target", "claude", "--ci" } : ["install", "pr-check", "--target", "claude", "--format", "json"];
            var run = await _host.RunAsync(_repo.Root, args);

            Assert.Equal(70, run.ExitCode);
            MiniJsonSchema.InstallerResult.AssertValid(run.Stdout);
            Assert.Equal(70, run.Json.GetProperty("exitCode").GetInt32());
            Assert.Equal(flag == "--ci" ? "ci" : "normal", run.Json.GetProperty("mode").GetString());
            Assert.Equal(["SH-E199"], run.ErrorCodes);
            Assert.Empty(run.Json.GetProperty("results").EnumerateArray());
            Assert.Contains("SH-E199", run.Stderr, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Unexpected_error_in_text_format_only_writes_stderr()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _host.DecorateFileSystem = fs => new ThrowingFileSystem(fs);

        var run = await _host.RunAsync(_repo.Root, "install", "pr-check", "--target", "claude");

        Assert.Equal(70, run.ExitCode);
        Assert.Equal("", run.Stdout);
        Assert.Contains("SH-E199", run.Stderr, StringComparison.Ordinal);
    }

    /// <summary>讀檔時擲出非預期的例外（不是 I/O 錯誤），模擬程式缺陷。</summary>
    private sealed class ThrowingFileSystem(SkillHub.Application.Installer.Ports.IProjectFileSystem inner) : SkillHub.Application.Installer.Ports.IProjectFileSystem
    {
        public bool FileExists(string path) => inner.FileExists(path);

        public bool DirectoryExists(string path) => inner.DirectoryExists(path);

        public Task<byte[]?> ReadAllBytesAsync(string path, CancellationToken cancellationToken) => throw new InvalidOperationException("模擬程式缺陷");

        public Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken) => inner.WriteAllBytesAsync(path, content, cancellationToken);

        public void MoveFile(string source, string destination, bool overwrite) => inner.MoveFile(source, destination, overwrite);

        public void DeleteFile(string path) => inner.DeleteFile(path);

        public void CreateDirectory(string path) => inner.CreateDirectory(path);

        public void DeleteEmptyDirectory(string path) => inner.DeleteEmptyDirectory(path);

        public void DeleteDirectoryTree(string path) => inner.DeleteDirectoryTree(path);

        public IReadOnlyList<string> ListEntries(string path) => inner.ListEntries(path);

        public IReadOnlyList<string> GetDirectories(string path, string searchPattern) => inner.GetDirectories(path, searchPattern);

        public bool IsLink(string path) => inner.IsLink(path);
    }

    [Fact]
    public async Task AS2_redirect_to_disallowed_host_is_rejected_before_the_request()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        var url = TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude);
        _registry.Http.Redirect(url, "https://release-assets.example.net/asset?sig=not-a-real-signature");

        var run = await AssertRejected(4, "SH-E004", "install", "pr-check", "--target", "claude");

        Assert.DoesNotContain(_registry.Http.Requests, r => r.Host == "release-assets.example.net");
        Assert.DoesNotContain("sig=", run.Stdout, StringComparison.Ordinal);
    }

    // ---- US2-AS3：不支援的 CLI ----

    [Fact]
    public async Task AS3_unsupported_cli_lists_supported_clis()
    {
        _registry.Publish("pr-check", "1.2.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();

        var run = await AssertRejected(2, "SH-E002", "install", "pr-check", "--target", "codex");

        var message = Messages(run);
        Assert.Contains("claude", message, StringComparison.Ordinal);
        Assert.Contains("antigravity", message, StringComparison.Ordinal);
    }

    // ---- US2-AS4：已下架 ----

    [Fact]
    public async Task AS4_deprecated_version_is_rejected_with_reason()
    {
        _registry.Publish("pr-check", "1.2.0", All)
            .Publish("pr-check", "1.3.0", All, deprecated: true, reason: "腳本會刪除錯誤的暫存資料夾，請改用 1.2.0")
            .ServeIndex();

        var run = await AssertRejected(1, "SH-E007", "install", "pr-check@1.3.0", "--target", "claude");

        Assert.Contains("腳本會刪除錯誤的暫存資料夾", Messages(run), StringComparison.Ordinal);
        Assert.DoesNotContain(_registry.Http.Requests, r => r.Url.Contains("1.3.0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AS4_without_version_skips_deprecated()
    {
        _registry.Publish("pr-check", "1.2.0", All)
            .Publish("pr-check", "1.3.0", All, deprecated: true, reason: "壞掉了")
            .ServeIndex();

        var run = await RunJson("install", "pr-check", "--target", "claude");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("1.2.0", run.Json.GetProperty("results").EnumerateArray().Single().GetProperty("toVersion").GetString());
    }

    // ---- US2-AS5：非 SkillHub 檔案衝突 ----

    [Fact]
    public async Task AS5_existing_unmanaged_files_conflict_and_are_all_listed()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _repo.Write(".claude/skills/pr-check/SKILL.md", "我自己的檔案\n");
        _repo.Write(".claude/skills/pr-check/scripts/check.ps1", "Write-Host mine\n");

        var run = await AssertRejected(5, "SH-E005", "install", "pr-check", "--target", "claude");

        var error = run.Json.GetProperty("results").EnumerateArray().Single().GetProperty("errors").EnumerateArray().Single();
        Assert.Equal(
            [".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1"],
            error.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        Assert.False(_repo.Exists("skillhub.lock.json"));
    }

    [Fact]
    public async Task AS5_force_overwrites_and_lists_overwritten_files()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _repo.Write(".claude/skills/pr-check/SKILL.md", "我自己的檔案\n");

        var run = await RunJson("install", "pr-check", "--target", "claude", "--force");

        Assert.Equal(0, run.ExitCode);
        var warning = run.Json.GetProperty("results").EnumerateArray().Single().GetProperty("warnings").EnumerateArray().Single(w => w.GetProperty("code").GetString() == "SH-W010");
        Assert.Equal([".claude/skills/pr-check/SKILL.md"], warning.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        var expected = PackageBuilder.SnapshotFiles("pr-check", "pr-check", CliTarget.Claude).Single(f => f.Path == ".claude/skills/pr-check/SKILL.md").Content;
        Assert.Equal(expected, _repo.Read(".claude/skills/pr-check/SKILL.md"));
        var audit = JsonDocument.Parse(_host.AuditLines().Single()).RootElement;
        Assert.True(audit.GetProperty("force").GetBoolean());
    }

    // ---- US2-AS6：寫入中途失敗 ----

    [Fact]
    public async Task AS6_write_failure_rolls_back_and_keeps_lock_file()
    {
        _registry.Publish("log-redact", "1.0.0", All).Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await RunJson("install", "log-redact", "--target", "claude")).ExitCode);
        var lockBefore = _repo.Read("skillhub.lock.json");
        FailingFileSystem? failing = null;
        _host.DecorateFileSystem = fs => failing = new FailingFileSystem(fs, _repo.Root, failAt: 2);

        var run = await AssertRejected(9, "SH-E019", "install", "pr-check", "--target", "claude");

        Assert.True(failing!.Failed, "應該在第二個檔案時失敗");
        Assert.Equal(lockBefore, _repo.Read("skillhub.lock.json"));
        Assert.Contains("恢復", Messages(run), StringComparison.Ordinal);
    }

    // ---- US2-AS7：專案設定不能擴增允許清單 ----

    [Fact]
    public async Task AS7_project_config_cannot_add_registries()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _repo.Write(".skillhub/config.json", """
            {
              "registry": "outside",
              "registries": [
                { "name": "outside", "indexUrl": "https://registry.example.net/registry-index/index.json" }
              ]
            }
            """);

        var run = await AssertRejected(4, "SH-E004", "install", "pr-check", "--target", "claude");

        Assert.Contains("SH-W007", run.WarningCodes);
        Assert.Empty(_registry.Http.Requests);
    }

    // ---- US2-AS8：套件越界、符號連結、大小不符 ----

    [Theory]
    [InlineData(".claude/skills/pr-check/../../../escaped-by-dotdot.txt", 0)]
    [InlineData("/tmp/escaped-absolute.txt", 0)]
    [InlineData("C:/escaped-drive.txt", 0)]
    [InlineData(".claude/skills/pr-check/link", 0xA1FF)]
    [InlineData(".claude/settings.json", 0)]
    public async Task AS8_package_with_disallowed_entry_is_rejected(string entry, int unixMode)
    {
        _registry.Publish("pr-check", "1.2.0", [CliTarget.Claude], package: cli => PackageBuilder.WithExtra("pr-check", "pr-check", cli, entry, "escaped", unixMode)).ServeIndex();
        var parent = Directory.GetParent(_repo.Root)!.FullName;
        var outsideBefore = Directory.GetFiles(parent, "escaped-*").Length;

        await AssertRejected(3, "SH-E003", "install", "pr-check", "--target", "claude");

        Assert.Equal(outsideBefore, Directory.GetFiles(parent, "escaped-*").Length);
    }

    [Fact]
    public async Task AS8_download_larger_than_recorded_size_is_rejected()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        var url = TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude);
        _registry.Http.Serve(url, [.. _registry.Packages[url], 0]);

        await AssertRejected(3, "SH-E003", "install", "pr-check", "--target", "claude");
    }

    [Fact]
    public async Task AS8_download_smaller_than_recorded_size_is_rejected()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        var url = TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude);
        _registry.Http.Serve(url, _registry.Packages[url][..^1]);

        await AssertRejected(3, "SH-E003", "install", "pr-check", "--target", "claude");
    }

    // ---- T043：SC-002 其餘 ----

    [Fact]
    public async Task Skill_not_found_changes_nothing()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();

        await AssertRejected(1, "SH-E001", "install", "pr-chek", "--target", "claude");
    }

    [Fact]
    public async Task Network_timeout_retries_three_times_then_e006()
    {
        _registry.Http.Timeout(TestRegistry.IndexUrl);
        var time = (InstantTimeProvider)_host.Time;

        var run = await AssertRejected(6, "SH-E006", "install", "pr-check", "--target", "claude");

        Assert.Equal(4, _registry.Http.CountFor(TestRegistry.IndexUrl));
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], time.Delays.Where(d => d >= TimeSpan.FromSeconds(1) && d < TimeSpan.FromSeconds(10)));
        Assert.Contains("已重試 3 次", Messages(run), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Write_lock_held_by_another_command_times_out_with_e018()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        using var held = await new FileWriteLock(TimeProvider.System).TryAcquireAsync(_repo.GitDir, CancellationToken.None);
        Assert.NotNull(held);

        await AssertRejected(9, "SH-E018", "install", "pr-check", "--target", "claude");
    }

    [Fact]
    public async Task Corrupt_lock_file_is_e015_and_not_overwritten()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _repo.Write("skillhub.lock.json", "{ \"lockVersion\": \"1.0\", \"skills\": [ ");

        await AssertRejected(8, "SH-E015", "install", "pr-check", "--target", "claude");
    }

    [Fact]
    public async Task Lock_file_recording_files_outside_the_skill_folder_is_e015()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await RunJson("install", "pr-check", "--target", "claude")).ExitCode);
        var text = _repo.ReadText("skillhub.lock.json").Replace(".claude/skills/pr-check/scripts/check.ps1", ".github/workflows/ci.yml", StringComparison.Ordinal);
        _repo.Write("skillhub.lock.json", text);

        await AssertRejected(8, "SH-E015", "install", "pr-check", "--target", "claude");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("schema-2.0")]
    public async Task Invalid_index_is_e017_and_does_not_replace_valid_cache(string kind)
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        Assert.Equal(0, (await RunJson("install", "pr-check", "--target", "claude")).ExitCode);
        var cached = Directory.GetFiles(Path.Combine(_host.Home, "cache"), "index.json", SearchOption.AllDirectories).Single();
        var cacheBefore = File.ReadAllBytes(cached);
        if (kind == "not json")
        {
            _registry.Http.Serve(TestRegistry.IndexUrl, Encoding.UTF8.GetBytes("{ not json"));
        }
        else
        {
            _registry.ServeIndex(schemaVersion: "2.0");
        }

        await AssertRejected(3, "SH-E017", "install", "pr-check", "--target", "codex");

        Assert.Equal(cacheBefore, File.ReadAllBytes(cached));
    }

    [Fact]
    public async Task Broken_agents_md_block_is_e016()
    {
        _registry.Publish("pr-check", "1.2.0", All).ServeIndex();
        _repo.Write("AGENTS.md", "# 專案\n\n<!-- skillhub:pr-check -->\n舊內容，沒有結束標記\n");

        await AssertRejected(8, "SH-E016", "install", "pr-check", "--target", "codex", "--codex-mode", "agents-md");
    }

    [Fact]
    public async Task Index_401_hints_that_private_registry_needs_credentials()
    {
        _registry.Http.Status(TestRegistry.IndexUrl, HttpStatusCode.Unauthorized);

        var run = await AssertRejected(6, "SH-E006", "install", "pr-check", "--target", "claude");

        Assert.Contains("GitHub 憑證", Messages(run), StringComparison.Ordinal);
        Assert.Equal(1, _registry.Http.CountFor(TestRegistry.IndexUrl));
    }

    [Fact]
    public async Task Several_errors_use_the_exit_code_priority()
    {
        // claude：衝突（5）；codex：不支援（2）→ 依優先順序 70>4>3>9>8>5>7>2>1>6 取 5
        _registry.Publish("pr-check", "1.2.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();
        _repo.Write(".claude/skills/pr-check/SKILL.md", "我自己的檔案\n");

        var run = await AssertRejected(5, "SH-E005", "install", "pr-check", "--target", "claude,codex");

        Assert.Contains("SH-E002", run.ErrorCodes);
    }

    [Fact]
    public async Task Integrity_failure_outranks_unsupported_cli()
    {
        // claude：sha256 不符（3）；codex：不支援（2）→ 3
        _registry.Publish("pr-check", "1.2.0", [CliTarget.Claude, CliTarget.Antigravity]).ServeIndex();
        var url = TestRegistry.PackageUrl("pr-check", "1.2.0", CliTarget.Claude);
        var tampered = (byte[])_registry.Packages[url].Clone();
        tampered[^1] ^= 0xFF;
        _registry.Http.Serve(url, tampered);

        var run = await AssertRejected(3, "SH-E003", "install", "pr-check", "--target", "claude,codex");

        Assert.Contains("SH-E002", run.ErrorCodes);
    }
}
