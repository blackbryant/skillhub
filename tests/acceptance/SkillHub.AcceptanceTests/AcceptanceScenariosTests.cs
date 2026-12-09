using System.Text.RegularExpressions;
using SkillHub.AcceptanceTests.Support;

namespace SkillHub.AcceptanceTests;

/// <summary>
/// 對應 specs/001-skill-format/spec.md 的 User Stories 驗收情境（US1-AS1 ～ US3-AS2）。
/// 所有斷言均以 spec.md 與 contracts/ 為唯一基準，不依賴 src/ 內部實作。
/// </summary>
public sealed class AcceptanceScenariosTests
{
    [Fact]
    public async Task US1_AS1_ValidRequiredFieldsAndNonBlankBody_PassesAndListsMetadata()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("sample-skill", """
            ---
            name: sample-skill
            version: 1.0.0
            description: QA 驗收用合法 Skill 範例
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            ---
            # 驗收指令

            依規格執行檢查。
            """);

        var textRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "sample-skill");
        Assert.Equal(0, textRes.ExitCode);
        Assert.Contains("PASS", textRes.Stdout);
        Assert.Contains("sample-skill", textRes.Stdout);
        Assert.Contains("1.0.0", textRes.Stdout);
        Assert.Contains("@example-org/qa-team", textRes.Stdout);
        Assert.Contains("claude,codex,antigravity", textRes.Stdout);

        var jsonRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "sample-skill", "--format", "json");
        Assert.Equal(0, jsonRes.ExitCode);
        using var doc = AcceptanceCli.ParseJson(jsonRes);
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
        var skill = doc.RootElement.GetProperty("results")[0].GetProperty("skill");
        Assert.Equal("sample-skill", skill.GetProperty("name").GetString());
        Assert.Equal("1.0.0", skill.GetProperty("version").GetString());
        Assert.Equal("@example-org/qa-team", skill.GetProperty("owner").GetString());
        var targets = skill.GetProperty("targets").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["claude", "codex", "antigravity"], targets);
    }

    [Fact]
    public async Task US1_AS2_ClaudeAndAntigravityOnly_PassesWithExactTwoTargets()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("two-targets", """
            ---
            name: two-targets
            version: 1.1.0
            description: 僅支援 Claude 與 Antigravity 的 Skill
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            ---
            執行步驟。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "two-targets", "--format", "json");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
        var targets = doc.RootElement.GetProperty("results")[0]
            .GetProperty("skill").GetProperty("targets")
            .EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["claude", "antigravity"], targets);
    }

    [Fact]
    public async Task US1_AS3_AttachedScriptsInsideSkillFolder_PassesAndListsScripts()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("with-scripts", """
            ---
            name: with-scripts
            version: 1.0.0
            description: 附帶腳本的合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude, codex, antigravity]
            scripts: [scripts/check.ps1, scripts/sub/lint.sh]
            ---
            執行附帶腳本說明。
            """);
        ws.WriteFile("with-scripts/scripts/check.ps1", "Write-Output 'noop'");
        ws.WriteFile("with-scripts/scripts/sub/lint.sh", "echo noop");

        var textRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "with-scripts");
        Assert.Equal(0, textRes.ExitCode);
        Assert.Contains("scripts/check.ps1", textRes.Stdout);
        Assert.Contains("scripts/sub/lint.sh", textRes.Stdout);

        var jsonRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "with-scripts", "--format", "json");
        Assert.Equal(0, jsonRes.ExitCode);
        using var doc = AcceptanceCli.ParseJson(jsonRes);
        var scripts = doc.RootElement.GetProperty("results")[0]
            .GetProperty("skill").GetProperty("scripts")
            .EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["scripts/check.ps1", "scripts/sub/lint.sh"], scripts);
    }

    [Fact]
    public async Task US2_AS1_PersonalAccountOwner_FailsWithTeamRequirement()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("personal-owner", """
            ---
            name: personal-owner
            version: 1.0.0
            description: 負責人誤填個人帳號
            owner: @alice
            targets: [claude]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "personal-owner", "--format", "json");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
        Assert.Equal(1, errors.GetArrayLength());
        var err = errors[0];
        Assert.Equal("SH-E114", err.GetProperty("code").GetString());
        Assert.Equal("owner", err.GetProperty("field").GetString());
        Assert.Equal(5, err.GetProperty("line").GetInt32());
        Assert.Contains("GitHub 團隊", err.GetProperty("message").GetString());
        Assert.Contains("@<組織>/<團隊>", err.GetProperty("suggestion").GetString());
    }

    [Fact]
    public async Task US2_AS2_MissingOwner_FailsWithOwnerFieldAndFrontmatterLine()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("missing-owner", """
            ---
            name: missing-owner
            version: 1.0.0
            description: 缺少負責人欄位
            targets: [claude]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "missing-owner", "--format", "json");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E110", err.GetProperty("code").GetString());
        Assert.Equal("owner", err.GetProperty("field").GetString());
        Assert.Equal(1, err.GetProperty("line").GetInt32());
        Assert.Contains("負責人", err.GetProperty("message").GetString());
        Assert.False(string.IsNullOrWhiteSpace(err.GetProperty("suggestion").GetString()));
    }

    [Fact]
    public async Task US2_AS3_ShortVersion1Point2_FailsWithSemverFormatHint()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("bad-version", """
            ---
            name: bad-version
            version: 1.2
            description: 版本缺少修訂號
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "bad-version", "--format", "json");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E112", err.GetProperty("code").GetString());
        Assert.Equal("version", err.GetProperty("field").GetString());
        Assert.Equal(3, err.GetProperty("line").GetInt32());
        Assert.Contains("主版號.次版號.修訂號", err.GetProperty("message").GetString());
    }

    [Fact]
    public async Task US2_AS4_ThreeSimultaneousErrors_ListsAllErrorsAtOnceIncludingEmptyBody()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("multi-errors", """
            ---
            name: Bad_Name
            version: 1.2
            description: 同時存在多筆錯誤
            owner: @alice
            targets: [claude]
            ---
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "multi-errors", "--format", "json");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
        // 3 個欄位錯誤 + 1 個空白指令錯誤（驗證 Analyze F2 修正：YAML 合法時 SH-E105 不截斷欄位錯誤）
        Assert.Equal(4, errors.GetArrayLength());
        var codes = errors.EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.Contains("SH-E111", codes);
        Assert.Contains("SH-E112", codes);
        Assert.Contains("SH-E114", codes);
        Assert.Contains("SH-E105", codes);

        // 確認依「行號 → 欄位（序數） → 錯誤碼」排序
        var lines = errors.EnumerateArray().Select(e => e.GetProperty("line").GetInt32()).ToArray();
        Assert.Equal(lines.OrderBy(x => x).ToArray(), lines);
    }

    [Fact]
    public async Task US2_AS5_UnknownTargetCopilot_FailsListingSupportedCliValues()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("unknown-target", """
            ---
            name: unknown-target
            version: 1.0.0
            description: 宣告不支援的 CLI
            owner: "@example-org/qa-team"
            targets: [claude, copilot]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "unknown-target", "--format", "json");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E115", err.GetProperty("code").GetString());
        Assert.Equal("targets[1]", err.GetProperty("field").GetString());
        Assert.Equal(6, err.GetProperty("line").GetInt32());
        var suggestion = err.GetProperty("suggestion").GetString() ?? "";
        Assert.Contains("claude", suggestion);
        Assert.Contains("codex", suggestion);
        Assert.Contains("antigravity", suggestion);
    }

    [Fact]
    public async Task US2_AS6_ScriptOutsideOrMissing_FailsIdentifyingOffendingScripts()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteFile("outside.ps1", "Write-Output 'outside'");
        ws.WriteSkill("bad-scripts", """
            ---
            name: bad-scripts
            version: 1.0.0
            description: 腳本路徑越界與不存在
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts:
              - ../outside.ps1
              - scripts/not-found.ps1
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "bad-scripts", "--format", "json");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
        Assert.Equal(2, errors.GetArrayLength());

        Assert.Equal("SH-E118", errors[0].GetProperty("code").GetString());
        Assert.Equal("scripts[0]", errors[0].GetProperty("field").GetString());
        Assert.Contains("../outside.ps1", errors[0].GetProperty("message").GetString());

        Assert.Equal("SH-E119", errors[1].GetProperty("code").GetString());
        Assert.Equal("scripts[1]", errors[1].GetProperty("field").GetString());
        Assert.Contains("scripts/not-found.ps1", errors[1].GetProperty("message").GetString());
    }

    [Fact]
    public async Task US3_AS1_NormalAndCiModesProduceIdenticalResultsAndErrors()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("a-valid", """
            ---
            name: a-valid
            version: 1.0.0
            description: 合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            extra_key: hello
            ---
            指令內容。
            """);
        ws.WriteSkill("b-invalid", """
            ---
            name: BadName
            version: 1.2
            description: 含兩筆錯誤
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        var normalJson = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ".", "--format", "json");
        var ciJson = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ".", "--ci");
        var normalText = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ".", "--format", "text");

        Assert.Equal(10, normalJson.ExitCode);
        Assert.Equal(10, ciJson.ExitCode);
        Assert.Equal(10, normalText.ExitCode);

        // SC-003：--format json 與 --ci 除 mode 外逐位元組相同
        Assert.Contains("\"mode\": \"normal\"", normalJson.Stdout);
        Assert.Contains("\"mode\": \"ci\"", ciJson.Stdout);
        var normalizedCi = ciJson.Stdout.Replace("\"mode\": \"ci\"", "\"mode\": \"normal\"", StringComparison.Ordinal);
        Assert.Equal(normalJson.Stdout, normalizedCi);

        // 文字模式與 JSON 模式的 (code, field, line) 三元組一致
        using var doc = AcceptanceCli.ParseJson(ciJson);
        var jsonTuples = doc.RootElement.GetProperty("results")
            .EnumerateArray()
            .SelectMany(r => r.GetProperty("errors").EnumerateArray().Concat(r.GetProperty("warnings").EnumerateArray()))
            .Select(i => (
                Code: i.GetProperty("code").GetString()!,
                Field: i.GetProperty("field").GetString()!,
                Line: i.GetProperty("line").GetInt32()))
            .ToList();

        var textMatches = Regex.Matches(
            normalText.Stdout,
            @"(?:ERROR|WARN)\s+(SH-[EW]\d{3})\s+(\S+)(?:\s+\(第\s+(\d+)\s+行\))?:",
            RegexOptions.CultureInvariant);

        var textTuples = textMatches
            .Select(m => (
                Code: m.Groups[1].Value,
                Field: m.Groups[2].Value,
                Line: m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0))
            .ToList();

        Assert.Equal(jsonTuples, textTuples);
    }

    [Fact]
    public async Task US3_AS2_SingleFileAndDirectoryBatchUseSameRules()
    {
        using var ws = new TempAcceptanceWorkspace();
        var filePath = ws.WriteSkill("single-check", """
            ---
            name: single-check
            version: 1.2
            description: 驗證單檔與資料夾使用同一套規則
            owner: @alice
            targets: [claude]
            ---
            指令內容。
            """);

        var singleRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", filePath, "--ci");
        var batchRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", ws.RootPath, "--ci");

        Assert.Equal(singleRes.ExitCode, batchRes.ExitCode);
        using var singleDoc = AcceptanceCli.ParseJson(singleRes);
        using var batchDoc = AcceptanceCli.ParseJson(batchRes);
        Assert.Equal(
            singleDoc.RootElement.GetProperty("results")[0].GetProperty("errors").GetRawText(),
            batchDoc.RootElement.GetProperty("results")[0].GetProperty("errors").GetRawText());
    }
}
