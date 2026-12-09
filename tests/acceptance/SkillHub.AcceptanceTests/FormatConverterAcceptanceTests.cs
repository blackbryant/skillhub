using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkillHub.AcceptanceTests.Support;

namespace SkillHub.AcceptanceTests;

/// <summary>
/// 對應 specs/002-format-converter/spec.md（US1–US3、Edge Cases、FR-001–FR-014、SC-001–SC-005）
/// 與 contracts/{cli-convert, output-formats, cli-syntax, error-codes, conversion-result.schema.json} 之 QA 黑箱驗收測試。
/// 僅透過真實 skillhub.dll 子程序執行，不引用 src/ 內部實作。
/// </summary>
public sealed class FormatConverterAcceptanceTests
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    private static string IntegrationTestsRoot =>
        Path.Combine(AcceptanceCli.RepoRoot, "tests", "integration", "SkillHub.IntegrationTests");

    private static string ConvertFixturePath(string name) =>
        Path.Combine(IntegrationTestsRoot, "Fixtures", "convert", name);

    private static string SeedFixturePath(string name) =>
        Path.Combine(IntegrationTestsRoot, "Fixtures", "seed", name);

    private static string InvalidFixturesRoot =>
        Path.Combine(IntegrationTestsRoot, "Fixtures", "invalid");

    private static string SnapshotPath(string name) =>
        Path.Combine(IntegrationTestsRoot, "Snapshots", "convert", name);

    private static string FullExamplePath =>
        Path.Combine(AcceptanceCli.RepoRoot, "examples", "skill-format", "full-example");

    // -------------------------------------------------------------------------
    // US1: 一份來源，產生三種 CLI 的輸出 (Priority: P1)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("full-example", true, new[] { "claude", "codex", "antigravity" }, true)]
    [InlineData("pr-check", false, new[] { "claude", "codex", "antigravity" }, true)]
    [InlineData("gherkin-to-tests", false, new[] { "claude", "codex", "antigravity" }, false)]
    [InlineData("log-redact", false, new[] { "claude", "antigravity" }, false)]
    public async Task Conv_US1_AS1_SC001_FullExampleAndSeeds_ConvertAllDeclaredTargetsAndMatchSnapshots(
        string sampleName,
        bool isFullExample,
        string[] expectedTargets,
        bool expectsScriptWarning)
    {
        using var ws = new TempAcceptanceWorkspace();
        var sourceDir = isFullExample ? FullExamplePath : SeedFixturePath(sampleName);
        var outDir = Path.Combine(ws.RootPath, "out");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", sourceDir, "--out", outDir, "--ci");
        Assert.Equal(0, res.ExitCode);

        using var doc = AcceptanceCli.ParseJson(res);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("passed").GetBoolean());
        Assert.Equal(1, root.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.Equal(1, root.GetProperty("summary").GetProperty("passed").GetInt32());
        Assert.Equal(0, root.GetProperty("summary").GetProperty("failed").GetInt32());

        var result = root.GetProperty("results")[0];
        Assert.True(result.GetProperty("passed").GetBoolean());
        Assert.Empty(result.GetProperty("errors").EnumerateArray());

        // 確認 CLI 順序依契約固定（claude, codex, antigravity）且檔案清單序數排序、用 / 分隔
        var targets = result.GetProperty("targets").EnumerateArray().ToList();
        Assert.Equal(expectedTargets, targets.Select(t => t.GetProperty("cli").GetString()!).ToArray());
        foreach (var target in targets)
        {
            var files = target.GetProperty("files").EnumerateArray().Select(f => f.GetString()!).ToArray();
            Assert.NotEmpty(files);
            Assert.All(files, f => Assert.DoesNotContain("\\", f));
            Assert.Equal(files.OrderBy(f => f, StringComparer.Ordinal).ToArray(), files);
        }

        // 有腳本且含 codex 時須有 SH-W213
        var warningCodes = result.GetProperty("warnings").EnumerateArray()
            .Select(w => w.GetProperty("code").GetString()!).ToArray();
        if (expectsScriptWarning)
        {
            Assert.Contains("SH-W213", warningCodes);
        }
        else
        {
            Assert.DoesNotContain("SH-W213", warningCodes);
        }

        // 與核准快照逐位元組完全一致（SC-001、FR-012）
        AssertDirectoriesByteIdentical(SnapshotPath(sampleName), outDir);

        // 文字模式也須顯示 OK、每個 CLI 與檔案清單
        var textOutDir = Path.Combine(ws.RootPath, "out-text");
        var textRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", sourceDir, "--out", textOutDir, "--format", "text");
        Assert.Equal(0, textRes.ExitCode);
        Assert.Contains("OK", textRes.Stdout);
        foreach (var cli in expectedTargets)
        {
            Assert.Contains(cli, textRes.Stdout);
        }

        if (isFullExample)
        {
            Assert.Contains("claude 2.0", textRes.Stdout);
            Assert.Contains("codex 0.40", textRes.Stdout);
            Assert.Contains("antigravity 1.2", textRes.Stdout);
            Assert.Contains("SH-W213", textRes.Stdout);
        }
    }

    [Fact]
    public async Task Conv_US1_AS2_ClaudeTargetOnly_PreservesBodyExtraFieldsAndScriptsNormalized()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. 完整範例：只轉 claude
        var outFull = Path.Combine(ws.RootPath, "out-full");
        var fullRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outFull, "--target", "claude", "--ci");
        Assert.Equal(0, fullRes.ExitCode);

        var fullFiles = EnumerateRelativeFiles(outFull);
        Assert.Equal(
            [".claude/skills/pr-check/SKILL.md", ".claude/skills/pr-check/scripts/check.ps1"],
            fullFiles);
        Assert.False(Directory.Exists(Path.Combine(outFull, ".agents")));
        Assert.False(Directory.Exists(Path.Combine(outFull, ".skillhub")));

        // 附帶腳本逐位元組保留
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(FullExamplePath, "scripts", "check.ps1")),
            File.ReadAllBytes(Path.Combine(outFull, ".claude", "skills", "pr-check", "scripts", "check.ps1")));

        // 2. 含額外欄位與註解的 extra-fields：Claude 保留描述資訊與註解，並顯示 001 的 SH-W101
        var outExtra = Path.Combine(ws.RootPath, "out-extra");
        var extraRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("extra-fields"), "--out", outExtra, "--target", "claude", "--ci");
        Assert.Equal(0, extraRes.ExitCode);

        using var extraDoc = AcceptanceCli.ParseJson(extraRes);
        var warnings = extraDoc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray()
            .Select(w => w.GetProperty("code").GetString()!).ToArray();
        Assert.Contains("SH-W101", warnings);

        var claudeBytes = File.ReadAllBytes(Path.Combine(outExtra, ".claude", "skills", "extra-fields", "SKILL.md"));
        AssertNoUtf8Bom(claudeBytes);
        var claudeText = Utf8NoBom.GetString(claudeBytes);
        Assert.DoesNotContain("\r", claudeText);
        Assert.Contains("tags: [ops, release]", claudeText);
        Assert.Contains("# 這是註解", claudeText);
        Assert.Contains("license: 'MIT'", claudeText);
    }

    [Fact]
    public async Task Conv_US1_AS3_CodexTarget_OutputsNativeSkillAndAgentsMdBlockWithTraceabilityAndScriptWarning()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. 含腳本的 full-example
        var outFull = Path.Combine(ws.RootPath, "out-full");
        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outFull, "--target", "codex", "--ci");
        Assert.Equal(0, res.ExitCode);

        var files = EnumerateRelativeFiles(outFull);
        Assert.Equal(
            [
                ".agents/skills/pr-check/SKILL.md",
                ".agents/skills/pr-check/scripts/check.ps1",
                ".skillhub/agents-md/pr-check.md",
            ],
            files);
        Assert.False(Directory.Exists(Path.Combine(outFull, ".claude")));

        // 驗證 AGENTS.md 區塊標記、追溯註解與結尾換行（FR-004、FR-006）
        var blockBytes = File.ReadAllBytes(Path.Combine(outFull, ".skillhub", "agents-md", "pr-check.md"));
        AssertNoUtf8Bom(blockBytes);
        var blockText = Utf8NoBom.GetString(blockBytes);
        Assert.DoesNotContain("\r", blockText);
        Assert.EndsWith("\n", blockText);
        var lines = blockText.Split('\n');
        Assert.Equal("<!-- skillhub:pr-check -->", lines[0]);
        Assert.Equal("<!-- pr-check 1.2.0｜由 SkillHub 產生，請勿手動修改 -->", lines[1]);
        Assert.Equal("<!-- /skillhub:pr-check -->", lines[^2]); // 最後一個元素因結尾 \n 為空字串
        Assert.Contains("提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單", blockText);
        Assert.Contains("# PR 自檢", blockText);

        // 驗證 SH-W213 警告
        using var doc = AcceptanceCli.ParseJson(res);
        var warnings = doc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray().ToList();
        Assert.Contains(warnings, w =>
            w.GetProperty("code").GetString() == "SH-W213" &&
            w.GetProperty("field").GetString() == "scripts" &&
            w.GetProperty("message").GetString()!.StartsWith("codex：", StringComparison.Ordinal));

        // 2. extra-fields：Codex 原生 Skill 只保留標準欄位（不含 targets/min_cli/scripts/tags/license），且無腳本時不發 SH-W213
        var outExtra = Path.Combine(ws.RootPath, "out-extra");
        var extraRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("extra-fields"), "--out", outExtra, "--target", "codex", "--ci");
        Assert.Equal(0, extraRes.ExitCode);

        using var extraDoc = AcceptanceCli.ParseJson(extraRes);
        var extraWarns = extraDoc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray()
            .Select(w => w.GetProperty("code").GetString()!).ToArray();
        Assert.DoesNotContain("SH-W213", extraWarns);
        Assert.Contains("SH-W101", extraWarns);

        var agentSkillText = File.ReadAllText(Path.Combine(outExtra, ".agents", "skills", "extra-fields", "SKILL.md"), Utf8NoBom);
        Assert.StartsWith("---\nname: extra-fields\ndescription: \"含有格式以外的欄位\"\nmetadata:\n  version: \"2.0.1\"\n  owner: \"@example-org/dev-team-b\"\n---\n", agentSkillText);
        Assert.DoesNotContain("tags:", agentSkillText);
        Assert.DoesNotContain("license:", agentSkillText);
        Assert.DoesNotContain("targets:", agentSkillText);
    }

    [Fact]
    public async Task Conv_US1_AS4_AntigravityTarget_OutputsProjectSkillAndScriptsWithoutAgentsMd()
    {
        using var ws = new TempAcceptanceWorkspace();
        var outDir = Path.Combine(ws.RootPath, "out");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outDir, "--target", "antigravity", "--ci");
        Assert.Equal(0, res.ExitCode);

        var files = EnumerateRelativeFiles(outDir);
        Assert.Equal(
            [
                ".agents/skills/pr-check/SKILL.md",
                ".agents/skills/pr-check/scripts/check.ps1",
            ],
            files);
        Assert.False(Directory.Exists(Path.Combine(outDir, ".claude")));
        Assert.False(Directory.Exists(Path.Combine(outDir, ".skillhub")));

        using var doc = AcceptanceCli.ParseJson(res);
        var result = doc.RootElement.GetProperty("results")[0];
        var warnings = result.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString()!).ToArray();
        Assert.DoesNotContain("SH-W213", warnings);

        var target = result.GetProperty("targets")[0];
        Assert.Equal("antigravity", target.GetProperty("cli").GetString());
        Assert.Equal("1.2", target.GetProperty("minCli").GetString());

        // 輸出檔案不應包含 min_cli 或 targets
        var skillText = File.ReadAllText(Path.Combine(outDir, ".agents", "skills", "pr-check", "SKILL.md"), Utf8NoBom);
        Assert.DoesNotContain("min_cli", skillText);
        Assert.DoesNotContain("targets:", skillText);
    }

    [Fact]
    public async Task Conv_US1_AS5_SC004_CodexAndAntigravity_SharedAgentSkillOutputIsByteIdentical()
    {
        using var ws = new TempAcceptanceWorkspace();
        var outCodex = Path.Combine(ws.RootPath, "out-codex");
        var outAntigravity = Path.Combine(ws.RootPath, "out-antigravity");
        var outBoth = Path.Combine(ws.RootPath, "out-both");

        var r1 = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outCodex, "--target", "codex", "--ci");
        var r2 = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outAntigravity, "--target", "antigravity", "--ci");
        var r3 = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outBoth, "--target", "codex,antigravity", "--ci");

        Assert.Equal(0, r1.ExitCode);
        Assert.Equal(0, r2.ExitCode);
        Assert.Equal(0, r3.ExitCode);

        // .agents/skills/pr-check/ 在三種呼叫方式下逐位元組完全相同
        AssertDirectoriesByteIdentical(
            Path.Combine(outCodex, ".agents", "skills", "pr-check"),
            Path.Combine(outAntigravity, ".agents", "skills", "pr-check"));
        AssertDirectoriesByteIdentical(
            Path.Combine(outCodex, ".agents", "skills", "pr-check"),
            Path.Combine(outBoth, ".agents", "skills", "pr-check"));

        // JSON 結果中 codex 與 antigravity 皆列出同一批 .agents/skills/pr-check/... 檔案
        using var doc = AcceptanceCli.ParseJson(r3);
        var targets = doc.RootElement.GetProperty("results")[0].GetProperty("targets").EnumerateArray().ToList();
        Assert.Equal(["codex", "antigravity"], targets.Select(t => t.GetProperty("cli").GetString()!).ToArray());
        var codexAgentFiles = targets[0].GetProperty("files").EnumerateArray().Select(e => e.GetString()!)
            .Where(f => f.StartsWith(".agents/", StringComparison.Ordinal)).ToArray();
        var antigravityFiles = targets[1].GetProperty("files").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(codexAgentFiles, antigravityFiles);
    }

    [Fact]
    public async Task Conv_US1_AS6_SC004_ClaudeAutoExecSyntaxAndHooks_RejectedForClaudeOnlyWithAllLineNumbers()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. claude-shell：含 !`（第 10、12、15 行）與 ```!（第 18 行）
        var outShellFail = Path.Combine(ws.RootPath, "out-shell-fail");
        var shellClaude = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("claude-shell"), "--out", outShellFail, "--target", "claude", "--ci");
        Assert.Equal(20, shellClaude.ExitCode);
        Assert.False(Directory.Exists(outShellFail), "全部失敗時不應建立輸出資料夾");

        using (var doc = AcceptanceCli.ParseJson(shellClaude))
        {
            var result = doc.RootElement.GetProperty("results")[0];
            Assert.False(result.GetProperty("passed").GetBoolean());
            var errors = result.GetProperty("errors").EnumerateArray().ToList();
            Assert.NotEmpty(errors);
            Assert.All(errors, e => Assert.Equal("SH-E212", e.GetProperty("code").GetString()));
            var combinedMsg = string.Join("\n", errors.Select(e => e.GetProperty("message").GetString()));
            Assert.Contains("10", combinedMsg);
            Assert.Contains("12", combinedMsg);
            Assert.Contains("15", combinedMsg);
            Assert.Contains("18", combinedMsg);
            // 通過目標檢查但語法失敗時，targets 列出本次目標但 files 為空（conversion-result.schema.json）
            var target = result.GetProperty("targets")[0];
            Assert.Equal("claude", target.GetProperty("cli").GetString());
            Assert.Empty(target.GetProperty("files").EnumerateArray());
        }

        // 同份 claude-shell 轉到 codex 與 antigravity 不受影響
        var outShellOk = Path.Combine(ws.RootPath, "out-shell-ok");
        var shellOther = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("claude-shell"), "--out", outShellOk, "--target", "codex,antigravity", "--ci");
        Assert.Equal(0, shellOther.ExitCode);
        Assert.True(File.Exists(Path.Combine(outShellOk, ".agents", "skills", "claude-shell", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(outShellOk, ".skillhub", "agents-md", "claude-shell.md")));

        // 2. claude-hooks：描述資訊含 hooks（第 7 行）
        var outHooksFail = Path.Combine(ws.RootPath, "out-hooks-fail");
        var hooksClaude = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("claude-hooks"), "--out", outHooksFail, "--target", "claude", "--ci");
        Assert.Equal(20, hooksClaude.ExitCode);
        Assert.False(Directory.Exists(outHooksFail));

        using (var doc = AcceptanceCli.ParseJson(hooksClaude))
        {
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E212", err.GetProperty("code").GetString());
            Assert.Equal("hooks", err.GetProperty("field").GetString());
            Assert.Equal(7, err.GetProperty("line").GetInt32());
        }

        // 同份 claude-hooks 轉到 codex 成功
        var outHooksOk = Path.Combine(ws.RootPath, "out-hooks-ok");
        var hooksCodex = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("claude-hooks"), "--out", outHooksOk, "--target", "codex", "--ci");
        Assert.Equal(0, hooksCodex.ExitCode);
        Assert.True(File.Exists(Path.Combine(outHooksOk, ".agents", "skills", "claude-hooks", "SKILL.md")));
    }

    [Fact]
    public async Task Conv_FR005a_SC004_ClaudePlaceholdersAndAllowedTools_PreservedWithWarningsForClaudeOnly()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. 轉到 claude：成功、原文保留、顯示 SH-W210（行 12,13,15,16）與 SH-W211（allowed-tools 行 8）
        var outClaude = Path.Combine(ws.RootPath, "out-claude");
        var claudeRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("claude-placeholders"), "--out", outClaude, "--target", "claude", "--ci");
        Assert.Equal(0, claudeRes.ExitCode);

        var outputContent = File.ReadAllText(Path.Combine(outClaude, ".claude", "skills", "claude-placeholders", "SKILL.md"), Utf8NoBom);
        Assert.Contains("$ARGUMENTS", outputContent);
        Assert.Contains("$1", outputContent);
        Assert.Contains("${CLAUDE_SKILL_DIR}/scripts", outputContent);
        Assert.Contains("$issue", outputContent);
        Assert.Contains("allowed-tools: Bash(git status:*) Read", outputContent);

        using (var doc = AcceptanceCli.ParseJson(claudeRes))
        {
            var warnings = doc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray().ToList();
            var w210 = Assert.Single(warnings, w => w.GetProperty("code").GetString() == "SH-W210");
            Assert.Equal(12, w210.GetProperty("line").GetInt32());
            var w210Msg = w210.GetProperty("message").GetString()!;
            Assert.StartsWith("claude：", w210Msg, StringComparison.Ordinal);
            Assert.Contains("12", w210Msg);
            Assert.Contains("13", w210Msg);
            Assert.Contains("15", w210Msg);
            Assert.Contains("16", w210Msg);
            Assert.DoesNotContain("14", w210Msg); // \$1.00 不應命中
            Assert.DoesNotContain("17", w210Msg); // $issues 不應命中

            var w211 = Assert.Single(warnings, w => w.GetProperty("code").GetString() == "SH-W211");
            Assert.Equal("allowed-tools", w211.GetProperty("field").GetString());
            Assert.Equal(8, w211.GetProperty("line").GetInt32());
            Assert.StartsWith("claude：", w211.GetProperty("message").GetString()!, StringComparison.Ordinal);
        }

        // 2. 轉到 codex 與 antigravity：不應出現 SH-W210 或 SH-W211
        var outOther = Path.Combine(ws.RootPath, "out-other");
        var otherRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("claude-placeholders"), "--out", outOther, "--target", "codex,antigravity", "--ci");
        Assert.Equal(0, otherRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(otherRes))
        {
            var codes = doc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray()
                .Select(w => w.GetProperty("code").GetString()!).ToArray();
            Assert.DoesNotContain("SH-W210", codes);
            Assert.DoesNotContain("SH-W211", codes);
        }
    }

    // -------------------------------------------------------------------------
    // US2: 不合格或不支援時拒絕轉換，且不留下半成品 (Priority: P1)
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Conv_US2_AS1_SC003_AllInvalid001Fixtures_MatchValidateErrorsAndLeaveOutputUntouched()
    {
        var invalidDirs = Directory.GetDirectories(InvalidFixturesRoot)
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToArray();
        Assert.NotEmpty(invalidDirs);

        foreach (var invalidDir in invalidDirs)
        {
            using var ws = new TempAcceptanceWorkspace();

            // 與 001 validate --ci 比對錯誤清單（碼、欄位、行號完全一致）
            var validateRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", invalidDir, "--ci");
            Assert.Equal(10, validateRes.ExitCode);
            using var validateDoc = AcceptanceCli.ParseJson(validateRes);
            var expectedErrors = ExtractIssueTuples(validateDoc.RootElement.GetProperty("results")[0], "errors");
            Assert.NotEmpty(expectedErrors);

            // 情境 A：輸出資料夾原本不存在 → 轉換失敗後仍不得建立
            var freshOut = Path.Combine(ws.RootPath, "fresh-out");
            var convFresh = await AcceptanceCli.RunAsync(ws.RootPath, "convert", invalidDir, "--out", freshOut, "--ci");
            Assert.Equal(20, convFresh.ExitCode);
            Assert.False(Directory.Exists(freshOut), $"失敗案例 {Path.GetFileName(invalidDir)} 不得建立空輸出資料夾");

            using var convDoc = AcceptanceCli.ParseJson(convFresh);
            var convResult = convDoc.RootElement.GetProperty("results")[0];
            Assert.False(convResult.GetProperty("passed").GetBoolean());
            Assert.Empty(convResult.GetProperty("targets").EnumerateArray());
            Assert.Equal(expectedErrors, ExtractIssueTuples(convResult, "errors"));

            // 情境 B：輸出資料夾預先有舊輸出 → 轉換失敗後所有舊檔案雜湊不變
            var seededOut = Path.Combine(ws.RootPath, "seeded-out");
            var seedInit = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", seededOut, "--ci");
            Assert.Equal(0, seedInit.ExitCode);
            var beforeHashes = ComputeDirectoryHashes(seededOut);

            var convSeeded = await AcceptanceCli.RunAsync(ws.RootPath, "convert", invalidDir, "--out", seededOut, "--ci");
            Assert.Equal(20, convSeeded.ExitCode);
            Assert.Equal(beforeHashes, ComputeDirectoryHashes(seededOut));
        }
    }

    [Fact]
    public async Task Conv_US2_AS2_SC003_UndeclaredTarget_FailsWithSH_E210AndListsSupportedCli()
    {
        using var ws = new TempAcceptanceWorkspace();
        var outSingle = Path.Combine(ws.RootPath, "out-single");

        // log-redact 只宣告 [claude, antigravity]，指定 --target codex → SH-E210
        var singleRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", SeedFixturePath("log-redact"), "--out", outSingle, "--target", "codex", "--ci");
        Assert.Equal(20, singleRes.ExitCode);
        Assert.False(Directory.Exists(outSingle));

        using (var doc = AcceptanceCli.ParseJson(singleRes))
        {
            var result = doc.RootElement.GetProperty("results")[0];
            Assert.False(result.GetProperty("passed").GetBoolean());
            Assert.Empty(result.GetProperty("targets").EnumerateArray());
            var err = Assert.Single(result.GetProperty("errors").EnumerateArray());
            Assert.Equal("SH-E210", err.GetProperty("code").GetString());
            Assert.Equal("targets", err.GetProperty("field").GetString());
            var msg = err.GetProperty("message").GetString()!;
            Assert.Contains("codex", msg);
            Assert.Contains("claude", msg);
            Assert.Contains("antigravity", msg);
        }

        // 批次轉換整個 seed 資料夾並指定 --target codex：log-redact 失敗、另外 2 份照常輸出，整體結束碼 20
        var seedRoot = Path.Combine(IntegrationTestsRoot, "Fixtures", "seed");
        var outBatch = Path.Combine(ws.RootPath, "out-batch");
        var batchRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", seedRoot, "--out", outBatch, "--target", "codex", "--ci");
        Assert.Equal(20, batchRes.ExitCode);

        using (var doc = AcceptanceCli.ParseJson(batchRes))
        {
            var summary = doc.RootElement.GetProperty("summary");
            Assert.Equal(3, summary.GetProperty("total").GetInt32());
            Assert.Equal(2, summary.GetProperty("passed").GetInt32());
            Assert.Equal(1, summary.GetProperty("failed").GetInt32());
            var logRedact = doc.RootElement.GetProperty("results").EnumerateArray()
                .Single(r => r.GetProperty("name").GetString() == "log-redact");
            Assert.False(logRedact.GetProperty("passed").GetBoolean());
            Assert.Equal("SH-E210", logRedact.GetProperty("errors")[0].GetProperty("code").GetString());
        }

        Assert.True(File.Exists(Path.Combine(outBatch, ".agents", "skills", "pr-check", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(outBatch, ".agents", "skills", "gherkin-to-tests", "SKILL.md")));
        Assert.False(Directory.Exists(Path.Combine(outBatch, ".agents", "skills", "log-redact")));
    }

    [Fact]
    public async Task Conv_US2_AS3_SC003_AllOrNothing_PreservesExistingOnFailureAndReplacesOnlyTargetedUnitOnSuccess()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 先建立一份合法 Skill 並轉換三種 CLI
        ws.WriteSkill("atomic-skill", """
            ---
            name: atomic-skill
            version: 1.0.0
            description: 初始合法版本
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            ---
            # 初始指令

            這是乾淨的內容。
            """);

        var outDir = Path.Combine(ws.RootPath, "out");
        var initRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "atomic-skill", "--out", outDir, "--ci");
        Assert.Equal(0, initRes.ExitCode);

        // 在輸出資料夾加入一個無關檔案，確認後續轉換不會動到它
        File.WriteAllText(Path.Combine(outDir, "unrelated.txt"), "keep-me", Utf8NoBom);
        var beforeFailureHashes = ComputeDirectoryHashes(outDir);

        // 1. 讓 Claude 語法失敗（SH-E212），轉換全部 CLI → 整份失敗、所有舊輸出（含 codex/antigravity）逐位元組不變、無暫存殘留
        ws.WriteSkill("atomic-skill", """
            ---
            name: atomic-skill
            version: 1.1.0
            description: 加入禁止語法導致失敗
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            ---
            # 失敗指令

            !`echo should-fail`
            """);

        var failSyntaxRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "atomic-skill", "--out", outDir, "--ci");
        Assert.Equal(20, failSyntaxRes.ExitCode);
        Assert.Equal(beforeFailureHashes, ComputeDirectoryHashes(outDir));
        Assert.False(Directory.Exists(Path.Combine(outDir, ".skillhub-staging")));

        // 2. 改回合法並只轉 claude：驗證只替換 .claude/skills/atomic-skill/（移除舊檔 stale.txt），不動 .agents/ 與 unrelated.txt
        ws.WriteSkill("atomic-skill", """
            ---
            name: atomic-skill
            version: 2.0.0
            description: 更新為新版
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            ---
            # 新版指令

            已更新。
            """);
        File.WriteAllText(Path.Combine(outDir, ".claude", "skills", "atomic-skill", "stale.txt"), "old-file", Utf8NoBom);
        var agentFileBefore = File.ReadAllBytes(Path.Combine(outDir, ".agents", "skills", "atomic-skill", "SKILL.md"));
        var blockFileBefore = File.ReadAllBytes(Path.Combine(outDir, ".skillhub", "agents-md", "atomic-skill.md"));

        var claudeUpdate = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "atomic-skill", "--out", outDir, "--target", "claude", "--ci");
        Assert.Equal(0, claudeUpdate.ExitCode);
        Assert.False(File.Exists(Path.Combine(outDir, ".claude", "skills", "atomic-skill", "stale.txt")));
        Assert.Contains("version: 2.0.0", File.ReadAllText(Path.Combine(outDir, ".claude", "skills", "atomic-skill", "SKILL.md"), Utf8NoBom));
        Assert.Equal(agentFileBefore, File.ReadAllBytes(Path.Combine(outDir, ".agents", "skills", "atomic-skill", "SKILL.md")));
        Assert.Equal(blockFileBefore, File.ReadAllBytes(Path.Combine(outDir, ".skillhub", "agents-md", "atomic-skill.md")));
        Assert.Equal("keep-me", File.ReadAllText(Path.Combine(outDir, "unrelated.txt"), Utf8NoBom));

        // 3. 在 Windows 上以獨占開啟鎖住目標檔案，實測寫入途中失敗 → SH-E215、舊輸出不變、不留 .skillhub-staging
        if (OperatingSystem.IsWindows())
        {
            var beforeLockHashes = ComputeDirectoryHashes(outDir);
            var lockedPath = Path.Combine(outDir, ".claude", "skills", "atomic-skill", "SKILL.md");

            CliProcessResult lockedRes;
            using (var _ = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                lockedRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "atomic-skill", "--out", outDir, "--ci");
            }

            Assert.Equal(20, lockedRes.ExitCode);
            using var lockDoc = AcceptanceCli.ParseJson(lockedRes);
            var err = Assert.Single(lockDoc.RootElement.GetProperty("results")[0].GetProperty("errors").EnumerateArray());
            Assert.Equal("SH-E215", err.GetProperty("code").GetString());
            Assert.Equal(beforeLockHashes, ComputeDirectoryHashes(outDir));
            Assert.False(Directory.Exists(Path.Combine(outDir, ".skillhub-staging")));
        }
    }

    [Fact]
    public async Task Conv_US2_AS4_SC003_MixedBatch_ValidSkillsOutputWhileInvalidFailsExit20()
    {
        using var ws = new TempAcceptanceWorkspace();
        var outDir = Path.Combine(ws.RootPath, "out");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("mixed-batch"), "--out", outDir, "--ci");
        Assert.Equal(20, res.ExitCode);

        using var doc = AcceptanceCli.ParseJson(res);
        var root = doc.RootElement;
        Assert.False(root.GetProperty("passed").GetBoolean());
        var summary = root.GetProperty("summary");
        Assert.Equal(3, summary.GetProperty("total").GetInt32());
        Assert.Equal(2, summary.GetProperty("passed").GetInt32());
        Assert.Equal(1, summary.GetProperty("failed").GetInt32());

        var results = root.GetProperty("results").EnumerateArray().ToList();
        var paths = results.Select(r => r.GetProperty("path").GetString()!).ToArray();
        Assert.Equal(paths.OrderBy(p => p, StringComparer.Ordinal).ToArray(), paths);

        var failed = results.Single(r => !r.GetProperty("passed").GetBoolean());
        Assert.Contains("two/SKILL.md", failed.GetProperty("path").GetString());
        Assert.Equal("SH-E110", failed.GetProperty("errors")[0].GetProperty("code").GetString());

        Assert.True(File.Exists(Path.Combine(outDir, ".claude", "skills", "batch-one", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(outDir, ".claude", "skills", "batch-three", "SKILL.md")));
        Assert.False(Directory.Exists(Path.Combine(outDir, ".claude", "skills", "batch-two")));
        Assert.False(Directory.Exists(Path.Combine(outDir, ".agents", "skills", "batch-two")));
        Assert.False(File.Exists(Path.Combine(outDir, ".skillhub", "agents-md", "batch-two.md")));
    }

    [Fact]
    public async Task Conv_US2_AS5_SC003_DuplicateSkillNames_BothFailNoOutputUniqueSucceedsAndCombinedWithE210()
    {
        using var ws = new TempAcceptanceWorkspace();
        var outDir = Path.Combine(ws.RootPath, "out");

        // 1. 使用 Fixtures/convert/duplicate-names（a、b 同名 same-name；c 為 unique-name）
        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("duplicate-names"), "--out", outDir, "--ci");
        Assert.Equal(20, res.ExitCode);

        using (var doc = AcceptanceCli.ParseJson(res))
        {
            var summary = doc.RootElement.GetProperty("summary");
            Assert.Equal(3, summary.GetProperty("total").GetInt32());
            Assert.Equal(1, summary.GetProperty("passed").GetInt32());
            Assert.Equal(2, summary.GetProperty("failed").GetInt32());

            var results = doc.RootElement.GetProperty("results").EnumerateArray().ToList();
            var dupResults = results.Where(r => r.GetProperty("name").GetString() == "same-name").ToList();
            Assert.Equal(2, dupResults.Count);
            foreach (var dup in dupResults)
            {
                Assert.False(dup.GetProperty("passed").GetBoolean());
                var err = Assert.Single(dup.GetProperty("errors").EnumerateArray());
                Assert.Equal("SH-E211", err.GetProperty("code").GetString());
                Assert.Equal("name", err.GetProperty("field").GetString());
                var msg = err.GetProperty("message").GetString()!;
                Assert.Contains("same-name", msg);
                Assert.Contains("a/SKILL.md", msg);
                Assert.Contains("b/SKILL.md", msg);
            }

            var unique = Assert.Single(results, r => r.GetProperty("name").GetString() == "unique-name");
            Assert.True(unique.GetProperty("passed").GetBoolean());
        }

        Assert.False(Directory.Exists(Path.Combine(outDir, ".claude", "skills", "same-name")));
        Assert.False(Directory.Exists(Path.Combine(outDir, ".agents", "skills", "same-name")));
        Assert.False(File.Exists(Path.Combine(outDir, ".skillhub", "agents-md", "same-name.md")));
        Assert.True(File.Exists(Path.Combine(outDir, ".claude", "skills", "unique-name", "SKILL.md")));

        // 2. 契約 cli-convert.md 步驟 5 邊界：A([claude]) 與 B([codex]) 同名，執行 --target claude → A: SH-E211、B: SH-E210 + SH-E211，兩者皆不輸出
        ws.WriteSkill("batch/a", """
            ---
            name: clash-skill
            version: 1.0.0
            description: 同名 A 只支援 claude
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            內容 A。
            """);
        ws.WriteSkill("batch/b", """
            ---
            name: clash-skill
            version: 1.0.0
            description: 同名 B 只支援 codex
            owner: "@example-org/qa-team"
            targets: [codex]
            ---
            內容 B。
            """);

        var outClash = Path.Combine(ws.RootPath, "out-clash");
        var clashRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "batch", "--out", outClash, "--target", "claude", "--ci");
        Assert.Equal(20, clashRes.ExitCode);
        Assert.False(Directory.Exists(outClash));

        using (var doc = AcceptanceCli.ParseJson(clashRes))
        {
            var results = doc.RootElement.GetProperty("results").EnumerateArray().ToList();
            var aCodes = results[0].GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()!).ToArray();
            var bCodes = results[1].GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()!).ToArray();
            Assert.Equal(["SH-E211"], aCodes);
            Assert.Contains("SH-E210", bCodes);
            Assert.Contains("SH-E211", bCodes);
        }
    }

    // -------------------------------------------------------------------------
    // US3: 同樣輸入永遠得到同樣輸出，CI 可直接呼叫 (Priority: P2)
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Conv_US3_AS1_SC002_RepeatedConversionsAreByteIdenticalWithNoVolatileMetadata()
    {
        using var ws = new TempAcceptanceWorkspace();
        var out1 = Path.Combine(ws.RootPath, "run1");
        var out2 = Path.Combine(ws.RootPath, "run2");

        var r1 = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", out1, "--ci");
        await Task.Delay(50);
        var r2 = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", out2, "--ci");

        Assert.Equal(0, r1.ExitCode);
        Assert.Equal(0, r2.ExitCode);
        AssertDirectoriesByteIdentical(out1, out2);

        // 確認輸出文字檔不含絕對路徑或電腦名稱（FR-007）
        foreach (var rel in EnumerateRelativeFiles(out1).Where(f => f.EndsWith(".md", StringComparison.Ordinal)))
        {
            var content = File.ReadAllText(Path.Combine(out1, rel), Utf8NoBom);
            Assert.DoesNotContain(out1, content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(FullExamplePath, content, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(Environment.MachineName) && Environment.MachineName.Length >= 4)
            {
                Assert.DoesNotContain(Environment.MachineName, content, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task Conv_US3_AS2_SC002_LfCrlfBomVariantsAndDeepBinaryScripts_ProduceIdenticalOutputs()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. 以 special-chars（含引號、反斜線、emoji、無結尾換行）與 full-example 製作 LF / CRLF / BOM+CRLF 變體
        var rawLf = File.ReadAllText(Path.Combine(ConvertFixturePath("special-chars"), "SKILL.md"), Utf8NoBom)
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var rawCrlf = rawLf.Replace("\n", "\r\n", StringComparison.Ordinal);

        ws.WriteSkill("v-lf", rawLf, Utf8NoBom);
        ws.WriteSkill("v-crlf", rawCrlf, Utf8NoBom);
        ws.WriteSkill("v-bom-crlf", rawCrlf, Utf8WithBom);

        var outLf = Path.Combine(ws.RootPath, "out-lf");
        var outCrlf = Path.Combine(ws.RootPath, "out-crlf");
        var outBom = Path.Combine(ws.RootPath, "out-bom");

        Assert.Equal(0, (await AcceptanceCli.RunAsync(ws.RootPath, "convert", "v-lf", "--out", outLf, "--ci")).ExitCode);
        Assert.Equal(0, (await AcceptanceCli.RunAsync(ws.RootPath, "convert", "v-crlf", "--out", outCrlf, "--ci")).ExitCode);
        Assert.Equal(0, (await AcceptanceCli.RunAsync(ws.RootPath, "convert", "v-bom-crlf", "--out", outBom, "--ci")).ExitCode);

        AssertDirectoriesByteIdentical(outLf, outCrlf);
        AssertDirectoriesByteIdentical(outLf, outBom);

        // 驗證所有產出的 .md 都是 UTF-8 無 BOM 且純 LF
        foreach (var rel in EnumerateRelativeFiles(outLf))
        {
            var bytes = File.ReadAllBytes(Path.Combine(outLf, rel));
            AssertNoUtf8Bom(bytes);
            Assert.DoesNotContain((byte)'\r', bytes);
        }

        // 2. deep-scripts：二進位與非 UTF-8 腳本原樣複製、斜線/反斜線重複腳本只輸出一份且警告 SH-W103
        var outDeep = Path.Combine(ws.RootPath, "out-deep");
        var deepRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("deep-scripts"), "--out", outDeep, "--ci");
        Assert.Equal(0, deepRes.ExitCode);

        using (var doc = AcceptanceCli.ParseJson(deepRes))
        {
            var result = doc.RootElement.GetProperty("results")[0];
            var warnCodes = result.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString()!).ToArray();
            Assert.Contains("SH-W103", warnCodes);
            Assert.Contains("SH-W213", warnCodes);

            var claudeFiles = result.GetProperty("targets")[0].GetProperty("files").EnumerateArray()
                .Select(f => f.GetString()!).ToArray();
            Assert.Equal(
                [
                    ".claude/skills/deep-scripts/SKILL.md",
                    ".claude/skills/deep-scripts/scripts/big5.ps1",
                    ".claude/skills/deep-scripts/scripts/sub/x.sh",
                    ".claude/skills/deep-scripts/scripts/tool.bin",
                ],
                claudeFiles);
        }

        var deepSrc = ConvertFixturePath("deep-scripts");
        foreach (var scriptRel in new[] { "scripts/big5.ps1", "scripts/tool.bin", "scripts/sub/x.sh" })
        {
            var expectedBytes = File.ReadAllBytes(Path.Combine(deepSrc, scriptRel));
            Assert.Equal(expectedBytes, File.ReadAllBytes(Path.Combine(outDeep, ".claude", "skills", "deep-scripts", scriptRel)));
            Assert.Equal(expectedBytes, File.ReadAllBytes(Path.Combine(outDeep, ".agents", "skills", "deep-scripts", scriptRel)));
        }
    }

    [Fact]
    public async Task Conv_US3_AS3_CiAndJsonModes_ConformToSchemaAndOnlyDifferByMode()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. 成功案例：--format json 與 --ci 除 mode 外逐位元組相同，--ci 覆蓋 --format text
        var outNormal = Path.Combine(ws.RootPath, "out-normal");
        var outCi = Path.Combine(ws.RootPath, "out-ci");
        var outOverride = Path.Combine(ws.RootPath, "out-override");

        var normalJson = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", "out-normal", "--format", "json");
        var ciJson = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", "out-normal", "--ci");
        var overrideCi = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", "out-override", "--format", "text", "--ci");

        Assert.Equal(0, normalJson.ExitCode);
        Assert.Equal(0, ciJson.ExitCode);
        Assert.Equal(0, overrideCi.ExitCode);
        AssertNoUtf8Bom(ciJson.StdoutBytes);
        Assert.EndsWith("\n", ciJson.Stdout);
        Assert.DoesNotContain("\u001b[", ciJson.Stdout, StringComparison.Ordinal);

        var normalizedCi = ciJson.Stdout.Replace("\"mode\": \"ci\"", "\"mode\": \"normal\"", StringComparison.Ordinal);
        Assert.Equal(normalJson.Stdout, normalizedCi);

        // 依 conversion-result.schema.json 驗證所有必填欄位與型別
        using (var doc = AcceptanceCli.ParseJson(ciJson))
        {
            var root = doc.RootElement;
            Assert.Equal("1.0", root.GetProperty("schemaVersion").GetString());
            Assert.Equal("skillhub", root.GetProperty("tool").GetProperty("name").GetString());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("tool").GetProperty("version").GetString()));
            Assert.Equal("ci", root.GetProperty("mode").GetString());
            Assert.True(root.GetProperty("passed").GetBoolean());
            Assert.Equal("out-normal", root.GetProperty("outputDirectory").GetString());

            var summary = root.GetProperty("summary");
            Assert.Equal(1, summary.GetProperty("total").GetInt32());
            Assert.Equal(1, summary.GetProperty("passed").GetInt32());
            Assert.Equal(0, summary.GetProperty("failed").GetInt32());
            Assert.Equal(0, summary.GetProperty("errors").GetInt32());
            Assert.True(summary.GetProperty("warnings").GetInt32() >= 1);

            var r = root.GetProperty("results")[0];
            Assert.Equal("pr-check", r.GetProperty("name").GetString());
            Assert.Equal("1.2.0", r.GetProperty("version").GetString());
            Assert.True(r.GetProperty("passed").GetBoolean());
            Assert.Equal(3, r.GetProperty("targets").GetArrayLength());

            var warn = r.GetProperty("warnings")[0];
            Assert.Matches(@"^SH-[EW]\d{3}$", warn.GetProperty("code").GetString()!);
            Assert.Equal("warning", warn.GetProperty("severity").GetString());
            Assert.False(string.IsNullOrWhiteSpace(warn.GetProperty("field").GetString()));
            Assert.True(warn.GetProperty("line").GetInt32() >= 0);
            Assert.False(string.IsNullOrWhiteSpace(warn.GetProperty("message").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(warn.GetProperty("suggestion").GetString()));
        }

        // 2. 失敗案例：文字模式與 JSON 模式的 (code, field, line) 一致且結束碼同為 20
        var outMixText = Path.Combine(ws.RootPath, "out-mix-text");
        var outMixCi = Path.Combine(ws.RootPath, "out-mix-ci");
        var mixText = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("mixed-batch"), "--out", outMixText, "--format", "text");
        var mixCi = await AcceptanceCli.RunAsync(ws.RootPath, "convert", ConvertFixturePath("mixed-batch"), "--out", outMixCi, "--ci");
        Assert.Equal(20, mixText.ExitCode);
        Assert.Equal(20, mixCi.ExitCode);

        using var mixDoc = AcceptanceCli.ParseJson(mixCi);
        var jsonTuples = mixDoc.RootElement.GetProperty("results").EnumerateArray()
            .SelectMany(r => r.GetProperty("errors").EnumerateArray().Concat(r.GetProperty("warnings").EnumerateArray()))
            .Select(i => (
                Code: i.GetProperty("code").GetString()!,
                Field: i.GetProperty("field").GetString()!,
                Line: i.GetProperty("line").GetInt32()))
            .ToList();

        var textTuples = Regex.Matches(
                mixText.Stdout,
                @"(?:ERROR|WARN)\s+(SH-[EW]\d{3})\s+(\S+)(?:\s+\(第\s+(\d+)\s+行\))?:",
                RegexOptions.CultureInvariant)
            .Select(m => (
                Code: m.Groups[1].Value,
                Field: m.Groups[2].Value,
                Line: m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0))
            .ToList();

        Assert.Equal(jsonTuples, textTuples);
        Assert.False(Directory.Exists(outCi)); // 僅確認未使用未建立
    }

    // -------------------------------------------------------------------------
    // Edge Cases, Error Codes, Security, Guide & Performance
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Conv_EdgeCase_CodexMarkerConflict_SH_E213ListsAllLinesAndOnlyAffectsCodex()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 目標含 codex → SH-E213，列出第 4 行（description）與第 11 行（body），不寫入任何輸出
        var outFail = Path.Combine(ws.RootPath, "out-fail");
        var codexRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("marker-conflict"), "--out", outFail, "--target", "codex", "--ci");
        Assert.Equal(20, codexRes.ExitCode);
        Assert.False(Directory.Exists(outFail));

        using (var doc = AcceptanceCli.ParseJson(codexRes))
        {
            var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors").EnumerateArray().ToList();
            Assert.NotEmpty(errors);
            Assert.All(errors, e => Assert.Equal("SH-E213", e.GetProperty("code").GetString()));
            var allMessages = string.Join("\n", errors.Select(e => e.GetProperty("message").GetString()));
            Assert.Contains("4", allMessages);
            Assert.Contains("11", allMessages);
        }

        // 目標不含 codex（claude,antigravity）→ 成功
        var outOk = Path.Combine(ws.RootPath, "out-ok");
        var otherRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", ConvertFixturePath("marker-conflict"), "--out", outOk, "--target", "claude,antigravity", "--ci");
        Assert.Equal(0, otherRes.ExitCode);
        Assert.True(File.Exists(Path.Combine(outOk, ".claude", "skills", "marker-conflict", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(outOk, ".agents", "skills", "marker-conflict", "SKILL.md")));
    }

    [Fact]
    public async Task Conv_EdgeCase_OutputPathGuards_InsideSourceOrExistingFile_FailsSH_E214()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("src-skills/my-skill", """
            ---
            name: my-skill
            version: 1.0.0
            description: 輸出路徑防護測試
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);
        var existingFile = ws.WriteFile("existing-file.txt", "do-not-touch");

        var badOutPaths = new[]
        {
            Path.Combine(ws.RootPath, "src-skills"),                              // 等於來源資料夾
            Path.Combine(ws.RootPath, "src-skills", "sub-out"),                   // 在來源子資料夾內
            Path.Combine(ws.RootPath, "other", "..", "src-skills", "my-skill"),   // 經 .. 解析回來源內
            existingFile,                                                         // 既有一般檔案
        };

        foreach (var badOut in badOutPaths)
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "src-skills", "--out", badOut, "--ci");
            Assert.Equal(20, res.ExitCode);
            using var doc = AcceptanceCli.ParseJson(res);
            Assert.False(doc.RootElement.GetProperty("passed").GetBoolean());
            var result = Assert.Single(doc.RootElement.GetProperty("results").EnumerateArray());
            var err = Assert.Single(result.GetProperty("errors").EnumerateArray());
            Assert.Equal("SH-E214", err.GetProperty("code").GetString());
            Assert.Equal("（檔案）", err.GetProperty("field").GetString());
            Assert.Equal(0, err.GetProperty("line").GetInt32());
        }

        // 既有檔案內容完全未動
        Assert.Equal("do-not-touch", File.ReadAllText(existingFile, Utf8NoBom));
    }

    [Fact]
    public async Task Conv_EdgeCase_CliArguments_InvalidOrRemovedTarget_FailsSH_E190Exit64()
    {
        using var ws = new TempAcceptanceWorkspace();
        var unusedOut = Path.Combine(ws.RootPath, "should-not-exist");

        var badInvocations = new[]
        {
            new[] { "convert" },
            new[] { "convert", FullExamplePath }, // 缺少 --out
            new[] { "convert", FullExamplePath, "--out", unusedOut, "--target", "copilot" },
            new[] { "convert", FullExamplePath, "--out", unusedOut, "--target", "gemini" }, // skillhub-allow-gemini: 驗證已移除的舊 CLI 名稱被拒絕
            new[] { "convert", FullExamplePath, "--out", unusedOut, "--format", "xml" },
            new[] { "convert", FullExamplePath, "--out", unusedOut, "--unknown-flag" },
        };

        foreach (var args in badInvocations)
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, args);
            Assert.Equal(64, res.ExitCode);
            Assert.True(string.IsNullOrEmpty(res.Stdout), $"參數錯誤時 stdout 必須為空，實際：{res.Stdout}");
            Assert.Contains("SH-E190", res.Stderr);
            Assert.False(Directory.Exists(unusedOut));
        }

        // 可重複指定同一個 --target 且自動去重
        var dedupOut = Path.Combine(ws.RootPath, "out-dedup");
        var dedupRes = await AcceptanceCli.RunAsync(
            ws.RootPath, "convert", FullExamplePath, "--out", dedupOut, "--target", "claude", "--target", "claude", "--ci");
        Assert.Equal(0, dedupRes.ExitCode);
        using var doc = AcceptanceCli.ParseJson(dedupRes);
        var clis = doc.RootElement.GetProperty("results")[0].GetProperty("targets").EnumerateArray()
            .Select(t => t.GetProperty("cli").GetString()!).ToArray();
        Assert.Equal(["claude"], clis);
    }

    [Fact]
    public async Task Conv_EdgeCase_RemovedLegacyTargetInFrontmatter_RejectedWithSH_E115AndSH_E116()
    {
        using var ws = new TempAcceptanceWorkspace();
        const string removedTarget = "gemini"; // skillhub-allow-gemini: 驗證 2026-12-08 變更後舊名在 frontmatter 被拒絕
        ws.WriteSkill("legacy-target", $"""
            ---
            name: legacy-target
            version: 1.0.0
            description: 使用已移除的舊 CLI 名稱
            owner: "@example-org/qa-team"
            targets: [claude, {removedTarget}]
            min_cli:
              claude: "2.0"
              {removedTarget}: "0.10"
            ---
            指令內容。
            """);

        var outDir = Path.Combine(ws.RootPath, "out");
        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "legacy-target", "--out", outDir, "--ci");
        Assert.Equal(20, res.ExitCode);
        Assert.False(Directory.Exists(outDir));

        using var doc = AcceptanceCli.ParseJson(res);
        var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors").EnumerateArray().ToList();
        var e115 = Assert.Single(errors, e => e.GetProperty("code").GetString() == "SH-E115");
        var e116 = Assert.Single(errors, e => e.GetProperty("code").GetString() == "SH-E116");
        Assert.Contains("antigravity", e115.GetProperty("suggestion").GetString());
        Assert.Contains("antigravity", e116.GetProperty("suggestion").GetString());
    }

    [Fact]
    public async Task Conv_EdgeCase_SizeWarnings_AntigravitySH_W215AndCodexSH_W214()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 1. 超過 24,000 位元組但小於 32,768 位元組：antigravity 報 SH-W215，codex 不報 SH-W215/W214
        var mediumBody = new string('a', 25_000);
        ws.WriteSkill("medium-body", $"""
            ---
            name: medium-body
            version: 1.0.0
            description: 超過 Antigravity 24000 位元組上限
            owner: "@example-org/qa-team"
            targets: [codex, antigravity]
            ---
            {mediumBody}
            """);

        var outAg = Path.Combine(ws.RootPath, "out-ag");
        var agRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "medium-body", "--out", outAg, "--target", "antigravity", "--ci");
        Assert.Equal(0, agRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(agRes))
        {
            var warns = doc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray().ToList();
            var w215 = Assert.Single(warns, w => w.GetProperty("code").GetString() == "SH-W215");
            Assert.StartsWith("antigravity：", w215.GetProperty("message").GetString()!, StringComparison.Ordinal);
        }

        var outCodexMed = Path.Combine(ws.RootPath, "out-codex-med");
        var codexMedRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "medium-body", "--out", outCodexMed, "--target", "codex", "--ci");
        Assert.Equal(0, codexMedRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(codexMedRes))
        {
            var warnCodes = doc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray()
                .Select(w => w.GetProperty("code").GetString()!).ToArray();
            Assert.DoesNotContain("SH-W215", warnCodes);
            Assert.DoesNotContain("SH-W214", warnCodes);
        }

        // 2. 超過 32,768 位元組：codex 報 SH-W214，antigravity 報 SH-W215 且不報 SH-W214
        var largeBody = new string('b', 34_000);
        ws.WriteSkill("large-body", $"""
            ---
            name: large-body
            version: 1.0.0
            description: 超過 Codex 32768 位元組上限
            owner: "@example-org/qa-team"
            targets: [codex, antigravity]
            ---
            {largeBody}
            """);

        var outCodexLarge = Path.Combine(ws.RootPath, "out-codex-large");
        var codexLargeRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "large-body", "--out", outCodexLarge, "--target", "codex", "--ci");
        Assert.Equal(0, codexLargeRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(codexLargeRes))
        {
            var warns = doc.RootElement.GetProperty("results")[0].GetProperty("warnings").EnumerateArray().ToList();
            var w214 = Assert.Single(warns, w => w.GetProperty("code").GetString() == "SH-W214");
            Assert.StartsWith("codex：", w214.GetProperty("message").GetString()!, StringComparison.Ordinal);
            Assert.DoesNotContain(warns, w => w.GetProperty("code").GetString() == "SH-W215");
        }
    }

    [Fact]
    public async Task Conv_EdgeCase_DirectoryScanParityWith001_ExcludedDirsEmptyAndMissing()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("skills/real-skill", """
            ---
            name: real-skill
            version: 1.0.0
            description: 合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);
        foreach (var ignored in new[] { ".git", "bin", "obj", "node_modules" })
        {
            ws.WriteSkill($"skills/{ignored}/bad-ignored", "NOT VALID FRONTMATTER");
        }

        var outDir = Path.Combine(ws.RootPath, "out");
        var dirRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "skills", "--out", outDir, "--ci");
        Assert.Equal(0, dirRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(dirRes))
        {
            Assert.Equal(1, doc.RootElement.GetProperty("summary").GetProperty("total").GetInt32());
            Assert.Equal("skills/real-skill/SKILL.md", doc.RootElement.GetProperty("results")[0].GetProperty("path").GetString());
        }

        // 空資料夾 → SH-E106（exit 20）；不存在路徑 → SH-E101（exit 20）
        ws.CreateDirectory("empty-dir");
        var emptyOut = Path.Combine(ws.RootPath, "out-empty");
        var emptyRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "empty-dir", "--out", emptyOut, "--ci");
        Assert.Equal(20, emptyRes.ExitCode);
        Assert.False(Directory.Exists(emptyOut));
        using (var doc = AcceptanceCli.ParseJson(emptyRes))
        {
            Assert.Equal("SH-E106", doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0].GetProperty("code").GetString());
        }

        var missingOut = Path.Combine(ws.RootPath, "out-missing");
        var missingRes = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "does-not-exist", "--out", missingOut, "--ci");
        Assert.Equal(20, missingRes.ExitCode);
        Assert.False(Directory.Exists(missingOut));
        using (var doc = AcceptanceCli.ParseJson(missingRes))
        {
            Assert.Equal("SH-E101", doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0].GetProperty("code").GetString());
        }
    }

    [QaSymlinkFact]
    public async Task Conv_EdgeCase_SymlinkScriptInsideSkill_CopiesTargetContentAsRegularFile()
    {
        using var ws = new TempAcceptanceWorkspace();
        var realScript = ws.WriteFile("sym-skill/scripts/real.sh", "echo hello-from-real\n");
        ws.WriteSkill("sym-skill", """
            ---
            name: sym-skill
            version: 1.0.0
            description: 內部符號連結腳本輸出應為一般檔案
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            scripts: [scripts/link.sh]
            ---
            指令內容。
            """);
        File.CreateSymbolicLink(Path.Combine(ws.RootPath, "sym-skill", "scripts", "link.sh"), realScript);

        var outDir = Path.Combine(ws.RootPath, "out");
        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "sym-skill", "--out", outDir, "--ci");
        Assert.Equal(0, res.ExitCode);

        foreach (var outScript in new[]
                 {
                     Path.Combine(outDir, ".claude", "skills", "sym-skill", "scripts", "link.sh"),
                     Path.Combine(outDir, ".agents", "skills", "sym-skill", "scripts", "link.sh"),
                 })
        {
            Assert.True(File.Exists(outScript));
            Assert.Null(new FileInfo(outScript).LinkTarget);
            Assert.Equal(File.ReadAllBytes(realScript), File.ReadAllBytes(outScript));
        }
    }

    [Fact]
    public async Task Conv_FR011_Security_NeverExecutesAttachedScriptsAndVerboseNeverLeaksBody()
    {
        using var ws = new TempAcceptanceWorkspace();
        var canaryPath = Path.Combine(ws.RootPath, "CANARY_CONVERT_EXECUTED.txt");
        const string bodySentinel = "QA_CONVERT_SECRET_SENTINEL_NEVER_LOG_24680";

        ws.WriteSkill("sec-skill", $"""
            ---
            name: sec-skill
            version: 1.0.0
            description: 確認轉換不執行腳本且日誌不外洩內文
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            scripts: [scripts/canary.ps1, scripts/canary.cmd]
            ---
            指令哨兵：{bodySentinel}
            """);
        ws.WriteFile("sec-skill/scripts/canary.ps1", $"Set-Content -Path '{canaryPath}' -Value 'EXECUTED'");
        ws.WriteFile("sec-skill/scripts/canary.cmd", $"echo EXECUTED > \"{canaryPath}\"");

        var outDir = Path.Combine(ws.RootPath, "out");
        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", "sec-skill", "--out", outDir, "--ci", "--verbose");
        Assert.Equal(0, res.ExitCode);
        Assert.False(File.Exists(canaryPath), "格式轉換絕不得執行附帶腳本！");
        using var doc = AcceptanceCli.ParseJson(res); // stdout 仍須是純 JSON
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
        Assert.DoesNotContain(bodySentinel, res.Stderr);
        Assert.DoesNotContain(bodySentinel, res.Stdout);
    }

    [Fact]
    public async Task Conv_FR014_AuthorGuideAndExampleOutputsExistAndMatchConversion()
    {
        var guideDoc = Path.Combine(AcceptanceCli.RepoRoot, "specs", "002-format-converter", "guide", "cli-outputs.md");
        var guideOutputDir = Path.Combine(AcceptanceCli.RepoRoot, "specs", "002-format-converter", "guide", "full-example-output");
        var format001Doc = Path.Combine(AcceptanceCli.RepoRoot, "specs", "001-skill-format", "contracts", "skill-format.md");

        Assert.True(File.Exists(guideDoc), "缺少 FR-014 各 CLI 輸出說明文件");
        Assert.True(Directory.Exists(guideOutputDir), "缺少 FR-014 完整範例三種輸出目錄");
        Assert.Contains("skill-format.md", File.ReadAllText(guideDoc, Utf8NoBom));
        Assert.Contains("cli-outputs.md", File.ReadAllText(format001Doc, Utf8NoBom));

        using var ws = new TempAcceptanceWorkspace();
        var outDir = Path.Combine(ws.RootPath, "out");
        var res = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", outDir, "--ci");
        Assert.Equal(0, res.ExitCode);
        AssertDirectoriesByteIdentical(guideOutputDir, outDir);
    }

    [Fact]
    public async Task Conv_SC005_SingleSkillThreeTargetsPerformance_MedianUnderTwoSeconds()
    {
        using var ws = new TempAcceptanceWorkspace();

        // 暖機 1 次
        var warmupOut = Path.Combine(ws.RootPath, "warmup");
        var warmup = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", warmupOut);
        Assert.Equal(0, warmup.ExitCode);

        var samples = new List<long>(3);
        for (var i = 0; i < 3; i++)
        {
            var runOut = Path.Combine(ws.RootPath, $"run-{i}");
            var run = await AcceptanceCli.RunAsync(ws.RootPath, "convert", FullExamplePath, "--out", runOut);
            Assert.Equal(0, run.ExitCode);
            samples.Add(run.ElapsedMs);
        }

        samples.Sort();
        var medianMs = samples[1];
        Assert.True(
            medianMs < 2000,
            $"SC-005 失敗：單一 Skill 轉換三種 CLI 中位數耗時 {medianMs} ms >= 2000 ms（樣本：{string.Join(", ", samples)} ms）");
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static string[] EnumerateRelativeFiles(string rootDir)
    {
        if (!Directory.Exists(rootDir))
        {
            return [];
        }

        return Directory.GetFiles(rootDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(rootDir, f).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
    }

    private static Dictionary<string, string> ComputeDirectoryHashes(string rootDir)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rel in EnumerateRelativeFiles(rootDir))
        {
            var bytes = File.ReadAllBytes(Path.Combine(rootDir, rel));
            hashes[rel] = Convert.ToHexString(SHA256.HashData(bytes));
        }

        return hashes;
    }

    private static void AssertDirectoriesByteIdentical(string expectedDir, string actualDir)
    {
        var expectedFiles = EnumerateRelativeFiles(expectedDir);
        var actualFiles = EnumerateRelativeFiles(actualDir);
        Assert.Equal(expectedFiles, actualFiles);

        foreach (var rel in expectedFiles)
        {
            var expectedBytes = File.ReadAllBytes(Path.Combine(expectedDir, rel));
            var actualBytes = File.ReadAllBytes(Path.Combine(actualDir, rel));
            Assert.True(
                expectedBytes.AsSpan().SequenceEqual(actualBytes),
                $"檔案位元組不一致：{rel}（expected={expectedBytes.Length}B, actual={actualBytes.Length}B）");
        }
    }

    private static void AssertNoUtf8Bom(byte[] bytes)
    {
        Assert.False(
            bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "輸出文字檔不得含 UTF-8 BOM");
    }

    private static List<(string Code, string Field, int Line)> ExtractIssueTuples(JsonElement result, string property)
    {
        return result.GetProperty(property).EnumerateArray()
            .Select(i => (
                Code: i.GetProperty("code").GetString()!,
                Field: i.GetProperty("field").GetString()!,
                Line: i.GetProperty("line").GetInt32()))
            .ToList();
    }
}
