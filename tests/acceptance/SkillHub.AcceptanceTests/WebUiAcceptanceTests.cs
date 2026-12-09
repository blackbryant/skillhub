using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SkillHub.AcceptanceTests.Support;

namespace SkillHub.AcceptanceTests;

/// <summary>
/// 對應 specs/006-web-ui/spec.md 與 contracts/{web-api, error-codes, ui-pages}.md 之 QA 黑箱驗收測試。
/// 啟動真實 SkillHub.Web.dll 子程序並以 HTTP 請求驗證，不引用 src/ 內部實作。
/// </summary>
public sealed class WebUiAcceptanceTests
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    [Fact]
    public async Task Web_US1_CatalogApi_ValidFailedDuplicateIgnoredLiveReloadEmptyMissingAndDocs()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("a-valid-warn", """
            ---
            name: a-valid-warn
            version: 1.0.0
            description: 含未知欄位警告但非同名
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            extra_tag: info
            ---
            合法指令。
            """);
        ws.WriteSkill("b-broken-yaml", """
            ---
            name: b-broken-yaml
            targets: [claude
            ---
            指令內容。
            """);
        ws.WriteSkill("c-missing-owner", """
            ---
            name: c-missing-owner
            version: 1.0.0
            description: 缺少負責人
            targets: [codex]
            ---
            指令內容。
            """);
        ws.WriteSkill("dup-1/pr-check", """
            ---
            name: pr-check
            version: 1.0.0
            description: 同名 Skill A
            owner: "@example-org/team-a"
            targets: [claude]
            ---
            指令 A。
            """);
        ws.WriteSkill("dup-2/pr-check", """
            ---
            name: pr-check
            version: 1.0.0
            description: 同名 Skill B
            owner: "@example-org/team-b"
            targets: [antigravity]
            ---
            指令 B。
            """);
        // 應略過的資料夾與沒有 SKILL.md 的子資料夾
        ws.CreateDirectory("empty-subdir");
        foreach (var ignored in new[] { ".git", "bin", "obj", "node_modules" })
        {
            ws.WriteSkill($"{ignored}/should-ignore", "NOT A VALID SKILL");
        }

        await using (var app = await RunningWebApp.StartAsync(ws.RootPath))
        {
            // 確認啟動 stdout 包含網址
            Assert.Contains($"http://localhost:{app.Port}/", app.Stdout);

            // Health 端點
            using (var healthResp = await app.Http.GetAsync("/api/health"))
            {
                Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
                using var healthDoc = JsonDocument.Parse(await healthResp.Content.ReadAsStringAsync());
                Assert.Equal("ok", healthDoc.RootElement.GetProperty("status").GetString());
                Assert.False(string.IsNullOrWhiteSpace(healthDoc.RootElement.GetProperty("version").GetString()));
            }

            // GET /api/skills
            using (var resp = await app.Http.GetAsync("/api/skills"))
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                var jsonText = await resp.Content.ReadAsStringAsync();
                Assert.Contains("含未知欄位警告但非同名", jsonText); // 中文不跳脫
                using var doc = JsonDocument.Parse(jsonText);
                var root = doc.RootElement;
                Assert.True(root.GetProperty("skillsRootExists").GetBoolean());

                var skills = root.GetProperty("skills").EnumerateArray().ToList();
                Assert.Equal(5, skills.Count);

                // 確認依 path 序數排序
                var paths = skills.Select(s => s.GetProperty("path").GetString()!).ToArray();
                Assert.Equal(paths.OrderBy(p => p, StringComparer.Ordinal).ToArray(), paths);

                // a-valid-warn：有 SH-W101 警告，但 hasDuplicateName 必須是 false（驗證 Analyze F1 修正）
                var warnSkill = skills.Single(s => s.GetProperty("path").GetString() == "a-valid-warn/SKILL.md");
                Assert.True(warnSkill.GetProperty("passed").GetBoolean());
                Assert.Equal(0, warnSkill.GetProperty("errorCount").GetInt32());
                Assert.Equal(1, warnSkill.GetProperty("warningCount").GetInt32());
                Assert.False(warnSkill.GetProperty("hasDuplicateName").GetBoolean());

                // b-broken-yaml：讀不到名稱，display.name 為 null
                var broken = skills.Single(s => s.GetProperty("path").GetString() == "b-broken-yaml/SKILL.md");
                Assert.False(broken.GetProperty("passed").GetBoolean());
                Assert.Equal(JsonValueKind.Null, broken.GetProperty("display").GetProperty("name").ValueKind);

                // dup-1 / dup-2：兩筆皆通過、hasDuplicateName = true、warningCount >= 1
                foreach (var dupPath in new[] { "dup-1/pr-check/SKILL.md", "dup-2/pr-check/SKILL.md" })
                {
                    var dup = skills.Single(s => s.GetProperty("path").GetString() == dupPath);
                    Assert.True(dup.GetProperty("passed").GetBoolean());
                    Assert.True(dup.GetProperty("hasDuplicateName").GetBoolean());
                    Assert.True(dup.GetProperty("warningCount").GetInt32() >= 1);
                }
            }

            // 熱更新 Edge Case：修改 c-missing-owner 補上 owner 後重新請求立即變成通過
            ws.WriteSkill("c-missing-owner", """
                ---
                name: c-missing-owner
                version: 1.0.0
                description: 補上負責人後應立即通過
                owner: "@example-org/qa-team"
                targets: [codex]
                ---
                指令內容。
                """);
            using (var reloadedResp = await app.Http.GetAsync("/api/skills"))
            {
                using var doc = JsonDocument.Parse(await reloadedResp.Content.ReadAsStringAsync());
                var fixedSkill = doc.RootElement.GetProperty("skills").EnumerateArray()
                    .Single(s => s.GetProperty("path").GetString() == "c-missing-owner/SKILL.md");
                Assert.True(fixedSkill.GetProperty("passed").GetBoolean());
                Assert.Equal(0, fixedSkill.GetProperty("errorCount").GetInt32());
            }

            // FR-013: GET /api/docs/skill-format 內容與 F01 contracts/skill-format.md 完全相同
            var expectedDoc = await File.ReadAllTextAsync(
                Path.Combine(AcceptanceCli.RepoRoot, "specs", "001-skill-format", "contracts", "skill-format.md"));
            using (var docsResp = await app.Http.GetAsync("/api/docs/skill-format"))
            {
                Assert.Equal(HttpStatusCode.OK, docsResp.StatusCode);
                using var doc = JsonDocument.Parse(await docsResp.Content.ReadAsStringAsync());
                var actualMarkdown = doc.RootElement.GetProperty("markdown").GetString()!;
                Assert.Equal(
                    expectedDoc.Replace("\r\n", "\n", StringComparison.Ordinal),
                    actualMarkdown.Replace("\r\n", "\n", StringComparison.Ordinal));
            }
        }

        // 空資料夾：skillsRootExists=true, skills=[]
        using var emptyWs = new TempAcceptanceWorkspace();
        await using (var emptyApp = await RunningWebApp.StartAsync(emptyWs.RootPath))
        {
            using var resp = await emptyApp.Http.GetAsync("/api/skills");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.GetProperty("skillsRootExists").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("skills").GetArrayLength());
        }

        // 不存在的資料夾：照常啟動，skillsRootExists=false, skills=[]
        var missingDir = Path.Combine(Path.GetTempPath(), "skillhub-qa-missing-" + Guid.NewGuid().ToString("N"));
        await using (var missingApp = await RunningWebApp.StartAsync(missingDir))
        {
            using var resp = await missingApp.Http.GetAsync("/api/skills");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.False(doc.RootElement.GetProperty("skillsRootExists").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("skills").GetArrayLength());
        }
    }

    [Fact]
    public async Task Web_US2_DetailApi_ValidFailedNonUtf8ZeroByteDuplicateAndNoScriptLeak()
    {
        using var ws = new TempAcceptanceWorkspace();
        const string scriptSecretMarker = "QA_SCRIPT_SECRET_MARKER_NEVER_EXPOSED_006";

        ws.WriteSkill("with-script", """
            ---
            name: with-script
            version: 1.2.0
            description: 附帶腳本的合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            min_cli: { claude: "2.0", antigravity: "1.2" }
            scripts: [scripts/run.ps1]
            ---
            # 測試指令

            依步驟執行。
            """);
        ws.WriteFile("with-script/scripts/run.ps1", $"Write-Output '{scriptSecretMarker}'");

        ws.WriteSkill("failed-utf8", """
            ---
            name: failed-utf8
            version: 1.2
            description: 驗證失敗但可讀 UTF-8
            targets: [claude]
            ---
            原始指令內容。
            """);

        ws.WriteBytes("non-utf8/SKILL.md", [0x2D, 0x2D, 0x2D, 0x0A, 0xB4, 0xFA, 0xB8, 0xD5, 0x0A]);
        ws.WriteBytes("zero-byte/SKILL.md", []);

        ws.WriteSkill("dup-a/same", """
            ---
            name: same-name
            version: 1.0.0
            description: 同名 A
            owner: "@example-org/team-a"
            targets: [claude]
            ---
            內容 A。
            """);
        ws.WriteSkill("dup-b/same", """
            ---
            name: same-name
            version: 1.0.0
            description: 同名 B
            owner: "@example-org/team-b"
            targets: [claude]
            ---
            內容 B。
            """);

        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        // 1. 合法 Skill 詳細頁 + 確認回應絕不含腳本內容（FR-008）
        var skillsBody = await app.Http.GetStringAsync("/api/skills");
        Assert.DoesNotContain(scriptSecretMarker, skillsBody, StringComparison.Ordinal);

        using (var resp = await app.Http.GetAsync("/api/skill?path=" + Uri.EscapeDataString("with-script/SKILL.md")))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var rawJson = await resp.Content.ReadAsStringAsync();
            Assert.DoesNotContain(scriptSecretMarker, rawJson, StringComparison.Ordinal);

            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            Assert.True(root.GetProperty("result").GetProperty("passed").GetBoolean());
            var skill = root.GetProperty("result").GetProperty("skill");
            Assert.Equal("2.0", skill.GetProperty("minCli").GetProperty("claude").GetString());
            Assert.Equal("scripts/run.ps1", skill.GetProperty("scripts")[0].GetString());
            Assert.Contains("依步驟執行", root.GetProperty("body").GetString());
            Assert.Equal("ok", root.GetProperty("source").GetProperty("status").GetString());
        }

        // 直接請求腳本路徑不得拿到腳本檔案內容（FR-008）
        using (var directScriptResp = await app.Http.GetAsync("/with-script/scripts/run.ps1"))
        {
            var directBody = await directScriptResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain(scriptSecretMarker, directBody, StringComparison.Ordinal);
        }

        // 2. 失敗的可讀 UTF-8 Skill：回傳錯誤清單與附原始文字
        using (var resp = await app.Http.GetAsync("/api/skill?path=" + Uri.EscapeDataString("failed-utf8/SKILL.md")))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            Assert.False(root.GetProperty("result").GetProperty("passed").GetBoolean());
            var codes = root.GetProperty("result").GetProperty("errors").EnumerateArray()
                .Select(e => e.GetProperty("code").GetString()!).ToArray();
            Assert.Contains("SH-E110", codes);
            Assert.Contains("SH-E112", codes);
            Assert.Equal("ok", root.GetProperty("source").GetProperty("status").GetString());
            Assert.Contains("原始指令內容", root.GetProperty("source").GetProperty("text").GetString());
        }

        // 3. 非 UTF-8 與 0-byte 檔案狀態
        using (var resp = await app.Http.GetAsync("/api/skill?path=" + Uri.EscapeDataString("non-utf8/SKILL.md")))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("notUtf8", doc.RootElement.GetProperty("source").GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("source").GetProperty("text").ValueKind);
            Assert.Equal("SH-E102", doc.RootElement.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
        }

        using (var resp = await app.Http.GetAsync("/api/skill?path=" + Uri.EscapeDataString("zero-byte/SKILL.md")))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("empty", doc.RootElement.GetProperty("source").GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("source").GetProperty("text").ValueKind);
            Assert.Equal("SH-E101", doc.RootElement.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
        }

        // 4. 同名 Skill 詳細頁含 SH-W105 且仍 passed=true
        using (var resp = await app.Http.GetAsync("/api/skill?path=" + Uri.EscapeDataString("dup-a/same/SKILL.md")))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("passed").GetBoolean());
            var warnings = doc.RootElement.GetProperty("result").GetProperty("warnings").EnumerateArray().ToList();
            Assert.Contains(warnings, w => w.GetProperty("code").GetString() == "SH-W105" &&
                                           w.GetProperty("message").GetString()!.Contains("dup-b/same/SKILL.md"));
        }
    }

    [Fact]
    public async Task Web_US2_PathTraversalAndUnknownApi_Return404WithExpectedErrorCodes()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("valid-skill", """
            ---
            name: valid-skill
            version: 1.0.0
            description: 合法 Skill
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            指令內容。
            """);

        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        var traversalQueries = new[]
        {
            "/api/skill",
            "/api/skill?path=",
            "/api/skill?path=nonexistent/SKILL.md",
            "/api/skill?path=../AGENTS.md",
            "/api/skill?path=..%2F..%2FAGENTS.md",
            "/api/skill?path=%2e%2e/SkillHub.sln",
            "/api/skill?path=/etc/passwd",
            "/api/skill?path=" + Uri.EscapeDataString(@"C:\Windows\win.ini"),
            "/api/skill?path=" + Uri.EscapeDataString(@"valid-skill\SKILL.md"),
            "/api/skill?path=VALID-SKILL/SKILL.md",
        };

        foreach (var query in traversalQueries)
        {
            using var resp = await app.Http.GetAsync(query);
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E201", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        // 未知 /api/* 必須回 404 SH-E204，而非 index.html（Analyze F3）
        using (var unknownApiResp = await app.Http.GetAsync("/api/unknown-endpoint"))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknownApiResp.StatusCode);
            Assert.Equal("application/json", unknownApiResp.Content.Headers.ContentType?.MediaType);
            using var doc = JsonDocument.Parse(await unknownApiResp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E204", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Web_US3_OnlineValidatePasteUpload_RulesWarningsEncodingAndSizeLimitsIncludingOver2MiB()
    {
        using var ws = new TempAcceptanceWorkspace();
        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        // 1. 合法貼上（含附帶腳本 → 通過＋SH-W104 警告）
        const string validWithScript = """
            ---
            name: online-ok
            version: 1.0.0
            description: 線上驗證合法含腳本
            owner: "@example-org/qa-team"
            targets: [claude, antigravity]
            scripts: [scripts/run.ps1]
            ---
            指令內容。
            """;
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = validWithScript }))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SKILL.md", doc.RootElement.GetProperty("fileName").GetString());
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("passed").GetBoolean());
            var warn = doc.RootElement.GetProperty("result").GetProperty("warnings")[0];
            Assert.Equal("SH-W104", warn.GetProperty("code").GetString());
            Assert.Equal("scripts[0]", warn.GetProperty("field").GetString());
            Assert.Contains("線上驗證無法確認腳本檔案", warn.GetProperty("message").GetString());
        }

        // 2. 線上驗證腳本路徑語法越界（SH-E118）仍判錯誤；重複腳本（SH-W103）維持警告且不重複報 SH-W104
        const string badScriptSyntax = """
            ---
            name: online-bad-script
            version: 1.0.0
            description: 腳本越界與絕對路徑
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts:
              - ../outside.ps1
              - /abs/path.ps1
              - scripts/dup.ps1
              - scripts\dup.ps1
            ---
            指令內容。
            """;
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = badScriptSyntax }))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var result = doc.RootElement.GetProperty("result");
            Assert.False(result.GetProperty("passed").GetBoolean());
            var errCodes = result.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()!).ToArray();
            Assert.Equal(["SH-E118", "SH-E118"], errCodes);
            var warnCodes = result.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString()!).ToArray();
            Assert.Contains("SH-W104", warnCodes);
            Assert.Contains("SH-W103", warnCodes);
            Assert.Equal(1, warnCodes.Count(c => c == "SH-W104"));
        }

        // 3. 上傳合法 .MD（大寫副檔名）、0-byte .md、UTF-16LE .md、Big5 .md
        using (var resp = await UploadFileAsync(app.Http, "MY-SKILL.MD", Utf8NoBom.GetBytes(validWithScript)))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("MY-SKILL.MD", doc.RootElement.GetProperty("fileName").GetString());
            Assert.Equal(validWithScript, doc.RootElement.GetProperty("content").GetString());
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("passed").GetBoolean());
        }

        // 0-byte .md（Analyze F5）
        using (var resp = await UploadFileAsync(app.Http, "empty.md", []))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("", doc.RootElement.GetProperty("content").GetString());
            Assert.Equal("SH-E101", doc.RootElement.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
        }

        // UTF-16LE（含 0x00 但有 BOM → 不應報 SH-E203，須交 F01 報 SH-E102）與 Big5
        var utf16Bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(validWithScript)).ToArray();
        var big5Bytes = Encoding.ASCII.GetBytes("---\nname: a\ndescription: ").Concat(new byte[] { 0xB4, 0xFA, 0xB8, 0xD5, 0x0A }).ToArray();
        foreach (var (name, bytes) in new[] { ("utf16.md", utf16Bytes), ("big5.md", big5Bytes) })
        {
            using var resp = await UploadFileAsync(app.Http, name, bytes);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("content").ValueKind);
            Assert.Equal("SH-E102", doc.RootElement.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
        }

        // 4. 上傳 .txt、含無 BOM 空位元組 → 400 SH-E203
        using (var resp = await UploadFileAsync(app.Http, "notes.txt", Utf8NoBom.GetBytes(validWithScript)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E203", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        using (var resp = await UploadFileAsync(app.Http, "binary.md", [0x2D, 0x2D, 0x00, 0x01]))
        {
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E203", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        // 壞 JSON → 400 SH-E204
        using (var resp = await app.Http.PostAsync("/api/validate", new StringContent("{bad", Utf8NoBom, "application/json")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E204", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        // 5. 1 MiB 精確邊界與 > 2 MiB（驗證 Analyze F2：絕不可落入 500 SH-E299）
        const string header = "---\nname: big-ok\nversion: 1.0.0\ndescription: 1MB 邊界\nowner: \"@example-org/qa-team\"\ntargets: [claude]\n---\n";
        var exact1MiB = header + new string('a', 1_048_576 - Utf8NoBom.GetByteCount(header));
        Assert.Equal(1_048_576, Utf8NoBom.GetByteCount(exact1MiB));
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = exact1MiB }))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("passed").GetBoolean());
        }

        var over1MiB = exact1MiB + "x";
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = over1MiB }))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E202", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        var over2MiB = new string('b', 2_500_000);
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = over2MiB }, expectContinue: true))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E202", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        using (var resp = await UploadFileAsync(app.Http, "huge.md", new byte[2_500_000], expectContinue: true))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            Assert.Equal("SH-E202", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Web_SC003_OnlineValidationParityWithCli_100PercentMatch()
    {
        using var ws = new TempAcceptanceWorkspace();

        // QA 獨立錯誤／合法範例集（非檔案系統案例）
        var pureContentCases = new Dictionary<string, string>
        {
            ["ok-basic"] = "---\nname: ok-basic\nversion: 1.0.0\ndescription: 合法範例\nowner: \"@example-org/qa-team\"\ntargets: [claude, antigravity]\n---\n指令內容。\n",
            ["no-frontmatter"] = "# 缺描述區塊\n內文。\n",
            ["unclosed-frontmatter"] = "---\nname: unclosed\nversion: 1.0.0\n",
            ["broken-yaml"] = "---\nname: broken\ntargets: [claude\n---\n內文。\n",
            ["empty-body"] = "---\nname: empty-body\nversion: 1.0.0\ndescription: 空內文\nowner: \"@example-org/qa-team\"\ntargets: [claude]\n---\n   \n",
            ["missing-owner"] = "---\nname: missing-owner\nversion: 1.0.0\ndescription: 缺負責人\ntargets: [claude]\n---\n內文。\n",
            ["personal-owner"] = "---\nname: personal-owner\nversion: 1.0.0\ndescription: 個人帳號\nowner: @alice\ntargets: [claude]\n---\n內文。\n",
            ["bad-name-version"] = "---\nname: Bad_Name\nversion: 1.2\ndescription: 錯名與錯版\nowner: \"@example-org/qa-team\"\ntargets: [copilot]\n---\n內文。\n",
            ["bad-min-cli"] = "---\nname: bad-min-cli\nversion: 1.0.0\ndescription: 錯最低版本\nowner: \"@example-org/qa-team\"\ntargets: [claude]\nmin_cli: { codex: \"0.40\", claude: \"v2\" }\n---\n內文。\n",
            ["script-syntax-bad"] = "---\nname: script-syntax-bad\nversion: 1.0.0\ndescription: 越界與絕對路徑\nowner: \"@example-org/qa-team\"\ntargets: [claude]\nscripts: [../escape.ps1, /etc/passwd]\n---\n內文。\n",
            ["warnings-only"] = "---\nname: warnings-only\nversion: 1.0.0\ndescription: 未知鍵與重複 target\nowner: \"@example-org/qa-team\"\ntargets: [claude, claude]\nunknown_key: 1\n---\n內文。\n",
        };

        // 需要檔案系統的案例（CLI 報 SH-E119，線上應轉為 SH-W104）
        const string scriptMissingContent = """
            ---
            name: script-missing
            version: 1.0.0
            description: 腳本不存在
            owner: "@example-org/qa-team"
            targets: [claude]
            scripts: [scripts/missing.ps1]
            ---
            指令內容。
            """;

        foreach (var (name, content) in pureContentCases)
        {
            ws.WriteSkill(name, content);
        }
        ws.WriteSkill("script-missing", scriptMissingContent);

        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        // 1. 不依賴檔案系統案例：與 CLI (code, field, line) 100% 一致
        foreach (var (name, content) in pureContentCases)
        {
            var cliRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", name, "--ci");
            using var cliDoc = AcceptanceCli.ParseJson(cliRes);
            var cliResult = cliDoc.RootElement.GetProperty("results")[0];

            using var apiResp = await PostJsonAsync(app.Http, "/api/validate", new { content });
            Assert.Equal(HttpStatusCode.OK, apiResp.StatusCode);
            using var apiDoc = JsonDocument.Parse(await apiResp.Content.ReadAsStringAsync());
            var apiResult = apiDoc.RootElement.GetProperty("result");

            Assert.Equal(cliResult.GetProperty("passed").GetBoolean(), apiResult.GetProperty("passed").GetBoolean());
            Assert.Equal(ExtractTuples(cliResult, "errors"), ExtractTuples(apiResult, "errors"));
            Assert.Equal(ExtractTuples(cliResult, "warnings"), ExtractTuples(apiResult, "warnings"));
        }

        // 2. 腳本不存在案例：CLI 報 SH-E119 失敗，線上驗證轉為 SH-W104 且通過（FR-007）
        var missingCliRes = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "script-missing", "--ci");
        using var missingCliDoc = AcceptanceCli.ParseJson(missingCliRes);
        var cliErr = missingCliDoc.RootElement.GetProperty("results")[0].GetProperty("errors")[0];
        Assert.Equal("SH-E119", cliErr.GetProperty("code").GetString());

        using var missingApiResp = await PostJsonAsync(app.Http, "/api/validate", new { content = scriptMissingContent });
        using var missingApiDoc = JsonDocument.Parse(await missingApiResp.Content.ReadAsStringAsync());
        var apiMissing = missingApiDoc.RootElement.GetProperty("result");
        Assert.True(apiMissing.GetProperty("passed").GetBoolean());
        Assert.Equal(0, apiMissing.GetProperty("errors").GetArrayLength());
        var apiWarn = apiMissing.GetProperty("warnings")[0];
        Assert.Equal("SH-W104", apiWarn.GetProperty("code").GetString());
        Assert.Equal(cliErr.GetProperty("field").GetString(), apiWarn.GetProperty("field").GetString());
        Assert.Equal(cliErr.GetProperty("line").GetInt32(), apiWarn.GetProperty("line").GetInt32());
    }

    [Fact]
    public async Task Web_FR008_FR009_SC005_SecurityHeadersHostFilterSpaRoutesAndXssVectors()
    {
        using var ws = new TempAcceptanceWorkspace();
        ws.WriteSkill("xss-case", """
            ---
            name: xss-case
            version: 1.0.0
            description: "含 XSS <script>window.__xss=1</script> 描述"
            owner: "@example-org/qa-team"
            targets: [claude]
            ---
            # XSS 樣本
            <script>window.__xss=1</script>
            <img src=x onerror="window.__xss=1">
            <svg onload="window.__xss=1">
            [點我](javascript:window.__xss=1)
            [資料](data:text/html,<script>window.__xss=1</script>)
            """);

        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        // 1. SPA 三頁＋格式說明頁皆回 200 text/html 並帶齊安全標頭
        foreach (var route in new[] { "/", "/skill?path=xss-case%2FSKILL.md", "/validate", "/docs/skill-format" })
        {
            using var resp = await app.Http.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal("text/html", resp.Content.Headers.ContentType?.MediaType);
            Assert.True(resp.Headers.TryGetValues("Content-Security-Policy", out var cspValues));
            var csp = string.Join(" ", cspValues);
            Assert.Contains("script-src 'self'", csp);
            Assert.Contains("object-src 'none'", csp);
            Assert.Contains("frame-ancestors 'none'", csp);
            Assert.True(resp.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
            Assert.Contains("nosniff", nosniff);
            Assert.True(resp.Headers.TryGetValues("Referrer-Policy", out var referrer));
            Assert.Contains("no-referrer", referrer);
        }

        // 2. Host 標頭過濾（DNS rebinding 防護）：Host: evil.example → 400
        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/health"))
        {
            req.Headers.Host = "evil.example";
            using var hostResp = await app.Http.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, hostResp.StatusCode);
        }

        // 3. XSS Skill 透過 JSON API 回傳：Content-Type 為 application/json 且帶 CSP
        using (var xssResp = await app.Http.GetAsync("/api/skill?path=" + Uri.EscapeDataString("xss-case/SKILL.md")))
        {
            Assert.Equal(HttpStatusCode.OK, xssResp.StatusCode);
            Assert.Equal("application/json", xssResp.Content.Headers.ContentType?.MediaType);
            Assert.True(xssResp.Headers.Contains("Content-Security-Policy"));
            using var doc = JsonDocument.Parse(await xssResp.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.GetProperty("result").GetProperty("passed").GetBoolean());
            Assert.Contains("<script>window.__xss=1</script>", doc.RootElement.GetProperty("body").GetString());
        }
    }

    [Fact]
    public async Task Web_FR012_StartupErrors_InvalidPortExit64AndPortInUseExit69()
    {
        var badArg = await RunningWebApp.RunOneShotAsync("--port", "abc");
        Assert.Equal(64, badArg.ExitCode);
        Assert.Contains("SH-E190", badArg.Stderr);

        // 先佔用一個本機 port，驗證啟動失敗回 SH-E206 與 exit=69
        using var blocker = new TcpListener(IPAddress.Loopback, 0);
        blocker.Start();
        var busyPort = ((IPEndPoint)blocker.LocalEndpoint).Port;

        var conflict = await RunningWebApp.RunOneShotAsync("--port", busyPort.ToString());
        Assert.Equal(69, conflict.ExitCode);
        Assert.Contains("SH-E206", conflict.Stderr);
        Assert.Contains("--port", conflict.Stderr);
    }

    [Fact]
    public async Task Web_SC002_CatalogPerformance_50SkillsUnderOneSecond()
    {
        using var ws = new TempAcceptanceWorkspace();
        for (var i = 1; i <= 50; i++)
        {
            var id = $"perf-skill-{i:D2}";
            ws.WriteSkill(id, $"""
                ---
                name: {id}
                version: 1.0.0
                description: 效能驗收測試第 {i} 份 Skill
                owner: "@example-org/qa-team"
                targets: [claude, codex, antigravity]
                ---
                # 效能測試 {i}
                指令內容。
                """);
        }

        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        // 暖機 1 次
        using (var warmup = await app.Http.GetAsync("/api/skills"))
        {
            Assert.Equal(HttpStatusCode.OK, warmup.StatusCode);
        }

        var sw = Stopwatch.StartNew();
        using var resp = await app.Http.GetAsync("/api/skills");
        var body = await resp.Content.ReadAsStringAsync();
        sw.Stop();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(50, doc.RootElement.GetProperty("skills").GetArrayLength());
        Assert.True(sw.ElapsedMilliseconds < 1000, $"SC-002 後端目錄 API 50 份 Skill 耗時 {sw.ElapsedMilliseconds} ms >= 1000 ms");
    }

    [Fact]
    public async Task Web_US4_FR016_ThreeFrontendTemplates_LiveApiAndCliParity()
    {
        var templatesPath = Path.Combine(
            AcceptanceCli.RepoRoot, "src", "SkillHub.Web.Client", "src", "validate", "templates.json");
        Assert.True(File.Exists(templatesPath), $"找不到前端範本檔：{templatesPath}");

        using var tplDoc = JsonDocument.Parse(File.ReadAllText(templatesPath, Utf8NoBom));
        var templates = tplDoc.RootElement.EnumerateArray()
            .Select(e => (
                Id: e.GetProperty("id").GetString()!,
                Label: e.GetProperty("label").GetString()!,
                Content: e.GetProperty("content").GetString()!))
            .ToList();

        Assert.Equal(["minimal", "with-script", "broken"], templates.Select(t => t.Id).ToArray());
        Assert.Equal(["最小可用範本", "含腳本範本", "出錯練習題"], templates.Select(t => t.Label).ToArray());
        Assert.All(templates, t => Assert.DoesNotContain("\r", t.Content));

        using var ws = new TempAcceptanceWorkspace();
        await using var app = await RunningWebApp.StartAsync(ws.RootPath);

        // FR-016：不新增後端範本 API（未知 /api/templates 回 404 SH-E204）
        using (var tplApi = await app.Http.GetAsync("/api/templates"))
        {
            Assert.Equal(HttpStatusCode.NotFound, tplApi.StatusCode);
            using var errDoc = JsonDocument.Parse(await tplApi.Content.ReadAsStringAsync());
            Assert.Equal("SH-E204", errDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        // 範本 1：最小可用範本 -> 通過，0 錯誤、0 警告，與 CLI 一致
        var minimal = templates.Single(t => t.Id == "minimal");
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = minimal.Content }))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var result = doc.RootElement.GetProperty("result");
            Assert.True(result.GetProperty("passed").GetBoolean());
            Assert.Empty(ExtractTuples(result, "errors"));
            Assert.Empty(ExtractTuples(result, "warnings"));

            ws.WriteSkill("tpl-minimal", minimal.Content);
            var cli = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "tpl-minimal", "--ci");
            Assert.Equal(0, cli.ExitCode);
            using var cliDoc = AcceptanceCli.ParseJson(cli);
            var cliResult = cliDoc.RootElement.GetProperty("results")[0];
            Assert.Equal(ExtractTuples(cliResult, "errors"), ExtractTuples(result, "errors"));
            Assert.Equal(ExtractTuples(cliResult, "warnings"), ExtractTuples(result, "warnings"));
        }

        // 範本 2：含腳本範本 -> 通過，0 錯誤、1 警告 SH-W104|scripts[0]|8（FR-007）
        var withScript = templates.Single(t => t.Id == "with-script");
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = withScript.Content }))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var result = doc.RootElement.GetProperty("result");
            Assert.True(result.GetProperty("passed").GetBoolean());
            Assert.Empty(ExtractTuples(result, "errors"));
            Assert.Equal([("SH-W104", "scripts[0]", 8)], ExtractTuples(result, "warnings"));
            Assert.Contains(
                "線上驗證無法確認腳本檔案",
                result.GetProperty("warnings")[0].GetProperty("message").GetString());
        }

        // 範本 3：出錯練習題 -> 失敗 3 錯誤 + 1 警告，與 CLI 100% 一致
        var broken = templates.Single(t => t.Id == "broken");
        using (var resp = await PostJsonAsync(app.Http, "/api/validate", new { content = broken.Content }))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var result = doc.RootElement.GetProperty("result");
            Assert.False(result.GetProperty("passed").GetBoolean());
            var errors = ExtractTuples(result, "errors");
            var warnings = ExtractTuples(result, "warnings");
            Assert.Equal(
                [("SH-E112", "version", 3), ("SH-E114", "owner", 5), ("SH-E118", "scripts[0]", 7)],
                errors);
            Assert.Equal([("SH-W101", "tags", 8)], warnings);

            ws.WriteSkill("tpl-broken", broken.Content);
            var cli = await AcceptanceCli.RunAsync(ws.RootPath, "validate", "tpl-broken", "--ci");
            Assert.Equal(10, cli.ExitCode);
            using var cliDoc = AcceptanceCli.ParseJson(cli);
            var cliResult = cliDoc.RootElement.GetProperty("results")[0];
            Assert.Equal(ExtractTuples(cliResult, "errors"), errors);
            Assert.Equal(ExtractTuples(cliResult, "warnings"), warnings);
        }
    }

    private static Task<HttpResponseMessage> PostJsonAsync(HttpClient http, string url, object payload, bool expectContinue = false)
    {
        var json = JsonSerializer.Serialize(payload);
        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Utf8NoBom, "application/json"),
        };
        if (expectContinue)
        {
            req.Headers.ExpectContinue = true;
        }

        return http.SendAsync(req);
    }

    private static Task<HttpResponseMessage> UploadFileAsync(HttpClient http, string fileName, byte[] bytes, bool expectContinue = false)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(fileContent, "file", fileName);
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/validate/upload")
        {
            Content = form,
        };
        if (expectContinue)
        {
            req.Headers.ExpectContinue = true;
        }

        return http.SendAsync(req);
    }

    private static List<(string Code, string Field, int Line)> ExtractTuples(JsonElement resultElement, string propertyName)
    {
        return resultElement.GetProperty(propertyName)
            .EnumerateArray()
            .Select(i => (
                Code: i.GetProperty("code").GetString()!,
                Field: i.GetProperty("field").GetString()!,
                Line: i.GetProperty("line").GetInt32()))
            .ToList();
    }
}
