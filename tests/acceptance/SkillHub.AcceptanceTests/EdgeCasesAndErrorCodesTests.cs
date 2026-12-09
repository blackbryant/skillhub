using System.Text;
using SkillHub.AcceptanceTests.Support;

namespace SkillHub.AcceptanceTests;

/// <summary>
/// 覆蓋 specs/001-skill-format/spec.md 全數 Edge Cases 與 contracts/error-codes.md 所有 SH-E1xx／SH-W1xx。
/// 作為 QA 獨立錯誤範例集（SC-002）。
/// </summary>
public sealed class EdgeCasesAndErrorCodesTests
{
    [Fact]
    public async Task EC01_NoFrontmatter_FailsSH_E103FieldFullWidthFileLine1()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("no-fm", "# 沒有描述資訊區塊\n直接寫指令。");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "no-fm", "--ci");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E103", err.GetProperty("code").GetString());
        Assert.Equal("（檔案）", err.GetProperty("field").GetString());
        Assert.Equal(1, err.GetProperty("line").GetInt32());
    }

    [Fact]
    public async Task EC02_UnclosedFrontmatter_FailsSH_E103FieldFullWidthFileLine1()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("unclosed-fm", """
            ---
            name: unclosed-fm
            version: 1.0.0
            description: 沒有結尾分隔線
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "unclosed-fm", "--ci");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E103", err.GetProperty("code").GetString());
        Assert.Equal("（檔案）", err.GetProperty("field").GetString());
        Assert.Equal(1, err.GetProperty("line").GetInt32());
    }

    [Fact]
    public async Task EC03_BrokenYamlAndDuplicateKey_FailsSH_E104AndCoReportsEmptyBodySH_E105()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("broken-yaml", """
            ---
            name: broken-yaml
            targets: [claude
            ---
            """);
        ws.WriteSkill("dup-key", """
            ---
            name: dup-key
            name: dup-key-2
            version: 1.0.0
            description: 重複鍵
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        var brokenRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "broken-yaml", "--ci");
        Assert.Equal(10, brokenRes.ExitCode);
        using var brokenDoc = AcceptanceCli.ParseJson(brokenRes);
        var brokenErrors = brokenDoc.RootElement.GetProperty("results")[0].GetProperty("errors");
        Assert.Contains(brokenErrors.EnumerateArray(), e =>
            e.GetProperty("code").GetString() == "SH-E104" &&
            e.GetProperty("field").GetString() == "（描述資訊）" &&
            e.GetProperty("line").GetInt32() >= 1);
        Assert.Contains(brokenErrors.EnumerateArray(), e =>
            e.GetProperty("code").GetString() == "SH-E105" &&
            e.GetProperty("field").GetString() == "（指令內容）");

        var dupRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "dup-key", "--ci");
        Assert.Equal(10, dupRes.ExitCode);
        using var dupDoc = AcceptanceCli.ParseJson(dupRes);
        var dupErr = dupDoc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E104", dupErr.GetProperty("code").GetString());
        Assert.Equal("（描述資訊）", dupErr.GetProperty("field").GetString());
    }

    [Fact]
    public async Task EC04_WhitespaceOnlyBody_FailsSH_E105FieldFullWidthBodyNextLine()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("blank-body", "---\nname: blank-body\nversion: 1.0.0\ndescription: 指令只有空白\nowner: \"@example-org/qa-team\"\ntargets: [claude]\n---\n   \t  \n  \n");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "blank-body", "--ci");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E105", err.GetProperty("code").GetString());
        Assert.Equal("（指令內容）", err.GetProperty("field").GetString());
        Assert.Equal(8, err.GetProperty("line").GetInt32());
    }

    [Fact]
    public async Task EC05_Utf8WithBom_Passes()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("utf8-bom", """
            ---
            name: utf8-bom
            version: 1.0.0
            description: UTF-8 含 BOM 可接受
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "utf8-bom", "--ci");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public async Task EC06_NonUtf8Encoding_Utf16LeAndInvalidBytes_FailsSH_E102FieldFullWidthFileLine1()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("utf16-file", """
            ---
            name: utf16-file
            version: 1.0.0
            description: UTF-16 編碼
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """, Encoding.Unicode);

        // 非 UTF-8 位元組（Big5「測試」）
        var big5Prefix = Encoding.ASCII.GetBytes("---\nname: big5-file\ndescription: ");
        var invalidUtf8 = new byte[] { 0xB4, 0xFA, 0xB8, 0xD5, 0x0A };
        ws.WriteBytes("big5-file/SKILL.md", [.. big5Prefix, .. invalidUtf8]);

        foreach (var dir in new[] { "utf16-file", "big5-file" })
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", dir, "--ci");
            Assert.Equal(10, res.ExitCode);
            using var doc = AcceptanceCli.ParseJson(res);
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E102", err.GetProperty("code").GetString());
            Assert.Equal("（檔案）", err.GetProperty("field").GetString());
            Assert.Equal(1, err.GetProperty("line").GetInt32());
            Assert.Contains("UTF-8", err.GetProperty("suggestion").GetString());
        }
    }

    [Fact]
    public async Task EC07_NonExistentPathAndZeroByteFile_FailSH_E101Line0Exit10()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteBytes("empty-file/SKILL.md", []);

        var missingRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "does-not-exist", "--ci");
        Assert.Equal(10, missingRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(missingRes))
        {
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E101", err.GetProperty("code").GetString());
            Assert.Equal("（檔案）", err.GetProperty("field").GetString());
            Assert.Equal(0, err.GetProperty("line").GetInt32());
        }

        var zeroRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "empty-file", "--ci");
        Assert.Equal(10, zeroRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(zeroRes))
        {
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E101", err.GetProperty("code").GetString());
            Assert.Equal("（檔案）", err.GetProperty("field").GetString());
            Assert.Equal(0, err.GetProperty("line").GetInt32());
        }
    }

    [Fact]
    public async Task EC08_EmptyDirAndLowercaseSkillMdOnly_FailSH_E106Line0()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.CreateDirectory("empty-dir");
        ws.WriteFile("lowercase-only/skill.md", """
            ---
            name: lowercase-only
            version: 1.0.0
            description: 檔名不是全大寫 SKILL.md
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        foreach (var dir in new[] { "empty-dir", "lowercase-only" })
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", dir, "--ci");
            Assert.Equal(10, res.ExitCode);
            using var doc = AcceptanceCli.ParseJson(res);
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E106", err.GetProperty("code").GetString());
            Assert.Equal("（檔案）", err.GetProperty("field").GetString());
            Assert.Equal(0, err.GetProperty("line").GetInt32());
        }
    }

    [Fact]
    public async Task EC09_UnknownField_WarnsSH_W101WithAllFourFieldsAndPasses()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("unknown-field", """
            ---
            name: unknown-field
            version: 1.0.0
            description: 含未知擴充欄位
            owner: "@example-org/qa-team"
            targets: [claude]
            tags: [dotnet, qa]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "unknown-field", "--ci");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        Assert.True(doc.RootElement.GetProperty("passed").GetBoolean());
        var warn = doc.RootElement.GetProperty("results")[0].GetProperty("warnings")[0];
        Assert.Equal("SH-W101", warn.GetProperty("code").GetString());
        Assert.Equal("warning", warn.GetProperty("severity").GetString());
        Assert.Equal("tags", warn.GetProperty("field").GetString());
        Assert.Equal(7, warn.GetProperty("line").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(warn.GetProperty("message").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(warn.GetProperty("suggestion").GetString()));
    }

    [Theory]
    [InlineData("Pr-Check")]
    [InlineData("pr check")]
    [InlineData("pr_check")]
    [InlineData("-leading")]
    [InlineData("trailing-")]
    [InlineData("double--hyphen")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 65 chars
    public async Task EC10_InvalidNames_FailSH_E111(string badName)
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("bad-name", $"""
            ---
            name: "{badName}"
            version: 1.0.0
            description: 名稱邊界失敗測試
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "bad-name", "--ci");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E111", err.GetProperty("code").GetString());
        Assert.Equal("name", err.GetProperty("field").GetString());
        Assert.Equal(2, err.GetProperty("line").GetInt32());
    }

    [Theory]
    [InlineData("a")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 64 chars
    public async Task EC10_BoundaryValidNames_Pass(string validName)
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("ok-name", $"""
            ---
            name: {validName}
            version: 1.0.0
            description: 名稱邊界合法測試
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "ok-name", "--ci");
        Assert.Equal(0, res.ExitCode);
    }

    [Theory]
    [InlineData("1.3.0-beta.1", true)]
    [InlineData("1.2.0+build.1", true)]
    [InlineData("v1.2.0", false)]
    [InlineData("01.2.0", false)]
    [InlineData("1.02.0", false)]
    public async Task EC11_VersionBoundaries_SemverPrereleaseMetadataPrefixAndLeadingZero(string version, bool shouldPass)
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("ver-case", $"""
            ---
            name: ver-case
            version: "{version}"
            description: 版本邊界測試
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "ver-case", "--ci");
        Assert.Equal(shouldPass ? 0 : 10, res.ExitCode);
        if (!shouldPass)
        {
            using var doc = AcceptanceCli.ParseJson(res);
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E112", err.GetProperty("code").GetString());
            Assert.Equal("version", err.GetProperty("field").GetString());
        }
    }

    [Fact]
    public async Task EC12_DescriptionBoundaries_UnicodeCodePointsWhitespaceAndMultiline()
    {
        using var ws = new TempAcceptanceWorkspace();
        var emoji200 = string.Concat(Enumerable.Repeat("😀", 200)); // 200 code points, 400 UTF-16 code units
        var zh201 = new string('測', 201);

        ws.WriteSkill("ok-emoji-200", $"""
            ---
            name: ok-emoji-200
            version: 1.0.0
            description: "{emoji200}"
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);
        ws.WriteSkill("bad-zh-201", $"""
            ---
            name: bad-zh-201
            version: 1.0.0
            description: "{zh201}"
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);
        ws.WriteSkill("bad-spaces", """
            ---
            name: bad-spaces
            version: 1.0.0
            description: "   "
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);
        ws.WriteSkill("bad-multiline", """
            ---
            name: bad-multiline
            version: 1.0.0
            description: |
              第一行
              第二行
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        Assert.Equal(0, (await AcceptanceCli.RunAsync(ws.RootPath, "validate", "ok-emoji-200", "--ci")).ExitCode);

        foreach (var bad in new[] { "bad-zh-201", "bad-spaces", "bad-multiline" })
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", bad, "--ci");
            Assert.Equal(10, res.ExitCode);
            using var doc = AcceptanceCli.ParseJson(res);
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E113", err.GetProperty("code").GetString());
            Assert.Equal("description", err.GetProperty("field").GetString());
        }
    }

    [Fact]
    public async Task EC13_TargetsEmptyCaseSensitiveAndDuplicates()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("empty-targets", """
            ---
            name: empty-targets
            version: 1.0.0
            description: 空支援清單
            owner: "@example-org/qa-team"
            targets: []
            ---
            指令內容。
            """);
        ws.WriteSkill("upper-target", """
            ---
            name: upper-target
            version: 1.0.0
            description: 大小寫不符
            owner: "@example-org/qa-team"
            targets: [Claude]
            ---
            指令內容。
            """);
        ws.WriteSkill("dup-targets", """
            ---
            name: dup-targets
            version: 1.0.0
            description: 重複支援值
            owner: "@example-org/qa-team"
            targets: [claude, antigravity, claude]
            ---
            指令內容。
            """);

        foreach (var bad in new[] { "empty-targets", "upper-target" })
        {
            var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", bad, "--ci");
            Assert.Equal(10, res.ExitCode);
            using var doc = AcceptanceCli.ParseJson(res);
            Assert.Equal("SH-E115", doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0].GetProperty("code").GetString());
        }

        var dupRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "dup-targets", "--ci");
        Assert.Equal(0, dupRes.ExitCode);
        using var dupDoc = AcceptanceCli.ParseJson(dupRes);
        var result = dupDoc.RootElement.GetProperty("results")[0];
        Assert.True(result.GetProperty("passed").GetBoolean());
        Assert.Equal("SH-W102", result.GetProperty("warnings")[0].GetProperty("code").GetString());
        var targets = result.GetProperty("skill").GetProperty("targets").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["claude", "antigravity"], targets);
    }

    [Fact]
    public async Task EC14_ScriptsEmptyDuplicateSlashBackslashAbsoluteAndDirectory()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("empty-scripts", """
            ---
            name: empty-scripts
            version: 1.0.0
            description: 空腳本清單應通過
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts: []
            ---
            指令內容。
            """);

        ws.WriteSkill("dup-scripts", """
            ---
            name: dup-scripts
            version: 1.0.0
            description: 反斜線與斜線重複腳本應警告並去重
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts:
              - scripts/run.ps1
              - scripts\run.ps1
            ---
            指令內容。
            """);
        ws.WriteFile("dup-scripts/scripts/run.ps1", "Write-Output 'ok'");

        ws.WriteSkill("bad-script-paths", """
            ---
            name: bad-script-paths
            version: 1.0.0
            description: 絕對路徑、空字串、指向目錄
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts:
              - ""
              - /etc/passwd
              - C:\Windows\win.ini
              - scripts
            ---
            指令內容。
            """);
        ws.CreateDirectory("bad-script-paths/scripts");

        Assert.Equal(0, (await AcceptanceCli.RunAsync(ws.RootPath, "validate", "empty-scripts", "--ci")).ExitCode);

        var dupRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "dup-scripts", "--ci");
        Assert.Equal(0, dupRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(dupRes))
        {
            var r = doc.RootElement.GetProperty("results")[0];
            Assert.Equal("SH-W103", r.GetProperty("warnings")[0].GetProperty("code").GetString());
            var scripts = r.GetProperty("skill").GetProperty("scripts").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Equal(["scripts/run.ps1"], scripts);
        }

        var badRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "bad-script-paths", "--ci");
        Assert.Equal(10, badRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(badRes))
        {
            var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
            Assert.Equal(4, errors.GetArrayLength());
            Assert.Equal("SH-E118", errors[0].GetProperty("code").GetString());
            Assert.Equal("SH-E118", errors[1].GetProperty("code").GetString());
            Assert.Equal("SH-E118", errors[2].GetProperty("code").GetString());
            Assert.Equal("SH-E119", errors[3].GetProperty("code").GetString());
        }
    }

    [QaSymlinkFact]
    public async Task EC15_ScriptSymlinkOutsideSkillFolder_FailsSH_E118()
    {
        using var ws = new TempAcceptanceWorkspace();
        var externalFile = ws.WriteFile("external-secret.ps1", "Write-Output 'outside'");
        ws.WriteSkill("symlink-escape", """
            ---
            name: symlink-escape
            version: 1.0.0
            description: 符號連結逃逸至 Skill 資料夾外
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts: [scripts/escape.ps1]
            ---
            指令內容。
            """);
        ws.CreateDirectory("symlink-escape/scripts");
        File.CreateSymbolicLink(
            Path.Combine(ws.RootPath, "symlink-escape", "scripts", "escape.ps1"),
            externalFile);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "symlink-escape", "--ci");
        Assert.Equal(10, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E118", err.GetProperty("code").GetString());
        Assert.Equal("scripts[0]", err.GetProperty("field").GetString());
    }

    [Fact]
    public async Task EC16_MinCliValidUndeclaredAndInvalidFormats()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("min-cli-ok", """
            ---
            name: min-cli-ok
            version: 1.0.0
            description: 合法最低版本需求
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            min_cli: { claude: "2.0", antigravity: "1.2.0" }
            ---
            指令內容。
            """);
        ws.WriteSkill("min-cli-bad", """
            ---
            name: min-cli-bad
            version: 1.0.0
            description: 未宣告 CLI 與錯誤版本格式
            owner: "@example-org/qa-team"
            targets: [claude]
            min_cli:
              codex: "0.40"
              claude: "v2.0"
            ---
            指令內容。
            """);
        ws.WriteSkill("min-cli-empty", """
            ---
            name: min-cli-empty
            version: 1.0.0
            description: 空最低版本
            owner: "@example-org/qa-team"
            targets: [claude]
            min_cli:
              claude: ""
            ---
            指令內容。
            """);

        Assert.Equal(0, (await AcceptanceCli.RunAsync(ws.RootPath, "validate", "min-cli-ok", "--ci")).ExitCode);

        var badRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "min-cli-bad", "--ci");
        Assert.Equal(10, badRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(badRes))
        {
            var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
            Assert.Equal(2, errors.GetArrayLength());
            Assert.Contains(errors.EnumerateArray(), e => e.GetProperty("code").GetString() == "SH-E116" && e.GetProperty("field").GetString() == "min_cli.codex");
            Assert.Contains(errors.EnumerateArray(), e => e.GetProperty("code").GetString() == "SH-E117" && e.GetProperty("field").GetString() == "min_cli.claude");
        }

        var emptyRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "min-cli-empty", "--ci");
        Assert.Equal(10, emptyRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(emptyRes))
        {
            var err = doc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
            Assert.Equal("SH-E117", err.GetProperty("code").GetString());
            Assert.Equal("min_cli.claude", err.GetProperty("field").GetString());
        }
    }

    [Fact]
    public async Task EC17_TypeMismatchTopLevelAndNested_FailsSH_E120()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("type-top", """
            ---
            name: [not-scalar]
            version: 1.0.0
            description: 頂層型別錯誤
            owner: "@example-org/qa-team"
            targets: claude
            min_cli: [a]
            scripts: a.ps1
            ---
            指令內容。
            """);
        ws.WriteSkill("type-nested", """
            ---
            name: type-nested
            version: 1.0.0
            description: 巢狀型別錯誤
            owner: "@example-org/qa-team"
            targets:
              - claude
              - { nested: true }
            min_cli:
              claude: ["2.0"]
            ---
            指令內容。
            """);

        var topRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "type-top", "--ci");
        Assert.Equal(10, topRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(topRes))
        {
            var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
            Assert.Equal(4, errors.GetArrayLength());
            Assert.All(errors.EnumerateArray(), e => Assert.Equal("SH-E120", e.GetProperty("code").GetString()));
        }

        var nestedRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "type-nested", "--ci");
        Assert.Equal(10, nestedRes.ExitCode);
        using (var doc = AcceptanceCli.ParseJson(nestedRes))
        {
            var errors = doc.RootElement.GetProperty("results")[0].GetProperty("errors");
            Assert.Contains(errors.EnumerateArray(), e => e.GetProperty("code").GetString() == "SH-E120" && e.GetProperty("field").GetString() == "targets[1]");
            Assert.Contains(errors.EnumerateArray(), e => e.GetProperty("code").GetString() == "SH-E120" && e.GetProperty("field").GetString() == "min_cli.claude");
        }
    }

    [Fact]
    public async Task EC18_SecretPatternInBody_IsNotRejectedByF01()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("secret-example", """
            ---
            name: secret-example
            version: 1.0.0
            description: 確認 F01 不做機密掃描（由 F05 負責）
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            範例假值：Password=FAKE_NOT_REAL_SECRET_000
            """);

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "secret-example", "--ci");
        Assert.Equal(0, res.ExitCode);
    }

    [Fact]
    public async Task EC19_CrlfAndLfLineEndings_ProduceSameLineNumbers()
    {
        using var ws = new TempAcceptanceWorkspace();
        const string lf = "---\nname: BadName\nversion: 1.2\ndescription: 換行測試\nowner: \"@example-org/qa-team\"\ntargets: [claude]\n---\n指令內容。\n";
        var crlf = lf.Replace("\n", "\r\n", StringComparison.Ordinal);

        ws.WriteSkill("lf-skill", lf);
        ws.WriteSkill("crlf-skill", crlf);

        var lfRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "lf-skill", "--ci");
        var crlfRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "crlf-skill", "--ci");

        Assert.Equal(10, lfRes.ExitCode);
        Assert.Equal(10, crlfRes.ExitCode);
        using var lfDoc = AcceptanceCli.ParseJson(lfRes);
        using var crlfDoc = AcceptanceCli.ParseJson(crlfRes);
        Assert.Equal(
            lfDoc.RootElement.GetProperty("results")[0].GetProperty("errors").GetRawText(),
            crlfDoc.RootElement.GetProperty("results")[0].GetProperty("errors").GetRawText());
    }

    [Fact]
    public async Task EC20_UnquotedOwnerWithInlineCommentAndTrailingSpaces_Passes()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("owner-comment", "---\nname: owner-comment\nversion: 1.0.0\ndescription: 未加引號 owner 含行尾註解與空白\nowner: @example-org/qa-team   # 團隊帳號\ntargets: [claude]\n---\n指令內容。\n");

        var res = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "owner-comment", "--ci");
        Assert.Equal(0, res.ExitCode);
        using var doc = AcceptanceCli.ParseJson(res);
        Assert.Equal(
            "@example-org/qa-team",
            doc.RootElement.GetProperty("results")[0].GetProperty("skill").GetProperty("owner").GetString());
    }
}
