using System.Text.Json;
using SkillHub.AcceptanceTests.Support;

namespace SkillHub.AcceptanceTests;

/// <summary>
/// 對應 contracts/cli-validate.md、contracts/validation-result.schema.json、
/// FR-005 資安紅線、FR-010 文件範例、SC-001 種子樣本與 SC-005 效能門檻。
/// </summary>
public sealed class ContractsAndNonFunctionalTests
{
    [Fact]
    public async Task Contract_CliArguments_HelpVersionAndErrorsSH_E190Exit64()
    {
        using var ws = new TempAcceptanceWorkspace();

        var help = await AcceptanceCli.RunAsync(ws.RootPath, "--help");
        Assert.Equal(0, help.ExitCode);
        Assert.Contains("validate", help.Stdout);

        var ver = await AcceptanceCli.RunAsync(ws.RootPath, "--version");
        Assert.Equal(0, ver.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(ver.Stdout));

        var badInvocations = new[]
        {
            new[] { "validate" },
            new[] { "validate", "a", "b" },
            new[] { "validate", "a", "--unknown-flag" },
            new[] { "validate", "a", "--format", "xml" },
        };

        foreach (var args in badInvocations)
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, args);
            Assert.Equal(64, res.ExitCode);
            Assert.True(string.IsNullOrEmpty(res.Stdout), $"參數錯誤時 stdout 必須為空，實際：{res.Stdout}");
            Assert.Contains("SH-E190", res.Stderr);
        }
    }

    [Fact]
    public async Task Contract_CiOverridesFormatText_AndJsonConformsToSchema()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("z-minimal", """
            ---
            name: z-minimal
            version: 1.0.0
            description: 省略選填欄位的最小合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);
        ws.WriteSkill("a-first", """
            ---
            name: a-first
            version: 1.0.0
            description: 測試中文不跳脫與序數排序
            owner: "@example-org/qa-team"
            targets: [antigravity]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ".", "--format", "text", "--ci");
        Assert.Equal(0, res.ExitCode);

        // UTF-8 無 BOM、結尾一個換行、無 ANSI 色碼、中文不跳脫
        Assert.False(
            res.StdoutBytes.Length >= 3 &&
            res.StdoutBytes[0] == 0xEF && res.StdoutBytes[1] == 0xBB && res.StdoutBytes[2] == 0xBF,
            "JSON stdout 不得含 UTF-8 BOM");
        Assert.EndsWith("\n", res.Stdout);
        Assert.DoesNotContain("\u001b[", res.Stdout, StringComparison.Ordinal);
        Assert.Contains("測試中文不跳脫與序數排序", res.Stdout);

        using var doc = AcceptanceCli.ParseJson(res);
        var root = doc.RootElement;
        Assert.Equal("1.0", root.GetProperty("schemaVersion").GetString());
        Assert.Equal("skillhub", root.GetProperty("tool").GetProperty("name").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("tool").GetProperty("version").GetString()));
        Assert.Equal("ci", root.GetProperty("mode").GetString());
        Assert.True(root.GetProperty("passed").GetBoolean());

        var summary = root.GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("total").GetInt32());
        Assert.Equal(2, summary.GetProperty("passed").GetInt32());
        Assert.Equal(0, summary.GetProperty("failed").GetInt32());
        Assert.Equal(0, summary.GetProperty("errors").GetInt32());
        Assert.Equal(0, summary.GetProperty("warnings").GetInt32());

        var results = root.GetProperty("results");
        Assert.Equal(2, results.GetArrayLength());
        Assert.Equal("a-first/SKILL.md", results[0].GetProperty("path").GetString());
        Assert.Equal("z-minimal/SKILL.md", results[1].GetProperty("path").GetString());

        // 省略選填欄位時仍須輸出 minCli: {} 與 scripts: [] 以符合 validation-result.schema.json
        var minimalSkill = results[1].GetProperty("skill");
        Assert.Equal(JsonValueKind.Object, minimalSkill.GetProperty("minCli").ValueKind);
        Assert.Empty(minimalSkill.GetProperty("minCli").EnumerateObject());
        Assert.Equal(JsonValueKind.Array, minimalSkill.GetProperty("scripts").ValueKind);
        Assert.Equal(0, minimalSkill.GetProperty("scripts").GetArrayLength());
    }

    [Fact]
    public async Task Contract_DirectoryScan_IgnoresExcludedDirsAndSupportsDraftSingleFile()
    {
        using var ws = new TempAcceptanceWorkspace();
        const string validSkill = """
            ---
            name: valid-one
            version: 1.0.0
            description: 合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """;

        ws.WriteSkill("real-skill", validSkill);
        // 放在應略過目錄中的壞 Skill 不應被掃到
        foreach (var ignored in new[] { ".git", "bin", "obj", "node_modules" })
        {
            ws.WriteSkill($"{ignored}/bad-ignored", "NOT VALID FRONTMATTER");
        }

        var dirRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ".", "--ci");
        Assert.Equal(0, dirRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(dirRes))
        {
            Assert.Equal(1, doc.RootElement.GetProperty("summary").GetProperty("total").GetInt32());
            Assert.Equal("real-skill/SKILL.md", doc.RootElement.GetProperty("results")[0].GetProperty("path").GetString());
        }

        // 單檔模式允許非 SKILL.md 檔名（草稿）
        var draftPath = ws.WriteFile("drafts/my-draft.md", validSkill);
        var draftRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", draftPath, "--ci");
        Assert.Equal(0, draftRes.ExitCode);
    }

    [Fact]
    public async Task Contract_StderrIsolation_VerboseLogsStayOnStderrAndNeverLeakBody()
    {
        using var ws = new TempAcceptanceWorkspace();
        const string bodySentinel = "QA_SECRET_SENTINEL_NEVER_LOG_987654";
        ws.WriteSkill("log-check", $"""
            ---
            name: log-check
            version: 1.0.0
            description: 檢查 verbose 日誌不外洩內文
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容含機敏哨兵：{bodySentinel}
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "log-check", "--ci", "--verbose");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res); // stdout 必須仍是純 JSON
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
        Assert.DoesNotContain(bodySentinel, res.Stderr);
        Assert.DoesNotContain(bodySentinel, res.Stdout);
    }

    [Fact]
    public async Task FR005_Security_ValidationNeverExecutesAttachedScripts()
    {
        using var ws = new TempAcceptanceWorkspace();
        var canaryPath = Path.Combine(ws.RootPath, "CANARY_EXECUTED.txt");
        ws.WriteSkill("script-canary", """
            ---
            name: script-canary
            version: 1.0.0
            description: 確認驗證過程絕不執行附帶腳本
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts: [scripts/canary.ps1, scripts/canary.cmd]
            ---
            指令內容。
            """);
        ws.WriteFile("script-canary/scripts/canary.ps1", $"Set-Content -Path '{canaryPath}' -Value 'EXECUTED'");
        ws.WriteFile("script-canary/scripts/canary.cmd", $"echo EXECUTED > \"{canaryPath}\"");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "script-canary", "--ci");
        Assert.Equal(0, res.ExitCode);
        Assert.False(File.Exists(canaryPath), "格式驗證不得執行附帶腳本！");
    }

    [Fact]
    public async Task FR010_AuthorFormatDocAndFullExample_ExistAndPassValidation()
    {
        var formatDocPath = Path.Combine(AcceptanceCli.RepoRoot, "specs", "001-skill-format", "contracts", "skill-format.md");
        Assert.True(File.Exists(formatDocPath), "缺少 FR-010 格式說明文件");
        Assert.True(new FileInfo(formatDocPath).Length > 0);

        var exampleDir = Path.Combine(AcceptanceCli.RepoRoot, "examples", "skill-format", "full-example");
        var res = await AcceptanceCli.RunAsync(AcceptanceCli.RepoRoot, "validate", exampleDir, "--ci");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var skill = doc.RootElement.GetProperty("results")[0].GetProperty("skill");
        Assert.True(skill.GetProperty("minCli").EnumerateObject().Any(), "完整範例須包含 min_cli");
        Assert.True(skill.GetProperty("scripts").GetArrayLength() > 0, "完整範例須包含 scripts");
    }

    [Fact]
    public async Task SC001_ThreeIndependentSeedSkillSamples_AllPassValidation()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("pr-check", """
            ---
            name: pr-check
            version: 1.0.0
            description: 提交 PR 前執行編譯、測試與資安自檢
            owner: "@example-org/dev-team"
            targets: [claude, codex, antigravity]
            min_cli: { claude: "2.0", codex: "0.40", antigravity: "1.2" }
            scripts: [scripts/check.ps1]
            ---
            # PR 自檢
            執行編譯與單元測試。
            """);
        ws.WriteFile("pr-check/scripts/check.ps1", "Write-Output 'fake check'");

        ws.WriteSkill("gherkin-to-tests", """
            ---
            name: gherkin-to-tests
            version: 1.0.0
            description: 將 Gherkin 驗收條件轉換為 xUnit 測試骨架
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            ---
            # Gherkin 轉測試
            依 Given/When/Then 產生測試案例。
            """);

        ws.WriteSkill("log-redact", """
            ---
            name: log-redact
            version: 1.0.0
            description: 將 Log 與 SQL 內的敏感資訊去識別化
            owner: "@example-org/sec-team"
            targets: [claude, codex, antigravity]
            ---
            # Log 去識別化
            遮罩連線字串、Token 與個資。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ".", "--ci");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
        var summary = doc.RootElement.GetProperty("summary");
        Assert.Equal(3, summary.GetProperty("total").GetInt32());
        Assert.Equal(3, summary.GetProperty("passed").GetInt32());
        Assert.Equal(0, summary.GetProperty("failed").GetInt32());
    }

    [Fact]
    public async Task SC005_SingleSkillValidationPerformance_MedianUnderOneSecond()
    {
        var exampleDir = Path.Combine(AcceptanceCli.RepoRoot, "examples", "skill-format", "full-example");

        // 暖機 1 次
        var warmup = await AcceptanceCli.RunAsync(AcceptanceCli.RepoRoot, "validate", exampleDir);
        Assert.Equal(0, warmup.ExitCode);

        var samples = new List<long>(3);
        for (var i = 0; i < 3; i++)
        {
            var run = await AcceptanceCli.RunAsync(AcceptanceCli.RepoRoot, "validate", exampleDir);
            Assert.Equal(0, run.ExitCode);
            samples.Add(run.ElapsedMs);
        }

        samples.Sort();
        var medianMs = samples[1];
        Assert.True(medianMs < 1000, $"SC-005 失敗：單一 Skill 驗證中位數耗時 {medianMs} ms >= 1000 ms（樣本：{string.Join(", ", samples)} ms）");
    }
}
