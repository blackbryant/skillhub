# Research: SkillHub 網頁畫面（006-web-ui）

**Date**: 2026-12-03 | **Plan**: [plan.md](./plan.md) | **Spec**: [spec.md](./spec.md)

Phase 0 的技術決策。Technical Context 已沒有 `NEEDS CLARIFICATION`。

---

## R1. 整體架構：一個 .NET 程序同時提供 API 與 React 畫面

- **Decision**: 新增 `src/SkillHub.Web`（ASP.NET Core 8 Minimal API），參考既有的 `SkillHub.Application` 與 `SkillHub.Infrastructure`。React 前端放在 `src/SkillHub.Web.Client`（Vite + TypeScript），建置輸出到 `src/SkillHub.Web/wwwroot`，由同一個 Kestrel 程序提供靜態檔與 `/api/*`。只有一個連接埠、一個程序。
- **Rationale**: 規格要求驗證邏輯不得另寫（FR-006），沿用 F01 的 .NET 程式最直接；同源部署不需要 CORS，也讓「一個指令啟動」（FR-012）成立。
- **Alternatives considered**:
  - Node（Express）後端呼叫 `skillhub validate` 子程序：每次請求起一個程序，目錄 50 份要 50 次或批次解析文字，而且詳細頁需要的指令內容、原始文字 CLI 都沒有提供，不採用。
  - 前端與後端分開跑兩個程序（Vite dev server + API）：需要 CORS 或代理，啟動要兩個指令。只保留為**開發模式**（R11），不作為使用者的啟動方式。

## R2. 規則只有一份：線上驗證也走 `SkillFormatRules`（FR-006、FR-007）

- **Decision**: 在 Domain 的 `SkillFormatRules.Validate` 加一個參數 `ScriptCheckMode`：
  - `FileSystem`（預設，F01 CLI 與目錄頁使用）：行為完全不變。
  - `SyntaxOnly`（線上驗證使用）：腳本路徑語法（SH-E118）與重複（SH-W103）照 F01 判定；「檔案是否存在、是檔案還是資料夾、符號連結指向」不檢查，改為每個腳本一筆警告 **SH-W104**「線上驗證無法確認腳本檔案」。
- **Rationale**: 差異只在「有沒有 Skill 資料夾」，用一個列舉參數表達，所有其他規則（名稱、版本、負責人、targets、min_cli、指令內容空白…）都是同一段程式。F01 的單元測試、整合測試與 QA 的 `tests/acceptance` 都是 CLI 黑箱或預設模式，可直接當回歸測試。
- **Alternatives considered**: 在 Web 層攔截並把 SH-E119 改寫成警告——等於在規則外另寫一套判斷，而且 SH-E118 的「符號連結逃逸」與「`..`」混在同一個碼，無法在外層區分，不採用。

## R3. 驗證流程共用：抽出 `SkillValidator`

- **Decision**: 把 F01 `ValidateSkillsUseCase` 內「讀檔 → 規則」的迴圈抽成 Application 的 `SkillValidator`，回傳 `(SkillValidationResult, DocumentReadResult)`。CLI 的 `ValidateSkillsUseCase`、Web 的目錄與詳細頁 use case 都呼叫它。
- `ISkillDocumentReader` 新增 `DocumentReadResult Read(byte[] content)`（記憶體內版本，供線上驗證），`ReadAsync` 改成「讀位元組 → 呼叫 `Read`」。`DocumentReadResult` 新增 `SourceText`（可用 UTF-8 解碼時的原文，否則 null）與 `SourceStatus`（`Ok`、`Empty`、`NotUtf8`、`Unreadable`），供詳細頁顯示原始內容（FR-004、Edge Cases）。
- **Rationale**: 編碼判定（SH-E101/E102）、切割、YAML 解析都只有一份；線上上傳的 Big5／UTF-16 檔自然得到 F01 的 SH-E102（Edge Cases）。

## R4. Skill 的識別與路徑穿越防護（FR-008、Edge Cases）

- **Decision**:
  - 每筆 Skill 的識別碼是 **SKILL.md 相對於 Skill 資料夾的路徑**，分隔符號一律 `/`，例如 `pr-check/SKILL.md`。
  - 詳細頁 API 用查詢字串 `GET /api/skill?path=pr-check/SKILL.md`，**不從使用者輸入組檔案路徑**：每次請求重新掃描 Skill 資料夾，只在掃描結果中以序數比較尋找相同的相對路徑；找不到一律回 404 `SH-E201`。含 `..`、絕對路徑、編碼過的分隔符號，自然都找不到。
  - 目錄掃描沿用 F01 `FileSystemSkillLocator`（不跟隨資料夾符號連結）。另外，SKILL.md **檔案本身**若是符號連結且解析後在 Skill 資料夾外，從目錄排除（以 `ISkillFileSystem.TryResolveRealPath` + Domain 的 `PathContainment.IsUnder` 判斷）。
  - `PathContainment.IsUnder` 由 F01 `SkillFormatRules` 內的私有方法提升為 Domain 公開類別，兩處共用。
- **Rationale**: 白名單查表比「正規化後檢查前綴」更不容易出錯，也自然涵蓋 URL 編碼、大小寫、`.`/`..` 等變形。

## R5. 讀不到的欄位怎麼顯示：`SkillDisplayInfo`

- **Decision**: Domain 新增 `SkillDisplayReader.Read(SkillDocument?)`，盡量讀出 `name`、`version`、`description`、`owner`（各自是純量才取原文，否則 null）與合法的 `targets`，並記住 `name` 的行號。**它只用於顯示，不做驗證判斷**；通過與否仍只看 `SkillFormatRules`。
- **Rationale**: 規格要求失敗的 Skill 若讀得到名稱照常顯示，讀不到才用相對路徑當標題、其他欄位顯示「—」（Edge Cases）。F01 的 `SkillMetadata` 只在通過時產生，不足以支援這個需求。

## R6. 名稱重複警告 SH-W105

- **Decision**: Domain 新增 `CatalogRules.FindDuplicateNames`。目錄中兩筆以上 `SkillDisplayInfo.Name` 相同（序數比較）時，每一筆都加一筆警告 **SH-W105**，欄位 `name`、行號為該檔 `name` 的行號，訊息列出其他相同名稱的相對路徑。只是警告，不會讓通過的 Skill 變失敗。
- **Rationale**: 規格要求兩筆都標示、警告碼由 Developer 定義。全域唯一性的正式判斷仍屬 Registry（003）。
- 這個警告只出現在網頁的目錄與詳細頁；F01 CLI 的輸出不變（CLI 驗證資料夾時是否也該報重複，屬於 003 的範圍，另行提出）。

## R7. 線上驗證的輸入限制（FR-005、US3 情境 4）

- **Decision**:
  - 上限 **1,048,576 bytes（UTF-8）**。前端以 `new TextEncoder().encode(text).length` 檢查；後端再檢查一次（`SH-E202`，HTTP 413）。Kestrel `MaxRequestBodySize` 設為 2 MiB，避免 JSON 跳脫或 multipart 包裝造成誤判。超過 2 MiB 時 Kestrel 拋出 `BadHttpRequestException`（StatusCode 413），由 `ApiErrors` 的例外處理轉成 413 SH-E202，不會落入 500 SH-E299。
  - 貼上的文字：JSON `{ "content": "..." }`。含 `\u0000` → `SH-E203`。
  - 上傳檔：multipart，單一檔案。副檔名必須是 `.md`（不分大小寫），否則 `SH-E203`。
  - **空位元組的例外**：檔案開頭是 UTF-16／UTF-32 BOM 時，不以空位元組拒絕，而是交給 F01 讀取流程回報 `SH-E102`（Edge Cases：「UTF-16 交給 F01 驗證引擎」）。沒有這類 BOM 且含 `0x00` 才回 `SH-E203`。
  - 上傳檔可用 UTF-8 解碼時，回應附上 `content`，前端放進編輯區；不能解碼時 `content` 為 null，編輯區保持原狀並顯示 SH-E102 結果。
- **Rationale**: 兩層檢查讓前端即時回饋、後端不被繞過；BOM 例外化解「含空位元組要拒絕」與「UTF-16 要回報編碼錯誤」兩條規格的衝突。

## R8. XSS 與內容安全（FR-008、SC-005）

- **Decision**:
  1. Markdown 用 **react-markdown**，**不**加 `rehype-raw`：原始 HTML（`<script>`、`<img onerror>`、`<svg onload>`）只會被當成文字顯示。
  2. 連結與圖片網址使用 react-markdown 預設的 `defaultUrlTransform`：只允許 `http`、`https`、`mailto` 等安全協定，`javascript:`、`data:` 會被清成空字串。另外自訂 `a` 元件：只有 `http`、`https`、`mailto` 渲染成可點的連結並加 `rel="noopener noreferrer"`；網址被清空、相對路徑或錨點時改渲染 `<span>`（避免空 `href` 開新分頁，也處理格式說明中的相對連結）。
  3. 全專案禁止 `dangerouslySetInnerHTML`（Vitest 加一個原始碼掃描測試）。
  4. 後端所有回應加安全標頭：`Content-Security-Policy: default-src 'self'; script-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; img-src 'self'`、`X-Content-Type-Options: nosniff`、`Referrer-Policy: no-referrer`。即使前端出錯，CSP 也擋住行內腳本與外部腳本。
  5. 後端回應永遠不含腳本內容：腳本清單只有路徑字串（F01 本來就不讀腳本內容，`ISkillFileSystem` 沒有讀取方法）。
- **Rationale**: 多層防護；第 1、2 點是函式庫預設行為，不需自寫過濾器。

## R9. 只聽 localhost（FR-009）

- **Decision**: Kestrel 以 `ListenLocalhost(port)` 綁定（127.0.0.1 與 ::1），不讀 `ASPNETCORE_URLS`、不接受 `--urls`。另設 `AllowedHosts = localhost;127.0.0.1;[::1]`，擋 DNS rebinding。不開 CORS。
- **Rationale**: 規格第一版只在本機使用，不需要登入；Host 過濾是低成本的額外防護。

## R10. 啟動參數與錯誤（FR-010、FR-012、Edge Cases）

- **Decision**: `dotnet run --project src/SkillHub.Web -- [--skills <資料夾>] [--port <連接埠>]`
  - `--skills` 預設為**目前工作目錄**下的 `skills/`（從 repo 根目錄執行時即 repo 根目錄的 `skills/`）。資料夾不存在仍照常啟動，API 回 `skillsRootExists: false`，首頁顯示說明。
  - `--port` 預設 **5199**，範圍 1024–65535。參數錯誤 → stderr `SH-E190`、結束碼 64（沿用 F01）。
  - 連接埠被占用 → stderr `SH-E206 連接埠 5199 已被使用，請用 --port 指定其他連接埠`，結束碼 **69**（`EX_UNAVAILABLE`）。
  - 啟動成功後在 stdout 印出 `SkillHub 網頁介面：http://localhost:5199/` 與目前的 Skill 資料夾。
- **Rationale**: 沿用 F01 的錯誤碼與結束碼慣例；69 與 F01 的 0/10/64/70 不衝突。

## R11. 一個指令啟動與前端建置（FR-012、SC-001）

- **Decision**:
  - `SkillHub.Web.csproj` 加一個 MSBuild target `BuildClient`（`BeforeTargets="Build"`）：`node_modules` 不存在時執行 `npm ci`，接著以 Inputs/Outputs 增量執行 `npm run build`，輸出到 `wwwroot/`。設 `-p:SkipClientBuild=true` 可略過（給只跑後端測試的 CI job）。
  - 前置需求：Node.js ≥ 20（本機已有 v24.22.1）。找不到 `npm` 時建置失敗並提示安裝 Node.js。
  - 開發模式（選用）：`npm run dev`（Vite，代理 `/api` 到 `http://localhost:5199`），方便前端熱更新；不屬於使用者的啟動方式。
  - `wwwroot/` 是建置產物，加入 `.gitignore`。
- **Rationale**: 使用者只要一個指令；第一次安裝相依套件不計入 SC-001。

## R12. API 錯誤格式

- **Decision**: 所有非 2xx 回應都是 `{ "error": { "code": "SH-E2xx", "message": "...", "suggestion": "..." } }`，`Content-Type: application/json`。驗證**結果**（通過或失敗）一律 HTTP 200，失敗內容放在結果的 `errors`；只有「無法處理這個請求」才用非 2xx。錯誤碼見 [contracts/error-codes.md](./contracts/error-codes.md)。
- **Rationale**: 與 F01 的「錯誤碼＋原因＋建議」一致，前端可以統一顯示「訊息＋下一步建議」（FR-011）。

## R13. 前端技術細節

- **Decision**: Vite + React + TypeScript + react-router-dom（3 頁路由：`/`、`/skill?path=...`、`/validate`，加上找不到頁）。樣式用純 CSS，不引入元件庫。搜尋與篩選在前端執行（50 份資料量小，SC-002 要求 0.5 秒）。
- 路由的深層連結由後端 `MapFallbackToFile("index.html")` 支援（排除 `/api/*`）。
- 詳細頁 2,000 行以上的指令內容：原始內容區以一個 `<pre>` 搭配逐行編號渲染，不做虛擬捲動（2,000 行 DOM 節點量可接受）；Vitest 量測渲染時間。

## R14. 前端測試放在哪裡

- **Decision**: Vitest 測試與元件放在一起：`src/SkillHub.Web.Client/src/**/*.test.ts(x)`。
- **Rationale**: Vitest 以前端專案的 `node_modules` 解析 `react` 等套件；把測試放到 `tests/unit/` 會找不到相依套件，需要額外的別名或重複安裝。Constitution II 中 `src/` 與 `tests/unit/` 都屬於 Developer，權責不受影響；與 CLAUDE.md「測試放 tests/unit」的慣例差異已記錄在 plan.md 的 Complexity Tracking。.NET 測試仍放 `tests/unit`、`tests/integration`。

## R15. 套件清單（Constitution IV）

2026-12-03 以 `npm view <pkg> version license time.modified` 與 `dotnet package search` 查詢：

| 套件 | 用途 | 查到的最新版本 | 最後更新 | 授權 |
| --- | --- | --- | --- | --- |
| react / react-dom | UI | 19.3.1 | 2026-12-02 | MIT |
| react-router-dom | 路由 | 7.18.7 | 2026-11-24 | MIT |
| react-markdown | 安全的 Markdown 排版 | 10.1.0 | 2025-03-07（穩定版，unified 生態系仍維護中） | MIT |
| vite | 建置／開發伺服器 | 8.4.1 | 2026-12-02 | MIT |
| @vitejs/plugin-react | Vite React 外掛 | 6.3.1 | 2026-12-02 | MIT |
| typescript | 型別檢查 | 7.0.2 | 2026-12-02 | Apache-2.0 |
| vitest | 前端單元測試 | 5.1.2 | 2026-11-30 | MIT |
| jsdom | 測試用 DOM | 31.0.1 | 2026-11-13 | MIT |
| @testing-library/react | 元件測試 | 16.3.3 | 2026-08-27 | MIT |
| @testing-library/user-event | 模擬使用者操作 | 14.6.14 | 2026-12-02 | MIT |
| @testing-library/jest-dom | DOM 斷言 | 8.0.0 | 2026-11-19 | MIT |
| @types/react / @types/react-dom | 型別定義 | 19.3.3 / 19.3.0 | 2026-11 / 2026-10 | MIT |
| Microsoft.AspNetCore.Mvc.Testing | API 整合測試（WebApplicationFactory） | 8.0.34（net8 對應版） | — | MIT |
| Serilog.Extensions.Logging | 把 ASP.NET Core 的 `ILogger` 導到 Serilog（research R19） | 11.0.0（最新）；實作時選相容 net8 的最新版 | — | Apache-2.0 |

- ASP.NET Core 8 本身是共用框架（本機已有 `Microsoft.AspNetCore.App 8.0.33`），不需另外引用套件。
- **TypeScript 7 的風險**：7.x 是原生編譯器重寫版。實作的第一個任務要實際跑 `npm run build` 與 `npm test`；若 7.x 與 Vite／Vitest 型別檢查不相容，改用最新的 6.x 並回寫本表。
- `package.json` 用**精確版本**（不加 `^`），並提交 `package-lock.json`，確保 `npm ci` 可重現。
- 不引入：UI 元件庫、狀態管理函式庫、`rehype-raw`、`dompurify`（不渲染原始 HTML 就不需要）。

## R16. 測試策略

| 層 | 工具 | 位置 | 重點 |
| --- | --- | --- | --- |
| Domain／Application | xUnit | `tests/unit/SkillHub.UnitTests/` | SH-W104 線上模式、SH-W105 重複名稱、`SkillDisplayReader`、`PathContainment`、目錄與詳細 use case |
| Web API | xUnit + WebApplicationFactory | `tests/integration/SkillHub.Web.IntegrationTests/` | 每個端點、錯誤碼與 HTTP 狀態、安全標頭、Host 過濾、回應不含腳本內容、路徑穿越、**SC-003 線上驗證 vs `skillhub validate --ci` 比對** |
| 啟動 | xUnit（子程序） | 同上 | 印出網址、連接埠被占用（SH-E206／69）、參數錯誤（64）、只綁 localhost |
| 前端 | Vitest + Testing Library（jsdom） | `src/SkillHub.Web.Client/src/**/*.test.tsx` | 三頁所有狀態、搜尋篩選交集、XSS 樣本、1 MB 限制、上傳流程、連線失敗 |

- F01 既有測試（203 個）與 QA 的 `tests/acceptance` 不改，作為回歸測試。
- 瀏覽器端對端（`tests/e2e/`）屬於 QA。

## R17. 效能（SC-001、SC-002）

- 目錄 API 每次重新掃描與驗證。50 份 Skill × 單份驗證（F01 實測單檔含啟動 0.64 秒，其中驗證本身是毫秒級）遠低於 2 秒；整合測試以 50 份產生的 Skill 量測 API 回應 < 1 秒，前端渲染另以 Vitest 量測。
- 不做快取，確保「檔案被修改後重新整理就是最新結果」（Edge Cases）。

## R18. 格式說明文件（FR-013）

- **Decision**: `SkillHub.Web.csproj` 以 `EmbeddedResource` 內嵌 `specs/001-skill-format/contracts/skill-format.md`，由 `GET /api/docs/skill-format` 回傳 Markdown 文字，前端 `/docs/skill-format` 頁用同一個安全 Markdown 元件顯示。
- **Rationale**: 內容就是 F01 的那份文件，只有一個來源；不需要在執行時找 repo 路徑。

## R19. 日誌（Constitution IV）

- **Decision**: Web 沿用 F01 的 Serilog。F01 Cli 內的 `StderrSink` 移到 `SkillHub.Infrastructure/Logging/`，Cli 與 Web 共用。ASP.NET Core 的 `ILogger` 透過 `Serilog.Extensions.Logging` 導到同一個 logger，預設層級 Warning（`--verbose` 時 Information），只寫 stderr，stdout 只印啟動訊息。
- 日誌**不得**包含 SKILL.md 內容、線上驗證貼上的內容與腳本內容（只記錄路徑、錯誤碼與耗時），沿用 F01 `LoggingTests` 的做法加測試。
- 非預期例外：回應只給 SH-E299，例外類型與堆疊只寫在 stderr 日誌。

> **變更註記（2026-12-08）**：支援的 CLI 由 `claude、codex、gemini` 改為 `claude、codex、antigravity`（Gemini CLI 已由 Antigravity CLI 取代；001 spec 規格變更），`gemini` 不保留。本檔以上內容為當時紀錄，不改寫；詳見 `specs/002-format-converter/research.md` R13。
