# QA 驗收報告：SkillHub 網頁畫面（006-web-ui）

| 項目 | 內容 |
| --- | --- |
| 功能目錄 | `specs/006-web-ui/` |
| 受測版本 | `main` @ `24b1d99`（已合併至 `qa` 分支執行驗收） |
| 測試日期 | 2026-12-03 |
| 測試環境 | Windows 11 (win-x64) / .NET SDK `8.0.427` / Node.js `v24.22.1` / npm `11.19.1` / Headless Chromium 1248 / Gemini CLI (agy) |
| 結論 | **Conditional Go（放行，對應 `VERIFY: GO`；附 1 項已知環境未測風險待 003 Linux CI 補跑實體符號連結測試）** |

> 驗收原則：QA 黑箱驗收測試（`tests/acceptance/SkillHub.AcceptanceTests/WebUiAcceptanceTests.cs`）完全依據 `spec.md` 與 `contracts/` 獨立撰寫，實際啟動 `SkillHub.Web.dll` 並以真實 HTTP 請求與真實 Headless Chromium（CDP）驗證；**未修改 `src/` 或任何 Developer 權責檔案**。未實際執行項目（Windows 實體符號連結逃逸、試用期指標 `SC-004`）均如實標記「未測」，絕不寫「通過」。

---

## 0. 實測指令與執行摘要

| 項目 | 實測指令 / 環境 | 結果 |
| --- | --- | --- |
| 建置（Release＋前端） | `dotnet build SkillHub.sln -c Release`（含 `npm ci` + `tsc --noEmit` + `vite build`） | 成功，**0 警告、0 錯誤**（55.08 秒） |
| .NET 單元測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.UnitTests`） | **245 通過、0 失敗、0 略過**（436 ms） |
| F01 整合回歸測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.IntegrationTests`） | **35 通過、0 失敗、3 略過**（Windows 符號連結權限） |
| Web API 整合測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.Web.IntegrationTests`） | **128 通過、0 失敗、1 略過**（Windows 符號連結權限） |
| **QA 黑箱驗收測試** | `dotnet test tests/acceptance/SkillHub.AcceptanceTests/SkillHub.AcceptanceTests.csproj -c Release` | **58 通過、0 失敗、1 略過**（27 秒；含 F01 50 項＋006 8 組黑箱驗收套件） |
| 前端單元／元件測試 | `cd src/SkillHub.Web.Client && npm test`（Vitest 5.1.2） | **14 檔、93 通過、0 失敗**（14.07 秒） |
| 實機啟動探測（`--port 5299`） | `dotnet .../SkillHub.Web.dll --skills .../Fixtures/seed --port 5299` + HTTP 探測 + `netstat` | `/`, `/skill?path=pr-check%2FSKILL.md`, `/validate`, `/docs/skill-format` 與 4 支 API 皆 **HTTP 200** 帶 CSP；`netstat` 確認僅綁 `127.0.0.1:5299` 與 `[::1]:5299` |
| **真實 Chromium Headless 實測** | Chromium 1248 CDP 實測 `--port 5299`（seed）與 `--port 5300`（xss） | 目錄 3 卡片渲染通過、768px 窄螢幕無溢位（目錄 753/753、線上驗證 768/768，按鈕未裁切）、格式說明相對連結 0 個、`Fixtures/xss` 真實瀏覽器 `window.__xss` 未執行且 Console 0 錯誤 |

---

## 1. 驗收條件追溯（spec.md → 測試）

| 來源 | 情境 / 需求 | 測試（檔案::測試名稱） | 狀態 | 證據 |
| --- | --- | --- | --- | --- |
| US1-AS1 | 3 份合法 Skill → 首頁列出 3 筆、欄位齊全、標示通過 | `WebUiAcceptanceTests::Web_US1_CatalogApi_*`、Chromium 1280px 實測、`CatalogPage.test.tsx` | 通過 | 實機 `--port 5299` 與 Chromium 渲染 3 卡片皆「通過」 |
| US1-AS2 | 含格式錯誤 Skill → 標示失敗與錯誤數，其餘照常顯示 | `WebUiAcceptanceTests::Web_US1_CatalogApi_*`、`CatalogPage.test.tsx` | 通過 | API 回報 `passed=false`、`errorCount`；前端顯示「失敗・N 個錯誤」 |
| US1-AS3 | 搜尋「gherkin」→ 不分大小寫只留名稱／說明／路徑相符者 | `filterSkills.test.ts`、`CatalogPage.test.tsx` | 通過 | Vitest 93/93 全數通過 |
| US1-AS4 | 篩選「支援 Gemini」→ 只留支援清單含 gemini 者 | `filterSkills.test.ts`、`CatalogPage.test.tsx` | 通過 | Vitest 93/93 全數通過 |
| US1-AS5 | 篩選「驗證狀態：失敗」→ 只留失敗 Skill（含讀不到名稱者） | `filterSkills.test.ts`、`CatalogPage.test.tsx` | 通過 | Vitest 93/93 全數通過 |
| US1-AS6 | 篩選組合 0 筆 → 顯示「找不到符合條件的 Skill」＋「清除條件」按鈕 | `CatalogPage.test.tsx` | 通過 | Vitest 驗證清空條件回到清單 |
| US1-AS7 | 空資料夾 → 顯示「目前沒有 Skill」＋格式說明連結，無空白頁 | `WebUiAcceptanceTests::Web_US1_CatalogApi_*`、`CatalogPage.test.tsx`、Chromium `/docs/skill-format` | 通過 | API `skillsRootExists=true, skills=[]`；`/api/docs/skill-format` 內容與 F01 一致 |
| US2-AS1 | 點「pr-check」→ 顯示完整描述資訊（含 min_cli、scripts）與 Markdown 指令 | `WebUiAcceptanceTests::Web_US2_DetailApi_*`、`DetailPage.test.tsx` | 通過 | API 回傳 `minCli`、`scripts`、`body`；元件渲染通過 |
| US2-AS2 | 失敗 Skill 詳細頁 → 錯誤表格＋警告區；可讀 UTF-8 附行號原始內容 | `WebUiAcceptanceTests::Web_US2_DetailApi_*`、`DetailPage.test.tsx`、`SourceView.test.tsx` | 通過 | API `source.status="ok"` 附原文；元件驗證行號顯示 |
| US2-AS3 | 附帶腳本只顯示路徑、不顯示內容、無執行／下載按鈕 | `WebUiAcceptanceTests::Web_US2_DetailApi_*`、`DetailPage.test.tsx` | 通過 | 哨兵字串 `QA_SCRIPT_SECRET_MARKER_NEVER_EXPOSED_006` 不出現於任何 API 或直接路徑請求 |
| US2-AS4 | 輸入不存在 Skill 網址 → 顯示「找不到這個 Skill」＋回目錄連結 | `WebUiAcceptanceTests::Web_US2_PathTraversalAndUnknownApi_*`、`DetailPage.test.tsx` | 通過 | API 回 404 `SH-E201`；前端顯示找不到與回目錄連結 |
| US3-AS1 | 貼上正確 SKILL.md → 通過並列出名稱、版本、負責人、支援 CLI | `WebUiAcceptanceTests::Web_US3_OnlineValidatePasteUpload_*`、`ValidatePage.test.tsx` | 通過 | HTTP 200 `passed=true` |
| US3-AS2 | 貼上缺 owner 且版本錯 → 一次列出 2 筆錯誤（碼、欄位、行號、原因、建議） | `WebUiAcceptanceTests::Web_SC003_OnlineValidationParityWithCli_100PercentMatch`、`ValidatePage.test.tsx` | 通過 | 錯誤碼、欄位、行號與 CLI 100% 相同 |
| US3-AS3 | 上傳 UTF-8 `.md` → 內容放進編輯區並自動驗證，可修改再驗證 | `WebUiAcceptanceTests::Web_US3_OnlineValidatePasteUpload_*`、`ValidatePage.test.tsx` | 通過 | API 回傳原文 `content`；前端測試驗證回填與再驗證 |
| US3-AS4 | > 1,048,576 bytes 或非 `.md`／含空位元組 → 拒絕並說明原因不當掉 | `WebUiAcceptanceTests::Web_US3_OnlineValidatePasteUpload_*`、`inputLimits.test.ts`、`ValidatePage.test.tsx` | 通過 | 1,048,576 通過；1,048,577 與 2.5 MB 皆 413 `SH-E202`；`.txt`／二進位空位元組 400 `SH-E203` |
| US3-AS5 | 貼上含 `scripts/run.ps1` → 以警告呈現「線上驗證無法確認腳本檔案」不判失敗 | `WebUiAcceptanceTests::Web_US3_OnlineValidatePasteUpload_*`、`Web_SC003_*` | 通過 | `passed=true`、警告 `SH-W104` 訊息符合規格 |
| US3-AS6 | 貼上含 `../outside.ps1` 或絕對路徑 → 照 F01 判定為錯誤 | `WebUiAcceptanceTests::Web_US3_OnlineValidatePasteUpload_*` | 通過 | `passed=false`、`SH-E118` |
| US3-AS7 | 編輯區空白 → 停用「驗證」按鈕並提示「請輸入或上傳 SKILL.md 內容」 | Chromium 768px `/validate` 實測、`ValidatePage.test.tsx` | 通過 | 真實瀏覽器確認 `btnDisabledWhenEmpty=true`、`hasEmptyHint=true` |
| US3-AS8 | 請求失敗或逾時 → 保留內容、恢復按鈕、顯示錯誤提示 | `ValidatePage.test.tsx`、`client.test.ts` | 通過 | Vitest 15 秒逾時與網路錯誤測試通過 |
| FR-001～FR-004 | 三頁介面、目錄／搜尋篩選／詳細頁規則 | 上列 `Web_US1`/`Web_US2` 與 Vitest 元件測試 | 通過 | 含 Analyze F1 `hasDuplicateName` 與 F5 `result.skill?.scripts` |
| FR-005～FR-007 | 線上驗證上下限、與 F01 同源規則、腳本檢查切分 | `Web_US3_*`、`Web_SC003_*` | 通過 | 含 Analyze F2（> 2 MiB → `SH-E202`）與 F5（0-byte `.md` → `SH-E101`） |
| FR-008 | 不執行／不回傳腳本、XSS 防護、後端路徑穿越與符號連結逃逸防護 | `Web_US2_*`、`Web_FR008_*`、Chromium XSS 實測、`PathTraversalTests`（1 SKIP） | 部分通過／實體符號連結未測 | 腳本隔離、XSS 與字串路徑穿越全部通過；實體 OS 符號連結逃逸因 Windows 權限限制 `[SKIP]` |
| FR-009 | 僅監聽 localhost、免登入 | `--port 5299` `netstat`、`Web_FR008_FR009_*`、`StartupTests` | 通過 | 僅綁 `127.0.0.1`／`[::1]`；`Host: evil.example` → 400 |
| FR-010～FR-013 | `--skills` 預設 `skills/`、降級錯誤頁、單一指令啟動＋`--port`、內嵌格式說明 | `Web_US1_*`、`Web_FR012_*`、實機 `--port 5299`、Chromium `/docs/skill-format` | 通過 | 含 `SH-E190`/64、`SH-E206`/69、目錄不存在照常啟動 |
| SC-001 | 啟動至看到目錄 ≤ 1 分鐘（不含首次 `npm ci`） | 實機 `--port 5299` 啟動＋Chromium 載入 | 通過 | 啟動至 `/api/health` 200 約 1 秒內，遠低於 1 分鐘 |
| SC-002 | 50 份目錄 ≤ 2 秒、搜尋篩選 ≤ 0.5 秒 | `WebUiAcceptanceTests::Web_SC002_CatalogPerformance_50SkillsUnderOneSecond`、`CatalogPage.perf.test.tsx` | 通過 | 後端 50 份 API < 1 秒；前端 50 筆渲染＋篩選 486 ms |
| SC-003 | F01 錯誤範例集（非檔案系統）線上驗證與 CLI 100% 一致；腳本存在性改警告 | `WebUiAcceptanceTests::Web_SC003_OnlineValidationParityWithCli_100PercentMatch`、`OnlineValidationParityTests` | 通過 | QA 獨立 12 組案例＋F01 全套 Fixtures 皆 100% 一致 |
| SC-004 | 3 位未用過成員 2 分鐘內找到 Skill（試用期指標，不列入 006 Go/No-Go） | — | 未測 | 規格明定為試用期指標，不列入 006 Go/No-Go |
| SC-005 | 含 `<script>`、`<img onerror>`、`<svg onload>`、`javascript:`、`data:` 測試，執行 0 次 | 真實 Chromium 1248 實測 `--port 5300`、`SafeMarkdown.test.tsx`、`security.test.ts`、`Web_FR008_*` | 通過 | 真實瀏覽器 `xssExecuted=false`、DOM 0 危險元素、Console 0 錯誤 |

---

## 2. 契約測試（contracts/）

| 契約 | 項目 | 狀態 | 備註 |
| --- | --- | --- | --- |
| `web-api.md` | `GET /api/health`、`GET /api/skills`（含 `hasDuplicateName`）、`GET /api/skill?path=`、`POST /api/validate`、`POST /api/validate/upload`、`GET /api/docs/skill-format` | 通過 | 全部 6 支端點於黑箱驗收測試與實機 `--port 5299` 實測通過 |
| `web-api.md` | SPA 路由（`/`, `/skill`, `/validate`, `/docs/skill-format` → 200 HTML）、未知 `/api/*` → 404 `SH-E204`、靜態檔不暴露 Skill 資料夾 | 通過 | 實機探測與 `Web_US2_*`、`Web_FR008_*` 通過 |
| `error-codes.md` | `SH-W104`、`SH-W105`、`SH-E201`、`SH-E202`（含 > 2 MiB）、`SH-E203`、`SH-E204`（400/404）、`SH-E190`（64）、`SH-E206`（69） | 通過 | 全數實測通過（`SH-E299` 由 `SkillHub.Web.IntegrationTests` 注入例外測試通過） |
| `ui-pages.md` | 導覽列、目錄卡片與篩選、詳細頁狀態、線上驗證狀態、格式說明相對連結純文字、XSS 安全呈現、768px 窄螢幕 | 通過 | Vitest 93/93 + 真實 Chromium 1280px & 768px 實測確認 |

---

## 3. 邊界與負面測試

| 情境（來自 spec.md Edge Cases 或 QA 補充） | 狀態 | 備註 |
| --- | --- | --- |
| 子資料夾無 `SKILL.md` 及 `.git`/`bin`/`obj`/`node_modules` 略過 | 通過 | `Web_US1_CatalogApi_*` |
| 同名 Skill 兩筆皆列出、皆 `passed=true`、`hasDuplicateName=true`、詳細頁含 `SH-W105`；非同名警告（`SH-W101`）`hasDuplicateName=false` | 通過 | `Web_US1_*`、`Web_US2_*` |
| 讀不到名稱（`broken-yaml`）`display.name=null` 仍可由相對路徑識別 | 通過 | `Web_US1_*` |
| 非 UTF-8（Big5）與 0-byte 空檔於詳細頁回報 `notUtf8`/`empty` 與 `text=null` | 通過 | `Web_US2_*` |
| 線上上傳 Big5／UTF-16LE `.md` → 交 F01 報 `SH-E102`（UTF-16 含 `0x00` 未誤判 `SH-E203`）；0-byte `.md` → `SH-E101` | 通過 | `Web_US3_*` |
| 預設或指定 Skill 資料夾不存在 → 照常啟動、`skillsRootExists=false` | 通過 | `Web_US1_*` |
| 連接埠被佔用 → stderr `SH-E206` 含 `--port`、`exit=69`；錯誤參數 → `SH-E190`、`exit=64` | 通過 | `Web_FR012_*` |
| 網址路徑穿越（`..`、`%2F`、`%2e%2e`、絕對路徑、反斜線、大寫、空值）→ 404 `SH-E201` | 通過 | `Web_US2_PathTraversalAndUnknownApi_*` |
| `SKILL.md` 符號連結指到 Skill 資料夾外 → 從目錄排除並回 404 | **未測** | Windows 未開開發人員模式，無法建立實體符號連結（`PathTraversalTests` 1 項 `[SKIP]`） |
| 服務執行期間修改 `SKILL.md` 後重新請求反映最新結果 | 通過 | `Web_US1_*` 實測補上 `owner` 後立即變為 `passed=true` |
| 超過 2,000 行指令內容詳細頁 ≤ 2 秒並可捲到底 | 通過 | `DetailPage.perf.test.tsx` 實測 2,500 行 1,082 ms / 1,336 ms |
| 768px 窄螢幕可閱讀且重要操作不被截掉 | 通過 | 真實 Chromium 768px 實測 `overflow=false`，導覽列與「驗證」按鈕均在視窗內 |
| 後端未啟動／連線失敗降級提示 | 通過 | `client.test.ts`、`App.test.tsx`、`CatalogPage.test.tsx`、`DetailPage.test.tsx` |

---

## 4. 非功能驗證

| 類別 | 要求（spec SC / 非功能需求） | 量測結果 | 狀態 |
| --- | --- | --- | --- |
| 效能 | `SC-001` 啟動 ≤ 1 分鐘；`SC-002` 50 份目錄 ≤ 2 秒、篩選 ≤ 0.5 秒；2,000 行 ≤ 2 秒 | 啟動 ~1 秒；50 份 API < 1 秒＋前端渲染篩選 486 ms；2,500 行 1.08–1.34 秒 | 通過 |
| 資安 | `FR-008`、`SC-005` XSS 0 次執行、CSP、Host 過濾、localhost 限定、不回傳／不執行腳本 | 真實 Chromium `xssExecuted=false`、Console 0 錯誤；CSP/nosniff/no-referrer 存在；`Host: evil.example` 400；`netstat` 僅綁 loopback；腳本哨兵不洩漏 | 通過 |
| 回歸 | F01 CLI 與既有測試不受影響 | Unit 245/245、F01 Integration 35/35 (+3 skip)、QA F01 Acceptance 50/50 (+1 skip) | 通過 |

---

## 5. 缺陷

| ID | 標題 | 嚴重度（Critical/High/Medium/Low） | 重現步驟 | 預期 | 實際 | 狀態 |
| --- | --- | --- | --- | --- | --- | --- |
| *(無產品功能缺陷)* | — | — | — | — | — | — |

> **已知環境驗證缺口（非程式碼缺陷，風險等級 Medium）**：
> - 與 F01 相同，本機 Windows 11 未啟用「開發人員模式」，無法建立實體符號連結，導致 `SkillHub.Web.IntegrationTests` 中 1 項 `SKILL.md` 符號連結逃逸測試（及 F01 既有 4 項符號連結測試）標記 `[SKIP]`（未測）。須於 `003-registry-ci-gate` 的 GitHub Actions `ubuntu-latest` runner 上實際補跑確認 0 skipped。
>
> **HTTP/1.1 大封包早期拒絕備註（非缺陷，供維運／API 呼叫者知悉）**：
> - 當非瀏覽器客戶端（未帶 `Expect: 100-continue`）送出超過 Kestrel 2 MiB 上限的請求時，Kestrel 立即回應 `413 SH-E202` 並關閉連線；帶 `Expect: 100-continue`（如 `curl` 預設行為）可穩定收到 `413 SH-E202` JSON。瀏覽器前端則在送出前即以 1 MiB 攔截。

---

## 6. 放行判斷

- **驗收情境（User Stories）**：通過 **19 / 19**（P1：**11 / 11 通過**、P2：**8 / 8 通過**；失敗 0、未測 0）
- **QA 黑箱驗收測試套件（F01 + 006）**：通過 **58 / 59**、失敗 **0**、略過 **1**（F01 Windows 符號連結權限）
- **真實瀏覽器（Chromium 1248）驗證**：目錄、768px 窄螢幕、格式說明、XSS Console 0 執行 **全數通過**
- **未解決 Critical / High 缺陷**：**0**
- **已知問題與緩解**：
  1. 實體 OS 符號連結逃逸測試於 Windows 本機受權限限制未測；緩解：於 `003` GitHub Actions `ubuntu-latest` CI 納入全套 `.NET`（含 `tests/acceptance`）與 `npm test`，確保 0 skipped 驗證。
  2. `SC-004` 依規格明定為試用期指標，由 PM 於試用階段量測。
- **需 PM 決策的商業風險**：無阻塞性商業風險；請 PM 確認以「003 Linux CI 補跑實體符號連結測試」為條件放行 `006-web-ui`（並確認 `main` 工作目錄先前未 commit 的 `AGENTS.md` 修改）。
- **最終結論**：**Conditional Go（放行，對應 `VERIFY: GO`）**。
