# Implementation Plan: SkillHub 網頁畫面（Skill 目錄與線上驗證）

**Branch**: `006-web-ui`（實作在 `developer` 分支） | **Date**: 2026-12-03（2026-12-04 補「介面改版」） | **Spec**: [spec.md](./spec.md)、[ui-spec.md](./ui-spec.md)

**Input**: Feature specification from `specs/006-web-ui/spec.md`（Status: Clarified；QA DoR PASS 25/25）

## Summary

在 F01 的 .NET 8 方案中新增一個 **ASP.NET Core 8 Minimal API** 專案 `SkillHub.Web`，以及一個 **React + Vite + TypeScript** 前端 `SkillHub.Web.Client`。前端建置後放進 `SkillHub.Web/wwwroot`，由同一個只聽 localhost 的程序提供，所以 `dotnet run --project src/SkillHub.Web` 一個指令就能啟動（research R1、R11）。

驗證邏輯**完全沿用 F01**：目錄與詳細頁直接走 F01 的掃描、讀檔與 `SkillFormatRules`；線上驗證只多一個 `ScriptCheckMode.SyntaxOnly` 參數，把需要 Skill 資料夾的腳本檢查改成警告 SH-W104（research R2、R3）。Web 層只做 HTTP 轉換、輸入限制與安全標頭。名稱重複以新警告 SH-W105 標示（research R6）。

## Technical Context

**Language/Version**: C# 12 / .NET 8 LTS（後端）；TypeScript（前端，research R15）
**Primary Dependencies**: ASP.NET Core 8（共用框架）、F01 的 Domain／Application／Infrastructure、YamlDotNet、Serilog（沿用）；前端 React 19、react-router-dom 7、react-markdown 10、Vite 8
**Storage**: 無；每次請求重新讀 Skill 資料夾（research R17）
**Testing**: xUnit（Domain／Application 單元測試）＋ `Microsoft.AspNetCore.Mvc.Testing`（API 整合測試）；前端 Vitest + Testing Library（jsdom）
**Target Platform**: 開發者本機 Windows／macOS／Linux，Chrome／Edge 最新版
**Project Type**: Web 應用（本機）：後端 API ＋ 前端 SPA，同一程序提供
**Performance Goals**: 啟動到看到目錄 ≤ 1 分鐘（SC-001）；50 份 Skill 目錄 ≤ 2 秒、搜尋篩選 ≤ 0.5 秒（SC-002）；2,000 行指令內容詳細頁 ≤ 2 秒
**Constraints**: 只聽 localhost、不登入（FR-009）；不執行也不回傳腳本內容（FR-008）；輸入上限 1,048,576 bytes（FR-005）；驗證規則只有一份（FR-006）；Skill 內容不得在瀏覽器執行（SC-005）
**Scale/Scope**: 3 頁（＋格式說明頁）、6 個 API 端點、50 份 Skill 等級

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| 條文 | 要求 | 本計畫的做法 | Phase 0 前 | Phase 1 後 |
| --- | --- | --- | --- | --- |
| I 規格驅動 | spec 完成、無 `[NEEDS CLARIFICATION]`；技術細節寫在 plan/contracts | spec 狀態 Clarified，QA DoR PASS（quality 25/25、requirements 16/16）；spec.md 中 0 個 `NEEDS CLARIFICATION`。React 以外的技術選型都放在本目錄 | ✅ | ✅ |
| II 檔案權責 | 只改 Developer 的檔案 | 本次只新增 plan/research/data-model/contracts/quickstart/tasks。實作只碰 `src/`、`tests/unit/`、`tests/integration/`、根目錄建置檔（`SkillHub.sln`、`Directory.Packages.props`、`.gitignore`）。前端測試放在 `src/SkillHub.Web.Client`（research R14，見 Complexity Tracking）。不改 spec.md、checklists、`tests/acceptance` | ✅ | ✅ |
| III 測試先行 | 每個 User Story 的測試任務排在實作之前；沒跑過的不寫通過 | tasks.md 每個 Phase 先列 xUnit／Vitest 測試任務、再列實作。F01 的 203 個測試與 QA `tests/acceptance` 作為回歸測試。本次不實作，不宣稱任何測試通過 | ✅ | ✅ |
| IV 架構與程式規範 | .NET 8；依賴向內；async I/O；`SH-Exxx` 定義於 contracts；Serilog；套件查證 | `Web → Application → Domain`，Web 與 Cli 一樣是組合根，參考 Infrastructure 只用於 DI 註冊（架構測試擴充：Web 不參考 Cli、Domain／Application 不參考 ASP.NET）。讀檔 async。新錯誤碼見 [contracts/error-codes.md](./contracts/error-codes.md)。日誌用 Serilog（research R19）。npm 與 NuGet 套件的存在、更新日期、授權已查（research R15） | ✅ | ✅ |
| V 簡單優先 | 只做 spec 範圍；新增專案要說明 | 不做登入、版本歷史、安裝按鈕、快取、元件庫、狀態管理函式庫、瀏覽器 E2E（QA 範圍）。新增 2 個專案（Web、Web.Client）與 1 個測試專案，見 Complexity Tracking | ✅ | ✅ |
| 資安紅線 | 不寫真實機密；腳本不執行 | 範例只用 `@example-org/...`；後端不讀腳本內容（`ISkillFileSystem` 只有 bool 方法，F01 架構測試沿用）；靜態檔只從 `wwwroot` 提供；CSP、Host 過濾、只綁 localhost；XSS 樣本測試（research R8、R9） | ✅ | ✅ |
| 品質閘門 #7 | 本地建置 + 單元測試通過 | implement 階段執行，quickstart 第 1 節 | N/A | N/A |

**結果**：Phase 0 前、Phase 1 後都通過，沒有未說明的違反。

## Project Structure

### Documentation (this feature)

```text
specs/006-web-ui/
├── spec.md               # PM（不改）
├── checklists/           # QA（不改）
├── plan.md               # 本檔
├── research.md           # Phase 0：R1–R19 技術決策
├── data-model.md         # Phase 1：新增／修改的實體
├── quickstart.md         # Phase 1：端到端驗證步驟
├── contracts/
│   ├── web-api.md        # 6 個端點、JSON 型別
│   ├── error-codes.md    # SH-W104、SH-W105、SH-E201–E206、SH-E299、結束碼
│   └── ui-pages.md       # 頁面、狀態、固定文字、XSS 樣本
└── tasks.md              # Phase 2（speckit-tasks）
```

### Source Code (repository root)

```text
src/
├── SkillHub.Domain/                         # F01，修改
│   ├── ErrorCodes.cs                        # + SH-W104、SH-W105、SH-E201–E206、SH-E299
│   ├── Model/SkillDisplayInfo.cs            # 新增（只供顯示）
│   └── Rules/
│       ├── ScriptCheckMode.cs               # 新增
│       ├── PathContainment.cs               # 新增（由 SkillFormatRules 私有方法提升）
│       ├── SkillFormatRules.cs              # 修改：mode 參數、SyntaxOnly → SH-W104
│       ├── SkillDisplayReader.cs            # 新增
│       └── CatalogRules.cs                  # 新增：SH-W105
├── SkillHub.Application/                    # F01，修改
│   ├── Ports/ISkillDocumentReader.cs        # + Read(byte[])、SourceText、SourceStatus
│   ├── SkillValidator.cs                    # 新增（由 ValidateSkillsUseCase 抽出）
│   ├── ValidateSkillsUseCase.cs             # 改用 SkillValidator，輸出不變
│   └── Web/
│       ├── Catalog.cs                       # Catalog、CatalogEntry、SkillDetail、OnlineValidation
│       ├── BrowseCatalogUseCase.cs
│       ├── GetSkillDetailUseCase.cs
│       └── ValidateContentUseCase.cs
├── SkillHub.Infrastructure/                 # F01，修改
│   ├── FileSkillDocumentReader.cs           # Read(byte[])、SourceText/Status
│   └── Logging/StderrSink.cs                # 由 Cli 移入，Cli 與 Web 共用
├── SkillHub.Cli/                            # F01，只調整 StderrSink 的 using
├── SkillHub.Web/                            # 新增：ASP.NET Core 8 Minimal API
│   ├── SkillHub.Web.csproj                  # BuildClient target（npm ci / npm run build → wwwroot）
│   ├── Program.cs                           # 參數解析、Kestrel ListenLocalhost、啟動訊息、SH-E206
│   ├── WebOptions.cs                        # --skills、--port 解析（SH-E190）
│   ├── Endpoints/
│   │   ├── HealthEndpoints.cs
│   │   ├── CatalogEndpoints.cs              # GET /api/skills、GET /api/skill
│   │   ├── ValidateEndpoints.cs             # POST /api/validate、/api/validate/upload
│   │   └── DocsEndpoints.cs                 # GET /api/docs/skill-format（內嵌 001 skill-format.md）
│   ├── Dto/ApiDtos.cs                       # 對應 contracts/web-api.md
│   ├── Security/SecurityHeadersMiddleware.cs
│   ├── ApiErrors.cs                         # SH-E2xx → HTTP 狀態與錯誤 JSON
│   └── wwwroot/                             # 前端建置產物（.gitignore）
└── SkillHub.Web.Client/                     # 新增：React + Vite + TypeScript
    ├── package.json / package-lock.json     # 精確版本
    ├── vite.config.ts / tsconfig.json / index.html
    └── src/
        ├── main.tsx / App.tsx               # 路由、導覽列、Error Boundary
        ├── api/types.ts / client.ts         # 型別與 fetch 包裝（逾時、連線失敗）
        ├── components/
        │   ├── SafeMarkdown.tsx             # react-markdown，不開 raw HTML
        │   ├── IssueTable.tsx / StatusBadge.tsx / TargetTags.tsx
        │   ├── SourceView.tsx               # 附行號原始內容
        │   └── ConnectionError.tsx
        ├── catalog/  CatalogPage.tsx, filterSkills.ts
        ├── detail/   DetailPage.tsx
        ├── validate/ ValidatePage.tsx, inputLimits.ts
        ├── docs/     FormatDocPage.tsx
        ├── styles.css
        └── **/*.test.ts(x)                  # Vitest（research R14）

tests/
├── unit/SkillHub.UnitTests/                 # F01，擴充
│   ├── Domain/ScriptCheckModeTests.cs、SkillDisplayReaderTests.cs、CatalogRulesTests.cs、PathContainmentTests.cs
│   ├── Application/SkillValidatorTests.cs、BrowseCatalogUseCaseTests.cs、GetSkillDetailUseCaseTests.cs、ValidateContentUseCaseTests.cs
│   ├── Infrastructure/DocumentSourceTests.cs
│   └── Architecture/LayerDependencyTests.cs # 加入 Web
├── integration/SkillHub.IntegrationTests/   # F01，不改（回歸）
└── integration/SkillHub.Web.IntegrationTests/   # 新增
    ├── Support/WebAppFactory.cs、TempSkillsRoot.cs
    ├── Fixtures/xss/、Fixtures/duplicate-names/、Fixtures/encoding/
    ├── CatalogApiTests.cs、DetailApiTests.cs、PathTraversalTests.cs
    ├── ValidateApiTests.cs、UploadApiTests.cs、OnlineValidationParityTests.cs（SC-003）
    ├── SecurityTests.cs（標頭、Host、無腳本內容、XSS 原樣回傳）
    ├── StartupTests.cs（子程序：網址、SH-E190/64、SH-E206/69、只綁 localhost）
    └── CatalogPerformanceTests.cs
```

**Structure Decision**: 延續 F01 的 Clean Architecture。Web 與 Cli 一樣是最外層組合根；新的 use case 放 Application，新的規則放 Domain，讓 Cli 與 Web 都能用同一份規則。前端是獨立的 npm 專案，但建置由 Web 的 csproj 觸發，使用者只需要 .NET 指令。

## 對 F01 的修改與回歸保護

| 修改 | 理由 | 回歸保護 |
| --- | --- | --- |
| `SkillFormatRules.Validate` 加 `mode`（預設 `FileSystem`） | 線上驗證共用規則（FR-006、FR-007） | F01 全部單元／整合測試、QA `tests/acceptance` 不改且必須通過 |
| 抽出 `SkillValidator`、`ISkillDocumentReader.Read(byte[])` | 目錄、詳細、線上驗證共用讀檔流程 | 同上；CLI JSON 輸出不變（F01 `ModeConsistencyTests`、`JsonReportWriterTests`） |
| `DocumentReadResult` 加 `SourceText`、`SourceStatus` | 詳細頁原始內容與編碼狀態 | 新增單元測試；CLI 不使用這兩個欄位 |
| `PathContainment` 提升為公開類別 | Web 排除逃逸的 SKILL.md | 由 F01 腳本測試涵蓋，另加單元測試 |
| `StderrSink` 移到 Infrastructure | Cli 與 Web 共用 | F01 `LoggingTests` |
| 只有 `SkillHub.Web.csproj` 設版本 0.2.0（`Directory.Build.props` 維持 0.1.0） | 新功能只在 Web；CLI 的 `--version` 與 JSON `tool.version` 不變（實作時發現 F01 合約與測試固定 0.1.0，改為只調 Web） | F01 `CliCiModeTests.Help_and_version_exit_zero` |

## Complexity Tracking

| 違反／新增 | 為什麼需要 | 更簡單的替代方案為何不行 |
| --- | --- | --- |
| 新增 `src/SkillHub.Web` 專案 | 需要 HTTP 伺服器提供 API 與靜態檔 | 放進 Cli 會讓 CLI 背上 ASP.NET 相依，且 F01 的 `skillhub` 指令合約要改 |
| 新增 `src/SkillHub.Web.Client`（npm 專案） | 使用者指定 React，需要建置工具 | 用 CDN 載入 React 無法通過 CSP `script-src 'self'`，也無法用 TypeScript 與 Vitest |
| 新增 `tests/integration/SkillHub.Web.IntegrationTests` | 需要 ASP.NET 測試主機（WebApplicationFactory）與自己的 Fixtures | 放進 F01 整合測試專案會讓它多參考 Web 與 Mvc.Testing，也混淆兩個功能的回歸範圍 |
| 前端測試放在 `src/SkillHub.Web.Client/src/**/*.test.tsx`，不在 `tests/unit` | Vitest 需要前端專案的 `node_modules` 解析 React（research R14） | 放 `tests/unit` 要額外的別名設定或第二份 `node_modules`；兩個位置都屬 Developer，權責不變 |

## Phase 0 / Phase 1 產出

- Phase 0：[research.md](./research.md)（R1–R19，沒有未解決的 `NEEDS CLARIFICATION`）
- Phase 1：[data-model.md](./data-model.md)、[contracts/web-api.md](./contracts/web-api.md)、[contracts/error-codes.md](./contracts/error-codes.md)、[contracts/ui-pages.md](./contracts/ui-pages.md)、[quickstart.md](./quickstart.md)

## 2026-12-04 介面改版（C 版「第一次用」：US4、FR-014–FR-018）

**Input**: spec.md Session 2026-12-04（使用者選定 uiux C 版）、[ui-spec.md](./ui-spec.md)、原型 `docs/design/006-redesign/v-c.html`。

**範圍**：只改前端 `src/SkillHub.Web.Client` 與 1 個 Web 整合測試；**後端行為、API、錯誤碼不變**（不新增端點，範本放前端）。

| 需求 | 做法 | 主要檔案 |
| --- | --- | --- |
| FR-014、US4 情境 1–3 | 首頁上方「今天想做什麼？」＋ 3 個任務入口，下方接目錄。「找 Skill」捲到 `#catalog-anchor` 並聚焦搜尋框；「照範本寫」「檢查檔案」用 React Router `state.initialFocus` 進 `/validate`（不污染網址），頁面掛載後聚焦對應按鈕 | `catalog/CatalogPage.tsx`、`navigation.ts`、`validate/ValidatePage.tsx` |
| FR-015 | CLI／狀態篩選由 `<select>` 改為 `role="group"` 內的 `button[aria-pressed]` 單選選項；篩選規則（`filterSkills.ts`）不變 | `catalog/CatalogPage.tsx` |
| FR-016、US4 情境 4–5 | 3 個範本只存一份 `validate/templates.json`：前端 import；Web 整合測試讀同一份檔案，以 F01 引擎（`POST /api/validate` 與 `skillhub validate --ci`）實測預期結果。覆蓋前以 `ConfirmDialog`（alertdialog、焦點在取消、Esc、focus trap、還原焦點）詢問 | `validate/templates.json`、`components/ConfirmDialog.tsx`、`WIT/TemplateValidationTests.cs` |
| FR-017、US4 情境 6 | 必填欄位清單狀態只由後端 `ValidationResult` 推導（純函式 `fieldStatuses`）：無結果／內容已變更 → 尚未驗證；SH-E101–E104 → 無法判斷；`errors[].field` 等於或以 `鍵[`／`鍵.` 開頭 → 未通過。前端不解析編輯區文字（FR-006） | `validate/requiredFields.ts` |
| Session：格式說明 | 頁首「給新手的 1 分鐘重點摘要」（固定文字＋7 欄位速查表）＋下方 F01 原文 | `docs/FormatDocPage.tsx` |
| FR-018 | 新 design tokens（ui-spec 第 3 節）、跳到主要內容、`<main id="main-content">`、每頁一個 `h1`（`SafeMarkdown demoteHeadings`）、`:focus-visible` 3px 外框、820px 斷點全部單欄 | `styles.css`、`App.tsx`、`components/SafeMarkdown.tsx` |
| 詳細頁（US2 版面） | 麵包屑「回到目錄」、摘要卡、腳本「檔名（相對路徑）」、錯誤／警告計數標題、原始內容錯誤行淡紅／警告行淡黃底色 | `detail/DetailPage.tsx`、`components/SourceView.tsx`、`components/IssueTable.tsx` |

**Constitution Check（改版）**：I 規格驅動 ✅（spec Session 2026-12-04 與 ui-spec 已定稿）；II 檔案權責 ✅（只改 Developer 的 `src/`、`tests/integration/`、plan／tasks／contracts，不改 spec、ui-spec、checklists、`tests/acceptance`）；III 測試先行 ✅（tasks Phase 7 測試任務在實作之前；QA acceptance 作回歸）；IV ✅（無新套件、無後端變更）；V 簡單優先 ✅（不做複製路徑、安裝、版本歷史；範本不新增 API）；資安紅線 ✅（範本只用 `@example-org/...` 與練習用的 `@alice` 個人帳號字串；CSP 仍無 `unsafe-inline`，`security.test.ts` 加檢查行內樣式）。

**取捨**：
- 「清除條件」只在工具列與 0 筆提示二擇一顯示，避免同名按鈕同時出現（ui-spec 4.2 要求工具列顯示；0 筆時由提示區提供）。
- 「清空編輯區」依原型不詢問覆蓋（spec 只要求範本覆蓋前詢問）。
- 1366×768 首屏與 768px 版面 jsdom 無法量測，以 headless Chrome 截圖人工確認（記錄於 tasks T072）。

## 需他人處理

| 對象 | 事項 |
| --- | --- |
| PM | 規格中「名稱重複」的警告碼定為 **SH-W105**；線上驗證的腳本警告定為 **SH-W104**。是否在 `docs/` 補一份網頁介面的使用說明，由 PM 決定 |
| QA | 改版後 `tests/acceptance` 仍全數通過（本次未改）；US4 情境 1（1366×768 首屏）、FR-018 鍵盤與 768px 建議納入瀏覽器 E2E。#8 可用 quickstart 第 2–10 節；瀏覽器 E2E（`tests/e2e/`）屬 QA。XSS 樣本放在 `tests/integration/SkillHub.Web.IntegrationTests/Fixtures/xss/`，可直接引用 |
| 003（Registry／CI） | CI 需要安裝 Node.js ≥ 20；只跑後端測試的 job 可用 `-p:SkipClientBuild=true` |
