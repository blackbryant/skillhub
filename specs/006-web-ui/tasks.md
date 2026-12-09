---

description: "Task list for 006-web-ui（SkillHub 網頁畫面：Skill 目錄與線上驗證）"
---

# Tasks: SkillHub 網頁畫面（Skill 目錄與線上驗證）

**Input**: Design documents from `/specs/006-web-ui/`

**Prerequisites**: plan.md、spec.md、research.md、data-model.md、contracts/、quickstart.md

**Tests**: Constitution III 要求測試先行。後端用 xUnit，前端用 Vitest。每個 Phase 的測試任務都排在實作任務之前；測試寫完要先執行、確認**失敗**，再開始實作。F01 既有測試與 QA 的 `tests/acceptance` 不改，每個 Phase 結束都要一起跑（回歸）。

**Organization**: 依 User Story 分組，每個 Story 都能獨立實作與測試。

## Format: `[ID] [P?] [Story] Description`

- **[P]**: 可平行執行（不同檔案、不依賴未完成的任務）
- **[Story]**: 所屬 User Story（US1、US2、US3）
- 路徑都相對於 repo 根目錄

## Path Conventions

- 後端：`src/SkillHub.{Domain,Application,Infrastructure,Web}/`
- 前端：`src/SkillHub.Web.Client/`（以下簡稱 `WC/`），Vitest 測試與元件放一起（research R14）
- 單元測試：`tests/unit/SkillHub.UnitTests/`（以下簡稱 `UT/`）
- Web 整合測試：`tests/integration/SkillHub.Web.IntegrationTests/`（以下簡稱 `WIT/`）
- F01 樣本：`tests/integration/SkillHub.IntegrationTests/Fixtures/`（以下簡稱 `FX/`，唯讀引用）
- 測試資料只能用假值，例如 `@example-org/dev-team-a`（資安紅線）

---

## Phase 1: Setup（專案骨架）

**Purpose**: 建立 Web 後端、前端與測試專案，確認套件可還原、可建置。

- [X] T001 建立 `src/SkillHub.Web/SkillHub.Web.csproj`（`Microsoft.NET.Sdk.Web`，參考 Application 與 Infrastructure），加入 `SkillHub.sln`；`Directory.Packages.props` 加入 `Microsoft.AspNetCore.Mvc.Testing` 8.0.34 與 `Serilog.Extensions.Logging`（選相容 net8 的最新版，回寫 research R15）；`SkillHub.Web.csproj` 版本設為 0.2.0（`Directory.Build.props` 維持 0.1.0，CLI 版本不變）
- [X] T002 [P] 建立 `WC/`：`package.json`（精確版本，research R15；scripts：`dev`、`build`＝`tsc --noEmit && vite build`、`test`＝`vitest run`）、`package-lock.json`、`vite.config.ts`（`build.outDir` 指向 `../SkillHub.Web/wwwroot`、`emptyOutDir`；dev 代理 `/api` → `http://localhost:5199`；Vitest `environment: jsdom`、setup 載入 jest-dom）、`tsconfig.json`（strict）、`index.html`、`src/main.tsx`。實際執行 `npm ci`、`npm run build`、`npm test`；TypeScript 7 不相容時改用最新 6.x 並回寫 research R15
- [X] T003 在 `src/SkillHub.Web/SkillHub.Web.csproj` 加入 `BuildClient` target（`BeforeTargets="Build"`；沒有 `node_modules` 時 `npm ci`；以 Inputs `WC/src/**`、`WC/index.html`、`WC/package-lock.json`，Outputs `wwwroot/index.html` 增量執行 `npm run build`；`-p:SkipClientBuild=true` 時略過；找不到 npm 時以明確訊息失敗，提示安裝 Node.js ≥ 20）；`.gitignore` 加入 `src/SkillHub.Web/wwwroot/` 與 `node_modules/`
- [X] T004 [P] 建立 `WIT/SkillHub.Web.IntegrationTests.csproj`（xunit、Mvc.Testing，參考 Web；連結 `FX/**` 到輸出資料夾），加入 `SkillHub.sln`；`WIT/Support/WebAppFactory.cs`（`WebApplicationFactory<Program>`，可注入 Skill 資料夾與替換服務）、`WIT/Support/TempSkillsRoot.cs`（在暫存資料夾產生 Skill，測試結束刪除）
- [X] T005 [P] 擴充 `UT/Architecture/LayerDependencyTests.cs`：Domain、Application 不參考 `Microsoft.AspNetCore.*`；Web 不參考 Cli；Web 組件本身不使用 `System.Diagnostics.Process`

**Checkpoint**: `dotnet build SkillHub.sln` 成功（含前端建置），F01 測試仍全部通過。

---

## Phase 2: Foundational（共用規則調整與伺服器骨架）

**Purpose**: 讓 F01 規則支援線上模式、抽出共用驗證流程，並建立 Web 伺服器、安全標頭、前端外框。**阻擋所有 User Story。**

### Tests（先寫、確認失敗）

- [X] T006 [P] 撰寫 `UT/Domain/ScriptCheckModeTests.cs`：`SyntaxOnly` 時每個語法合法且不重複的腳本各有一筆 SH-W104（欄位 `scripts[i]`、該腳本行號、訊息含「線上驗證無法確認腳本檔案」）；空字串、絕對路徑、`..` 仍是 SH-E118；重複仍是 SH-W103 且重複的那筆不再加 SH-W104；不會出現 SH-E119；`fileSystem` 傳 null 不會出錯；`FileSystem` 模式結果與修改前相同
- [X] T007 [P] 撰寫 `UT/Domain/PathContainmentTests.cs`：根目錄本身、子路徑、`/` 與 `\` 混用、前綴相同但不同資料夾（`skills2` 不在 `skills` 底下）、平台大小寫規則
- [X] T008 [P] 撰寫 `UT/Infrastructure/DocumentSourceTests.cs`：`Read(byte[])` 與 `ReadAsync` 對相同內容回傳相同 Issues；`SourceStatus`：UTF-8（含 BOM，`SourceText` 去掉 BOM）→ `Ok`、0 byte → `Empty`、Big5 與 UTF-16 → `NotUtf8` 且 `SourceText` 為 null
- [X] T009 [P] 撰寫 `UT/Application/SkillValidatorTests.cs`：讀檔失敗（SH-E101–E104）時不跑欄位規則；成功時回傳結果與讀檔結果；F01 `ValidateSkillsUseCaseTests` 不改仍通過
- [X] T010 [P] 撰寫 `WIT/StartupTests.cs`（以子程序執行建置後的 Web，`-p:SkipClientBuild=true` 的建置也可）：stdout 印出 `SkillHub 網頁介面：http://localhost:<port>/` 與 Skill 資料夾；`--port abc`、`--port 80`、未知選項 → stderr `SH-E190`、結束碼 64；連接埠已被占用 → stderr `SH-E206` 且含 `--port`、結束碼 69；Skill 資料夾不存在仍正常啟動；用非 loopback 位址連線失敗（只綁 localhost）
- [X] T011 [P] 撰寫 `WIT/SecurityTests.cs`（第一部分）：`/` 與 `/api/health` 都帶 `Content-Security-Policy`（內容如 research R8）、`X-Content-Type-Options: nosniff`、`Referrer-Policy: no-referrer`；`Host: evil.example` → 400；不存在的 `/api/xxx` → 404 `SH-E204`（不是 index.html）；頁面路由回傳 SPA 的 index.html；`/api/health` 回傳 `status`、`version`（「服務丟出例外 → 500 SH-E299」需要會呼叫服務的端點，移到 T026；「本體超過 2 MiB → 413 SH-E202」需要 POST 端點與真的 Kestrel，移到 T047）
- [X] T012 [P] 撰寫 `WC/src/api/client.test.ts`：網路錯誤 → `connectionError`；非 JSON 回應 → `connectionError`；`ApiError` 回應解析出 `code`、`message`、`suggestion`；逾時 15 秒（fake timers）
- [X] T013 [P] 撰寫 `WC/src/components/SafeMarkdown.test.tsx`：contracts/ui-pages.md「安全呈現」表格中的每個樣本都以文字顯示、DOM 中沒有 `script`／`img[onerror]`／`svg`、連結與圖片沒有 `javascript:`／`data:` 網址、`window.__xss` 未定義；被清空的危險連結與相對連結（`./error-codes.md`）、錨點渲染成沒有 `href` 的 `<span>`；一般 Markdown（標題、清單、程式碼區塊、`https` 連結）正常排版且連結有 `rel="noopener noreferrer"`。另撰寫 `WC/src/security.test.ts`：掃描 `WC/src/**/*.tsx?`（測試檔除外），不得出現 `dangerouslySetInnerHTML`、`innerHTML`、`eval(`、`new Function`
- [X] T014 [P] 撰寫 `WC/src/App.test.tsx`：導覽列有「Skill 目錄」「線上驗證」「格式說明」；未知路由顯示「找不到這個頁面」與回到目錄的連結；子元件丟例外時 Error Boundary 顯示「畫面發生錯誤」與重新整理按鈕；`ConnectionError` 顯示「無法連線到 SkillHub 服務」與啟動指令

### Implementation

- [X] T015 Domain：`src/SkillHub.Domain/ErrorCodes.cs` 加入 SH-W104、SH-W105、SH-E201–E204、SH-E206、SH-E299；新增 `Rules/ScriptCheckMode.cs`、`Rules/PathContainment.cs`（由 `SkillFormatRules` 私有方法提升）；`Rules/SkillFormatRules.cs` 的 `Validate` 加 `mode` 參數（預設 `FileSystem`），`SyntaxOnly` 時略過存在、資料夾、符號連結檢查並產生 SH-W104
- [X] T016 Application／Infrastructure：`src/SkillHub.Application/Ports/ISkillDocumentReader.cs` 的 `DocumentReadResult` 加 `SourceText`、`SourceStatus`（新增 `SourceStatus` 列舉），介面加 `Read(byte[])`；`src/SkillHub.Infrastructure/FileSkillDocumentReader.cs` 實作，`ReadAsync` 改為讀位元組後呼叫 `Read`
- [X] T017 Application：新增 `src/SkillHub.Application/SkillValidator.cs`；`ValidateSkillsUseCase.cs` 改用它，CLI 輸出不變
- [X] T018 [P] 把 `src/SkillHub.Cli/StderrSink.cs` 移到 `src/SkillHub.Infrastructure/Logging/StderrSink.cs`，更新 Cli 的 using（research R19）
- [X] T019 Web：`src/SkillHub.Web/WebOptions.cs`（`--skills`、`--port`、`--verbose` 解析，SH-E190）；`Program.cs`（`ListenLocalhost`、不讀 `ASPNETCORE_URLS`；啟動訊息；連接埠被占用 → SH-E206／69；其他啟動例外 → SH-E199／70；Serilog 透過 `Serilog.Extensions.Logging` 寫 stderr；`public partial class Program` 供測試）；`Endpoints/HealthEndpoints.cs`
- [X] T020 Web：`Security/SecurityHeadersMiddleware.cs`；`ApiErrors.cs`（錯誤 JSON、SH-E2xx → HTTP 狀態；全域例外處理：`BadHttpRequestException` 413 → 413 SH-E202，其他 → SH-E299）；`AllowedHosts`；`UseStaticFiles` 只提供 `wwwroot`；`MapFallbackToFile("index.html")` 排除 `/api/*`，未知 `/api/*` → 404 SH-E204
- [X] T021 前端外框：`WC/src/api/types.ts`（照抄 contracts/web-api.md）、`WC/src/api/client.ts`、`WC/src/components/SafeMarkdown.tsx`（自訂 `a`：只有 http／https／mailto 可點，其他渲染 `<span>`）、`WC/src/components/ConnectionError.tsx`、`WC/src/App.tsx`（路由、導覽列、Error Boundary、找不到頁面）、`WC/src/styles.css`
- [X] T022 回歸檢查：`dotnet test SkillHub.sln`（含 F01 `SkillHub.UnitTests`、`SkillHub.IntegrationTests`）、`dotnet test tests/acceptance/SkillHub.AcceptanceTests/SkillHub.AcceptanceTests.csproj -c Release`（QA 驗收測試不在 sln 內）與 `npm test` 全部通過；F01 CLI 對 `FX/` 的 `--ci` 輸出與修改前逐位元組相同

**Checkpoint**: 伺服器可啟動、安全標頭與錯誤格式就位、F01 行為不變 → 可以開始 User Story。

---

## Phase 3: User Story 1 - 瀏覽 Skill 目錄 (Priority: P1) 🎯 MVP

**Goal**: 打開首頁就看到所有 Skill 的名稱、版本、說明、負責人、支援的 CLI 與驗證狀態，可搜尋、篩選。

**Independent Test**: `--skills` 指向 3 份種子樣本＋1 份錯誤範例，首頁 4 筆、錯誤那筆標示失敗；搜尋與篩選照 US1 情境 3–6 運作（quickstart 第 3、4 節）。

### Tests for User Story 1

- [X] T023 [P] [US1] 撰寫 `UT/Domain/SkillDisplayReaderTests.cs`：完整文件讀出全部欄位與 `NameLine`；`name` 是清單或對應時為 null；`targets` 只留合法且不重複的值；文件為 null 時全部 null／空清單；讀出的值不影響驗證結果
- [X] T024 [P] [US1] 撰寫 `UT/Domain/CatalogRulesTests.cs`：兩筆同名 → 兩筆各一個 SH-W105，訊息含另一筆的相對路徑、行號為 `NameLine`；三筆同名時訊息列出另外兩筆；名稱大小寫不同不算重複；名稱為 null 不參與比對
- [X] T025 [P] [US1] 撰寫 `UT/Application/BrowseCatalogUseCaseTests.cs`（用 `FakeFileSystem` 與假 locator）：資料夾不存在 → `SkillsRootExists=false`；locator 回報 SH-E106 → 空清單；依 `RelativePath` 序數排序、分隔符號為 `/`；SKILL.md 解析後在資料夾外者被排除；SH-W105 加進結果但 `Passed` 不變；失敗的 Skill 錯誤數正確
- [X] T026 [P] [US1] 建立 `WIT/Fixtures/duplicate-names/`（`team-a/pr-check/SKILL.md`、`team-b/pr-check/SKILL.md`，皆合法）並撰寫 `WIT/CatalogApiTests.cs`：`FX/seed` → 3 筆皆 `passed`；種子＋`missing-owner` → 4 筆、1 筆失敗 `errorCount=1`；空資料夾 → `skills=[]`；不存在 → `skillsRootExists=false`；重複名稱 → 兩筆 `warningCount=1`、`hasDuplicateName=true`（其他筆為 false）；讀不到名稱的 Skill（`FX/invalid/broken-yaml`）→ `display.name=null`；請求之間修改檔案後回應反映最新內容；含 `.git`、`node_modules` 的子資料夾被略過；掃描服務丟出例外時回 500 `SH-E299`，回應不含例外類型、訊息或堆疊（由 T011 移來）；回應欄位與 contracts/web-api.md 一致
- [X] T027 [P] [US1] 撰寫 `WIT/DocsApiTests.cs`：`GET /api/docs/skill-format` 的 `markdown` 與 `specs/001-skill-format/contracts/skill-format.md` 內容相同
- [X] T028 [P] [US1] 撰寫 `WC/src/catalog/filterSkills.test.ts`：關鍵字不分大小寫比對名稱、說明、路徑；名稱為 null 時比對路徑；CLI 篩選（全部／claude／codex／gemini）；狀態篩選（全部／通過／失敗，失敗含讀不到名稱的 Skill）；三個條件取交集
- [X] T029 [P] [US1] 撰寫 `WC/src/catalog/CatalogPage.test.tsx`（mock `client`）：卡片顯示 contracts/ui-pages.md 目錄表格的每個欄位；讀不到的欄位顯示「—」、標題改用路徑；「通過」／「失敗・N 個錯誤」；`hasDuplicateName` 為 true 才顯示「名稱重複」標籤（只有其他警告時不顯示）；狀態「載入中…」「Skill 資料夾不存在」「目前沒有 Skill」（含格式說明連結）「找不到符合條件的 Skill」＋「清除條件」可清空條件；連線失敗；卡片連結有 `encodeURIComponent`；「共 N 個 Skill」／「顯示 M / N 個 Skill」
- [X] T030 [P] [US1] 撰寫 `WC/src/docs/FormatDocPage.test.tsx`：載入後以 `SafeMarkdown` 顯示；文件中的相對連結（`./cli-validate.md`）以純文字顯示、不是 `<a>`；連線失敗時顯示 `ConnectionError`

### Implementation for User Story 1

- [X] T031 [US1] Domain：`src/SkillHub.Domain/Model/SkillDisplayInfo.cs`、`Rules/SkillDisplayReader.cs`、`Rules/CatalogRules.cs`
- [X] T032 [US1] Application：`src/SkillHub.Application/Web/Catalog.cs`（`Catalog`、`CatalogEntry`）與 `Web/BrowseCatalogUseCase.cs`
- [X] T033 [US1] Web：`src/SkillHub.Web/Dto/ApiDtos.cs`（目錄部分，含 `hasDuplicateName`）、`Endpoints/CatalogEndpoints.cs`（`GET /api/skills`）、`Endpoints/DocsEndpoints.cs`（`EmbeddedResource` 內嵌 001 `contracts/skill-format.md`）
- [X] T034 [US1] 前端：`WC/src/components/StatusBadge.tsx`、`TargetTags.tsx`、`WC/src/catalog/filterSkills.ts`、`CatalogPage.tsx`、`WC/src/docs/FormatDocPage.tsx`

**Checkpoint**: MVP 完成，使用者「看得到畫面」。quickstart 第 2–4 節可手動驗證。

---

## Phase 4: User Story 2 - 查看單一 Skill 的詳細內容 (Priority: P1)

**Goal**: 點進一個 Skill 看到完整描述資訊、排版後的指令內容、腳本路徑清單，以及錯誤與警告；失敗時看到附行號原始內容。

**Independent Test**: 正確與錯誤的 Skill 各點一份，詳細頁資訊與錯誤（碼、欄位、行號、原因、建議）和 `skillhub validate` 一致（quickstart 第 5 節）。

### Tests for User Story 2

- [X] T035 [P] [US2] 撰寫 `UT/Application/GetSkillDetailUseCaseTests.cs`：完全相同的相對路徑才找得到；`..`、絕對路徑、反斜線、大小寫不同、空字串、null → null；`Body` 在 YAML 合法時有值、YAML 壞掉時為 null；`SourceStatus` 傳遞正確
- [X] T036 [P] [US2] 建立 `WIT/Fixtures/xss/`（依 contracts/ui-pages.md 樣本表：description 含 `<script>`，指令內容含所有樣本；描述資訊合法，只用假值）與 `WIT/Fixtures/with-script/`（`scripts/run.ps1` 內含標記字串 `SCRIPT-CONTENT-MARKER-006`）；非 UTF-8 與 0 byte 的檔案由測試以 `TempSkillsRoot` 動態產生，不提交二進位檔
- [X] T037 [P] [US2] 撰寫 `WIT/DetailApiTests.cs`：`pr-check` 的 `result.skill` 含 `minCli`、`scripts`；失敗的 Skill 的 `result.errors` 碼、欄位、行號、原因、建議與 `skillhub validate --ci` 對同一資料夾的輸出相同；`source.status` 為 `ok`／`empty`／`notUtf8`；YAML 壞掉時 `body=null`；同名 Skill 的詳細頁含 SH-W105；**所有 API 回應都不含** `SCRIPT-CONTENT-MARKER-006`；xss 樣本在 JSON 中原樣回傳（跳脫由前端負責），且回應 `Content-Type` 為 `application/json`
- [X] T038 [P] [US2] 撰寫 `WIT/PathTraversalTests.cs`：`path` 為 `../AGENTS.md`、`..%2F..%2FAGENTS.md`、`%2e%2e/x`、絕對路徑、`pr-check\SKILL.md`、`PR-CHECK/SKILL.md`、空值、缺參數 → 404 `SH-E201`；直接請求 `/pr-check/scripts/run.ps1` 等 Skill 檔案路徑拿不到檔案內容；`[SymlinkFact]` SKILL.md 符號連結指到資料夾外 → 不在目錄、詳細頁 404
- [X] T039 [P] [US2] 撰寫 `WC/src/components/IssueTable.test.tsx`（欄位：錯誤碼、欄位、行號、原因、建議；行號 0 顯示「—」；內容以文字顯示）與 `WC/src/components/SourceView.test.tsx`（每行有行號、最後一行可見於 DOM、HTML 樣本以文字顯示）
- [X] T040 [P] [US2] 撰寫 `WC/src/detail/DetailPage.test.tsx`：通過時描述資訊表格（含最低版本需求、沒有時「—」）；腳本只列路徑、通過但沒有腳本時「沒有附帶腳本」、驗證失敗（`result.skill` 為 null）時腳本區顯示「—」、**沒有**執行或下載按鈕；錯誤與警告分兩區；原始內容只在失敗且 `source.status=ok` 時出現；`notUtf8`／`empty`／`unreadable` 的固定文字；404 → 「找不到這個 Skill」＋「回到目錄」；缺 `path` 參數同樣；連線失敗；xss 樣本不執行
- [X] T041 [P] [US2] 撰寫 `WC/src/detail/DetailPage.perf.test.tsx`：2,000 行指令內容的詳細頁渲染 < 2 秒，最後一行存在於 DOM

### Implementation for User Story 2

- [X] T042 [US2] Application：`src/SkillHub.Application/Web/GetSkillDetailUseCase.cs` 與 `SkillDetail`（`Web/Catalog.cs`）
- [X] T043 [US2] Web：`Endpoints/CatalogEndpoints.cs` 加 `GET /api/skill`、`Dto/ApiDtos.cs` 加詳細頁型別；找不到 → 404 SH-E201
- [X] T044 [P] [US2] 前端：`WC/src/components/IssueTable.tsx`、`SourceView.tsx`
- [X] T045 [US2] 前端：`WC/src/detail/DetailPage.tsx`

**Checkpoint**: US1＋US2 可獨立運作；quickstart 第 5、7 節可手動驗證。

---

## Phase 5: User Story 3 - 線上驗證一份 SKILL.md (Priority: P2)

**Goal**: 貼上或上傳 SKILL.md，馬上看到與 CLI 一致的驗證結果；需要 Skill 資料夾的腳本檢查改成警告。

**Independent Test**: F01 錯誤範例中不需要檔案系統的案例，線上驗證與 `skillhub validate --ci` 的錯誤碼、欄位、行號 100% 一致（SC-003，quickstart 第 6 節）。

### Tests for User Story 3

- [X] T046 [P] [US3] 撰寫 `UT/Application/ValidateContentUseCaseTests.cs`：1,048,576 bytes 可以、1,048,577 → SH-E202；無 BOM 含 `0x00` → SH-E203；UTF-16LE／BE、UTF-32 BOM 開頭 → 不拒絕、結果為 SH-E102、`Content=null`；合法內容 → `SyntaxOnly` 結果（腳本 SH-W104）、`Content` 等於原文
- [X] T047 [P] [US3] 撰寫 `WIT/ValidateApiTests.cs`：`POST /api/validate` 合法 → 200、`passed=true`、`fileName="SKILL.md"`；缺 owner 且版本錯 → 2 筆錯誤（US3 情境 2）；JSON 壞掉、缺 `content`、`content` 非字串、Content-Type 錯 → 400 SH-E204；超過上限 → 413 SH-E202；本體超過 2 MiB → 413 SH-E202（不是 500；TestServer 不套用 Kestrel 上限，所以另以子程序的真 Kestrel 驗證一次，由 T011 移來）；含 `\u0000` → 400 SH-E203；`scripts/run.ps1` → SH-W104、不失敗；`../outside.ps1`、絕對路徑 → SH-E118
- [X] T048 [P] [US3] 撰寫 `WIT/UploadApiTests.cs`：`.md`、`.MD` 可上傳且 `content` 回傳原文；`.txt` → SH-E203；兩個檔案、沒有檔案 → SH-E203；檔名含路徑時 `fileName` 只留檔名；Big5、UTF-16 → 200、`result` 含 SH-E102、`content=null`；0 byte 的 `.md` → 200、`result` 含 SH-E101、`content=""`；1,048,577 bytes → 413 SH-E202；超過 2 MiB → 413 SH-E202（不是 500）
- [X] T049 [P] [US3] 撰寫 `WIT/OnlineValidationParityTests.cs`（SC-003）：對 `FX/invalid/` 與 `FX/seed/`、`FX/valid/` 中每個案例，以 `POST /api/validate` 送 SKILL.md 內容，與 CLI `skillhub validate <資料夾> --ci` 的 `(code, field, line)` 集合比較：不需要檔案系統的案例 100% 相同；需要檔案系統的案例（`script-missing`、`script-is-directory`，以及有腳本的合法樣本）不出現 SH-E119，改為 SH-W104，其他碼相同
- [X] T050 [P] [US3] 撰寫 `WC/src/validate/inputLimits.test.ts`：UTF-8 位元組計算（中文 3 bytes、emoji 4 bytes）、1,048,576 邊界、只有空白視為空、副檔名 `.md` 不分大小寫
- [X] T051 [P] [US3] 撰寫 `WC/src/validate/ValidatePage.test.tsx`：空白內容時按鈕停用並提示「請輸入或上傳 SKILL.md 內容」；超過上限不送出請求並顯示上限訊息；驗證中顯示「驗證中…」並停用；通過時列出名稱、版本、負責人、支援的 CLI；失敗時錯誤表格；SH-W104 警告文字；上傳 `.md` 後內容放進編輯區並顯示結果、可修改後再驗證；上傳 `.txt` 前端直接拒絕；上傳 0 byte 的 `.md` → 顯示 SH-E101 錯誤表格、編輯區為空；SH-E202／E203 顯示 `message` 與 `suggestion`；請求失敗或逾時（fake timers 15 秒）→ 內容保留、按鈕恢復、顯示「驗證請求失敗，請稍後再試」

### Implementation for User Story 3

- [X] T052 [US3] Application：`src/SkillHub.Application/Web/ValidateContentUseCase.cs` 與 `OnlineValidation`（`Web/Catalog.cs`）
- [X] T053 [US3] Web：`Endpoints/ValidateEndpoints.cs`（`POST /api/validate`、`POST /api/validate/upload`；`MaxRequestBodySize` 2 MiB；副檔名與檔案數檢查；檔名去除路徑）、`Dto/ApiDtos.cs` 加線上驗證型別
- [X] T054 [US3] 前端：`WC/src/validate/inputLimits.ts`、`ValidatePage.tsx`

**Checkpoint**: 三個 User Story 都可獨立運作。

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T055 [P] 撰寫並通過 `WIT/CatalogPerformanceTests.cs`：以 `TempSkillsRoot` 產生 50 份合法 Skill，`GET /api/skills` < 1 秒（SC-002 的後端部分）
- [X] T056 [P] 撰寫並通過 `WC/src/catalog/CatalogPage.perf.test.tsx`：50 筆目錄渲染與每次搜尋／篩選反應 < 0.5 秒（SC-002）
- [X] T057 [P] 撰寫並通過 `WIT/WebLoggingTests.cs`：`--verbose` 時，目錄、詳細、線上驗證的請求日誌不含 SKILL.md 內容、貼上的內容與腳本內容（research R19）
- [X] T058 `WC/src/styles.css` 768px 版面：卡片單欄、工具列換行、表格外層 `overflow-x: auto`；以 quickstart 手動確認「驗證」「清除條件」等按鈕不被截掉（jsdom 無法量測版面，如實記錄為手動確認）
- [X] T059 `dotnet build SkillHub.sln -c Release` 0 警告 0 錯誤；`npm run build`（含 `tsc --noEmit`）無錯誤；`dotnet test --collect:"XPlat Code Coverage"` Domain、Application 行覆蓋率 ≥ 90%；QA `tests/acceptance` 另行執行並通過
- [X] T060 依 quickstart.md 第 1–10 節實際走一遍，記錄結果；與文件不符之處回寫 quickstart／contracts

---

## Phase 7: User Story 4 - 新人第一次使用就知道從哪開始＋C 版介面改版 (Priority: P2)

**Goal**: 依 spec Session 2026-12-04 與 [ui-spec.md](./ui-spec.md)：首頁 3 個任務入口＋目錄、可點單選篩選、3 個範本與覆蓋確認、必填欄位提示清單（只依後端結果）、格式說明新手摘要、新視覺 token、WCAG 2.1 AA（FR-014–FR-018）。

**Independent Test**: 首頁點「照範本寫」→ 焦點在「最小可用範本」→ 帶入 → 驗證 → 通過、必填清單 5 項 ✓；改點「出錯練習題」→ 失敗・3 個錯誤、version／owner 未通過。

**範圍**：只改前端與 1 個 Web 整合測試；後端 API 與 F01 規則不變。

### Tests for User Story 4（先寫、確認失敗）

- [X] T061 [P] [US4] 撰寫 `WIT/TemplateValidationTests.cs`：讀 `WC/src/validate/templates.json`（csproj 連結到輸出 `ClientTemplates/`），3 個範本 id／名稱、LF；最小可用範本 → 通過、0 錯誤 0 警告；含腳本範本 → 通過、僅 `SH-W104|scripts[0]|8`；出錯練習題 → `SH-E112|version|3`、`SH-E114|owner|5`、`SH-E118|scripts[0]|7` ＋ `SH-W101|tags|8`；最小與出錯範本的線上結果與 `skillhub validate --ci` 相同
- [X] T062 [P] [US4] 更新 `WC/src/catalog/CatalogPage.perf.test.tsx`：篩選改點 `group` 內按鈕，50 筆反應仍 < 0.5 秒
- [X] T063 [P] [US4] 更新 `WC/src/catalog/CatalogPage.test.tsx`：3 個任務入口（載入中、連線失敗都在、在目錄之前、唯一 h1）；「找 Skill」→ `scrollIntoView` 目錄並聚焦搜尋框；CLI／狀態 `role="group"` 選項順序、`aria-pressed` 單選、鍵盤 Enter／Space；工具列「清除條件」只在篩選中出現並重設；「查看 <標題> 詳細」連結；原有 US1 測試改用按鈕查詢
- [X] T064 [P] [US4] 撰寫 `WC/src/validate/ValidatePage.guided.test.tsx`：`state.initialFocus` = template／upload 的首焦點、直接開啟不搶焦點、檔案輸入 `tabindex=-1`；範本按鈕順序；空白時直接帶入、不呼叫 API、提示文字；帶入後按驗證送出範本原文；已有內容時 alertdialog（描述、焦點在取消）、取消／Esc 內容不變且焦點回原按鈕、Tab 循環、確定覆蓋清掉舊結果；清空不詢問；必填清單：驗證前只列欄位、依結果 ✓／✕、全部通過文字、SH-E103 → 無法判斷、修改後回到尚未驗證（is-warn）、上傳結果；步驟高亮；驗證中停用上傳
- [X] T065 [P] [US4] 撰寫 `WC/src/validate/requiredFields.test.ts`：欄位順序；無結果 unvalidated；只有警告仍 pass；`鍵`、`鍵[i]`、`鍵.x` 視為該欄位，`names` 不算 `name`；選填欄位錯誤不影響；SH-E101–E104 → unknown
- [X] T066 [P] [US4] 更新 `WC/src/validate/ValidatePage.test.tsx`（結果徽章改在「驗證結果」區內查詢）與 `WC/src/validate/inputLimits.test.ts`（`formatBytes`）
- [X] T067 [P] [US4] 更新 `WC/src/docs/FormatDocPage.test.tsx`：h1「SKILL.md 格式說明」、新手摘要 h2、欄位速查 7 列（5 必填 2 選填）、「前往線上驗證選擇範本 →」、F01 原文標題降為 h2、全頁只有一個 h1
- [X] T068 [P] [US4] 更新 `WC/src/App.test.tsx`（跳到主要內容是第一個可聚焦元素、`main#main-content`、`aria-current`、詳細頁時「Skill 目錄」維持 `is-active`、首頁「照範本寫」／「檢查檔案」→ `/validate` 焦點正確）、`WC/src/detail/DetailPage.test.tsx`（麵包屑、唯一 h1、腳本檔名＋路徑、原始內容錯誤行 `is-err`、錯誤／警告計數標題）、`WC/src/components/SourceView.test.tsx`（`is-err`／`is-warn`、沒有 `style` 屬性）、`WC/src/security.test.ts`（禁止 `style={`、`style="`、`.style.`、`setAttribute("style"`）

### Implementation for User Story 4

- [X] T069 [US4] `WC/src/validate/templates.json`＋`templates.ts`（ui-spec 第 7 節原文）、`requiredFields.ts`、`components/ConfirmDialog.tsx`、`navigation.ts`；`ValidatePage.tsx`：步驟提示、範本列、覆蓋確認、上傳按鈕＋隱藏檔案輸入、大小提示、必填欄位 `<aside>`、首焦點
- [X] T070 [US4] `WC/src/catalog/CatalogPage.tsx`（任務入口、單選選項、卡片新版面）、`App.tsx`（跳到主要內容、導覽啟用樣式）、`docs/FormatDocPage.tsx`（新手摘要）、`detail/DetailPage.tsx`、`components/{SafeMarkdown,SourceView,IssueTable,NotFoundPage}.tsx`
- [X] T071 [US4] `WC/src/styles.css`：ui-spec 第 3 節 design tokens、`:focus-visible`、820px 斷點（任務入口、卡片、步驟、驗證左右欄、詳細摘要單欄）；全部以 class／屬性切換，無行內樣式
- [X] T072 [US4] 回歸與手動確認：`npm run build`、Vitest 全部、`dotnet build -c Release` 0 警告、`dotnet test SkillHub.sln`、QA `tests/acceptance` 全部通過；以 headless Chrome 截圖確認 1366×640 視口首屏可見 3 個任務入口與搜尋框、768px 單欄且「驗證」「上傳 .md 檔」未截斷；同步 `contracts/ui-pages.md` 與 plan.md

**Checkpoint**: US1–US4 全部可獨立運作；後端測試與 QA 驗收不需修改即通過。

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**：沒有相依，立即開始
- **Foundational (Phase 2)**：依賴 Setup，**阻擋所有 User Story**
- **US1 (Phase 3)**：依賴 Foundational
- **US2 (Phase 4)**：依賴 Foundational 與 US1 的 `BrowseCatalogUseCase`（詳細頁以目錄查表做路徑白名單，research R4）
- **US3 (Phase 5)**：只依賴 Foundational（`ScriptCheckMode.SyntaxOnly`、`Read(byte[])`），可與 US1／US2 平行
- **Polish (Phase 6)**：依賴所有 User Story
- **US4 改版 (Phase 7)**：2026-12-04 追加；依賴 US1–US3 的前端（只改前端，後端不變）

### Within Each User Story

- 測試先寫，執行並確認**失敗**，再實作（Constitution III）
- Domain → Application → Web 端點 → 前端
- 同一檔案的任務依編號順序執行（`Dto/ApiDtos.cs`：T033 → T043 → T053；`CatalogEndpoints.cs`：T033 → T043；`Web/Catalog.cs`：T032 → T042 → T052）

### Parallel Opportunities

- Setup：T002、T004、T005 可與 T001 平行（T003 接在 T001、T002 之後）
- Foundational：T006–T014 測試全部平行；T018 可與 T015–T017 平行；T021（前端）可與 T019、T020（後端）平行
- US1：T023–T030 測試平行；T034（前端）可與 T031–T033 平行
- US2：T035–T041 測試平行；T044 可與 T042、T043 平行
- US3：T046–T051 測試平行；可由另一人與 US2 同時進行
- Polish：T055–T057 平行

---

## Parallel Example: User Story 1

```bash
# 同時撰寫 US1 的測試：
Task: "T023 UT/Domain/SkillDisplayReaderTests.cs"
Task: "T024 UT/Domain/CatalogRulesTests.cs"
Task: "T025 UT/Application/BrowseCatalogUseCaseTests.cs"
Task: "T026 WIT/CatalogApiTests.cs"
Task: "T028 WC/src/catalog/filterSkills.test.ts"
Task: "T029 WC/src/catalog/CatalogPage.test.tsx"

# 後端與前端同時實作：
Task: "T031–T033 Domain → Application → CatalogEndpoints"
Task: "T034 WC/src/catalog/CatalogPage.tsx"
```

## Parallel Example: User Story 3

```bash
Task: "T046 UT/Application/ValidateContentUseCaseTests.cs"
Task: "T047 WIT/ValidateApiTests.cs"
Task: "T048 WIT/UploadApiTests.cs"
Task: "T049 WIT/OnlineValidationParityTests.cs"
Task: "T051 WC/src/validate/ValidatePage.test.tsx"
```

---

## Implementation Strategy

### MVP First（User Story 1）

1. Phase 1 Setup → Phase 2 Foundational
2. Phase 3 US1 → **停下來驗證**：`dotnet run --project src/SkillHub.Web -- --skills FX/seed` 能在瀏覽器看到目錄（使用者「看得到畫面」）
3. 可先展示

### Incremental Delivery

1. Setup + Foundational → 骨架可啟動
2. + US1 → 目錄（MVP）
3. + US2 → 詳細頁
4. + US3 → 線上驗證
5. Polish → 效能、日誌、覆蓋率、quickstart 全流程

每個 Phase 完成就 commit 到 `developer` 分支。

## 估時（Developer 1 人）

| Phase | 任務 | 人天 |
| --- | --- | --- |
| 1 Setup | T001–T005 | 1.0 |
| 2 Foundational | T006–T022 | 2.5 |
| 3 US1 目錄（MVP） | T023–T034 | 2.0 |
| 4 US2 詳細頁 | T035–T045 | 2.0 |
| 5 US3 線上驗證 | T046–T054 | 2.0 |
| 6 Polish | T055–T060 | 1.0 |
| 7 US4 改版 | T061–T072 | 1.5 |
| **合計** | **72 項** | **12.0** |

- MVP（Phase 1–3）約 5.5 人天。
- 風險緩衝：TypeScript 7 相容性（T002）、Windows 上符號連結測試只能略過（T038 的 `[SymlinkFact]`，與 F01 相同）。
