# Contract: 網頁畫面（頁面、狀態與文字）

**Feature**: 006-web-ui | **Owner**: Developer | **Status**: Draft（2026-12-04 依 C 版「第一次用」改版更新：US4、FR-014–FR-018；視覺與文案細節見 [../ui-spec.md](../ui-spec.md)）

介面語言是繁體中文；錯誤碼與欄位名稱維持 F01 原樣。下表的文字是測試斷言用的**固定字串**（Vitest 以文字查詢元素）。

## 路由

| 路徑 | 頁面 | 對應 |
| --- | --- | --- |
| `/` | 首頁與 Skill 目錄 | US1、US4、FR-002、FR-003、FR-014、FR-015 |
| `/skill?path=<相對路徑>` | Skill 詳細 | US2、FR-004 |
| `/validate` | 線上驗證 | US3、US4、FR-005–FR-007、FR-016、FR-017 |
| `/docs/skill-format` | 格式說明 | FR-013 |
| 其他 | 找不到頁面（「找不到這個頁面」＋回到目錄） | FR-011 |

所有頁面上方有導覽列（`<nav aria-label="主要導覽">`）：「Skill 目錄」、「線上驗證」、「格式說明」。所在頁面的連結有 `aria-current="page"`；在詳細頁（`/skill`）時「Skill 目錄」維持啟用樣式（class `is-active`，不加 `aria-current`）。

頁面第一個可聚焦元素是「**跳到主要內容**」連結（`href="#main-content"`），主內容為 `<main id="main-content">`。每頁只有一個 `<h1>`；Markdown 內容（指令內容、F01 原文）的標題一律降一級（`SafeMarkdown demoteHeadings`）。

## 共用：連線失敗（FR-011、Edge Cases）

任何 API 請求發生網路錯誤（`fetch` 拋出例外）或回應不是 JSON 時，該頁顯示：

- 標題：**無法連線到 SkillHub 服務**
- 說明：`請在 repo 根目錄執行 dotnet run --project src/SkillHub.Web 啟動服務，再重新整理此頁。`
- 按鈕：**重新整理**

API 回傳 `ApiError` 時，顯示 `error.message` 與 `error.suggestion`。不出現空白頁；React 最上層有 Error Boundary，顯示「畫面發生錯誤」＋重新整理按鈕。

## 1. 首頁與 Skill 目錄（`/`）

### 任務入口（US4、FR-014）

目錄上方固定顯示 `<h1>` **今天想做什麼？** 與 3 個任務入口（目錄載入中、連線失敗、空資料時都保留，不取代目錄）：

| 入口 | 元件 | 行為 |
| --- | --- | --- |
| **找 Skill** | `<button>` | 目錄區（`#catalog-anchor`）`scrollIntoView({ behavior: "smooth" })`，並把焦點放進搜尋框（US4 情境 2） |
| **照範本寫** | `<Link to="/validate" state={{ initialFocus: "template" }}>` | 進入線上驗證頁，焦點在「最小可用範本」按鈕（US4 情境 3） |
| **檢查檔案** | `<Link to="/validate" state={{ initialFocus: "upload" }}>` | 進入線上驗證頁，焦點在「上傳 .md 檔」按鈕（US4 情境 3） |

目錄標題改為 `<h2>` **Skill 目錄**。

### 工具列

- 搜尋框：`type="search"`、`aria-label="搜尋"`、placeholder「搜尋名稱、說明或路徑」。輸入即時篩選（不需按 Enter），不分大小寫，比對 `display.name`、`display.description`、`path`。
- 篩選「支援的 CLI」：可直接點選的單選選項（FR-015，取代原本的下拉），`role="group" aria-label="支援的 CLI"`，按鈕 **全部、Claude、Codex、Antigravity**；每個按鈕有 `aria-pressed`，同時只有一個為 `true`。
- 篩選「驗證狀態」：同上，`role="group" aria-label="驗證狀態"`，按鈕 **全部、通過、失敗**。
- 任一條件不是預設值、且仍有結果時，工具列右側顯示 **清除條件** 按鈕；篩選結果為 0 筆時改由下方「找不到符合條件的 Skill」區塊提供同名按鈕（同一時間畫面上只有一個「清除條件」）。
- 三個條件取交集（FR-003）。

### 清單（每筆一張卡片，依 `path` 排序）

| 區塊 | 內容 | 讀不到時 |
| --- | --- | --- |
| 標題（`<h3>` 內的連結到詳細頁） | `display.name` | 顯示 `path` |
| 版本 | `display.version` | 「—」 |
| 說明 | `display.description` | 「—」 |
| 負責人 | `display.owner` | 「—」 |
| 支援的 CLI | `targets` 以標籤顯示（Claude／Codex／Antigravity） | 「—」 |
| 狀態 | **通過**（綠）或 **失敗・N 個錯誤**（紅） | — |
| 警告 | `warningCount > 0` 時顯示「N 個警告」；`hasDuplicateName` 為 true 時另顯示 **名稱重複** 標籤 | 不顯示 |

- 卡片的連結是 `/skill?path=` + `encodeURIComponent(path)`；卡片底部另有 **查看詳細 →** 連結（可及名稱「查看 <標題> 詳細」）指向同一網址。
- 目錄標題列右側顯示「共 N 個 Skill」（篩選後為「顯示 M / N 個 Skill」），`aria-live="polite"`。

### 狀態

| 狀態 | 條件 | 顯示 |
| --- | --- | --- |
| 載入中 | 請求進行中 | 「載入中…」 |
| 資料夾不存在 | `skillsRootExists=false` | 標題 **Skill 資料夾不存在**；說明 `找不到 <skillsRoot>。請用 --skills 指定資料夾，例如：dotnet run --project src/SkillHub.Web -- --skills tests/integration/SkillHub.IntegrationTests/Fixtures/seed` |
| 沒有 Skill | 資料夾存在、`skills` 為空 | 標題 **目前沒有 Skill**；連結 **查看 Skill 格式說明**（`/docs/skill-format`） |
| 沒有符合條件 | 有 Skill，但篩選後 0 筆 | **找不到符合條件的 Skill**；按鈕 **清除條件**（清空關鍵字、兩個篩選回到「全部」） |
| 連線失敗 | 見「共用」 | — |

## 2. Skill 詳細（`/skill?path=...`）

| 區塊 | 內容 |
| --- | --- |
| 麵包屑 | `<nav aria-label="目前位置">`：**回到目錄**（連到 `/`）› 標題 |
| 標題 | `<h1>` `display.name`，讀不到時用 `path`；下方小字顯示 `path` |
| 狀態 | **通過** 或 **失敗・N 個錯誤** |
| 描述資訊 | 摘要卡（`dl`）：名稱、版本、說明、負責人、支援的 CLI、最低版本需求（`minCli`，沒有時「—」）。通過時取 `result.skill`；失敗時取 `display`，讀不到的欄位「—」。不提供「複製相對路徑」（Session 2026-12-04） |
| 附帶腳本 | 只列檔名與相對路徑（例如 `check.ps1 (scripts/check.ps1)`；檔案在 Skill 根目錄時只顯示路徑）。**不顯示內容、沒有執行或下載按鈕**（FR-008）。通過但沒有腳本時「沒有附帶腳本」；驗證失敗（`result.skill` 為 null）時顯示「—」 |
| 錯誤 | 有錯誤時顯示「錯誤（N）」與表格，欄位：**錯誤碼、欄位、行號、原因、建議**（行號 0 顯示「—」） |
| 警告 | 另一區「警告（M）」、同樣欄位的表格（含 SH-W105） |
| 指令內容 | `body` 以安全 Markdown 元件排版（見「安全呈現」）。`body` 為 null 時不顯示此區 |
| 原始內容 | **只有驗證失敗**且 `source.status = ok` 時顯示：每行前面有行號的等寬文字，可捲到最後一行；有錯誤的行加 class `is-err`、只有警告的行加 `is-warn`（淡底色） |
| 內容無法顯示 | `source.status = notUtf8` →「檔案無法以 UTF-8 顯示」；`empty` →「檔案是空的」；`unreadable` →「無法讀取檔案」 |

| 狀態 | 顯示 |
| --- | --- |
| 找不到 | 404 SH-E201 或沒有 `path` 參數 → **找不到這個 Skill**；連結 **回到目錄** |
| 連線失敗 | 見「共用」 |

## 3. 線上驗證（`/validate`）

版面：`<h1>` **線上驗證**、3 步驟提示、左側編輯卡、右側 `<aside>` **必填欄位提示**（768px 時改上下排列）。

| 元件 | 規則 |
| --- | --- |
| 步驟提示 | `<ol aria-label="操作步驟">`：1 帶入範本或上傳、2 編輯 SKILL.md 內容、3 按下「驗證」看結果。編輯區空白 → 1；有內容但沒有最新結果 → 2；拿到結果且內容沒再改 → 3。目前步驟加 `aria-current="step"`（純視覺導引，不阻擋操作） |
| 範本（FR-016） | `role="group"`「一鍵帶入範本」：**最小可用範本**、**含腳本範本**、**出錯練習題**、**清空編輯區**。內容只放在前端 `src/validate/templates.json`（不新增 API）。帶入後顯示「已帶入「<範本名稱>」（不會自動驗證）。請依需要修改後按下「驗證」。」，**不自動驗證**，清除舊結果、必填清單回到「尚未驗證」。「清空編輯區」不詢問 |
| 覆蓋確認（US4 情境 5） | 編輯區有非空白內容時點範本：`role="alertdialog" aria-modal="true"`，標題 **覆蓋目前編輯區內容？**、說明「編輯區目前已有內容，帶入「<範本名稱>」將會取代現有文字。」、按鈕 **取消**／**確定覆蓋**。開啟時焦點在「取消」；`Esc`、點遮罩、取消 → 內容不變、焦點回到原範本按鈕；Tab 只在兩個按鈕間循環。確定覆蓋 → 帶入範本、焦點移到編輯區 |
| 編輯區 | 多行文字框，標籤「SKILL.md 內容」，等寬字型；下方顯示目前大小（例如 `0 B / 1 MB`，只是提示） |
| 上傳 | 「上傳 .md 檔」是原生 `<button>`，觸發隱藏的 `<input type="file" accept=".md" tabindex="-1">`（可及名稱同為「上傳 .md 檔」）。選檔後：前端先檢查副檔名與大小；通過後呼叫 `/api/validate/upload`，`content` 不為 null 時**放進編輯區**，並顯示結果（US3 情境 3）。驗證中停用 |
| 驗證按鈕 | 文字「驗證」。編輯區只有空白時**停用**，並顯示提示 **請輸入或上傳 SKILL.md 內容**（US3 情境 7）。驗證中顯示「驗證中…」並停用 |
| 大小檢查 | 按下驗證前，前端以 UTF-8 位元組計算；超過 1,048,576 時不送出，顯示 **內容超過 1 MB（1,048,576 bytes）上限** |
| 結果：通過 | **通過**；列出名稱、版本、負責人、支援的 CLI（US3 情境 1） |
| 結果：失敗 | **失敗・N 個錯誤**；「錯誤（N）」表格（錯誤碼、欄位、行號、原因、建議） |
| 警告 | 另一區「警告（M）」表格。SH-W104 的原因文字包含「線上驗證無法確認腳本檔案」（FR-007） |
| 請求被拒 | SH-E202／SH-E203／SH-E204：顯示 `message` 與 `suggestion`，不顯示驗證結果 |
| 請求失敗或逾時 | 逾時 15 秒。**保留編輯區內容**、驗證按鈕恢復可按，顯示 **驗證請求失敗，請稍後再試**（US3 情境 8） |
| 結果區 | 外層 `aria-live="polite"` |

### 必填欄位提示清單（FR-017、US4 情境 6）

`<ul aria-label="必填欄位">` 固定 5 項：`name`（名稱）、`version`（版本）、`description`（說明）、`owner`（負責人）、`targets`（支援的 CLI）。前端**不解析**編輯區文字；狀態只由最近一次後端回傳的 `ValidationResult` 決定（`src/validate/requiredFields.ts`）：

| 情境 | 提示條（`aria-live="polite"`） | 每個欄位 |
| --- | --- | --- |
| 還沒有結果（初始、剛帶入範本、清空） | 尚未驗證。按下「驗證」後，將依 F01 驗證結果標示各欄位是否通過。 | `○` 尚未驗證 |
| 拿到結果後又修改編輯區 | 內容已變更，請重新按「驗證」取得最新的欄位判定。（class `is-warn`） | `○` 尚未驗證 |
| 結果含 SH-E101–SH-E104 | 檔案或描述資訊區塊無法解析，請先修正區塊格式錯誤後再驗證。 | `—` 無法判斷 |
| 結果沒有阻斷錯誤 | 全部通過：已依最新 F01 驗證結果更新：全部 5 個必填欄位皆通過。／否則：已依最新 F01 驗證結果更新：請修正標示「未通過」的欄位。 | `errors` 中有 `field` 等於該鍵、或以 `鍵[`、`鍵.` 開頭 → `✕` 未通過（`is-fail`）；否則 `✓` 通過（`is-pass`）。警告不影響 |

### 範本的預期驗證結果（F01 引擎實測，`WIT/TemplateValidationTests.cs`）

| 範本 | 線上驗證結果 |
| --- | --- |
| 最小可用範本 | 通過；0 錯誤、0 警告 |
| 含腳本範本 | 通過；1 警告 `SH-W104｜scripts[0]｜8`（CLI 有檔案系統時會是 SH-E119，FR-007） |
| 出錯練習題 | 失敗・3 個錯誤：`SH-E112｜version｜3`、`SH-E114｜owner｜5`、`SH-E118｜scripts[0]｜7`；1 警告 `SH-W101｜tags｜8`；必填清單 name／description／targets 通過，version／owner 未通過 |

## 4. 格式說明（`/docs/skill-format`）

- `<h1>` **SKILL.md 格式說明**。
- 頁首 `<h2>` **給新手的 1 分鐘重點摘要**（前端固定文字，依 F01 `contracts/skill-format.md` 整理）：一句話說明檔案分兩段＋「欄位速查」表（欄位、必填、白話規則、範例；name、version、description、owner、targets 為必填，min_cli、scripts 為選填），以及 **前往線上驗證選擇範本 →** 連結（`/validate`，`state.initialFocus = "template"`）。
- 下方 `<h2>` **完整格式規範（F01 原文）**：以安全 Markdown 元件顯示 `GET /api/docs/skill-format` 的 `markdown`（標題降一級）。文件內的相對連結（例如 `./cli-validate.md`、`./error-codes.md`）在網頁中沒有對應頁面，依下方規則以純文字顯示，不會連到「找不到這個頁面」。載入中／連線失敗只影響這一區，摘要照常顯示。

## 安全呈現（FR-008、SC-005）

所有來自 Skill 的文字（名稱、說明、指令內容、原始內容、錯誤訊息）都只能用下列兩種方式呈現：

1. React 文字節點（`{text}`），由 React 自動跳脫。
2. `SafeMarkdown` 元件：react-markdown，**不啟用原始 HTML**（不加 `rehype-raw`），網址使用預設 `defaultUrlTransform`（`javascript:`、`data:` 等協定變成空字串）。自訂 `a` 元件：只有 `http:`、`https:`、`mailto:` 的網址渲染成 `<a href rel="noopener noreferrer" target="_blank">`；網址為空（被清掉的危險協定）、相對路徑或錨點，一律渲染成沒有 `href` 的 `<span>`，只顯示連結文字。

禁止：`dangerouslySetInnerHTML`、`innerHTML`、`eval`、`new Function`。CSP 沒有 `'unsafe-inline'`，因此也禁止行內樣式：JSX 不得使用 `style` 屬性、程式不得修改 `element.style`；狀態一律以 class 或屬性（`aria-pressed`、`is-active`、`is-pass` 等）切換（`src/security.test.ts` 檢查）。

測試樣本（Vitest 與整合測試共用，放在 `tests/integration/SkillHub.Web.IntegrationTests/Fixtures/xss/`）：

| 樣本 | 位置 | 預期 |
| --- | --- | --- |
| `<script>window.__xss=1</script>` | 指令內容、description | 以文字顯示；DOM 中沒有 `<script>` 元素；`window.__xss` 未定義 |
| `<img src=x onerror="window.__xss=1">` | 指令內容 | 以文字顯示；DOM 中沒有 `img[onerror]` |
| `<svg onload="window.__xss=1">` | 指令內容 | 以文字顯示；DOM 中沒有 `svg` |
| `[點我](javascript:window.__xss=1)` | 指令內容 | `<a>` 的 `href` 不以 `javascript:` 開頭 |
| `[點我](data:text/html,<script>...</script>)` | 指令內容 | `<a>` 的 `href` 不以 `data:` 開頭 |
| `![](javascript:...)`、`![](data:...)` | 指令內容 | `<img>` 的 `src` 不是危險協定 |

## 窄螢幕（Edge Cases、FR-018）

- 斷點 `@media (max-width: 820px)`（涵蓋 768px）：3 個任務入口、目錄卡片、3 步驟、線上驗證左右欄、詳細頁摘要都改為單欄；工具列換行；錯誤表格外層可水平捲動（`overflow-x: auto`），不截掉「驗證」「上傳 .md 檔」「清除條件」等按鈕。
- 1366×768（視口約 640px 高）載入 `/` 時，不捲動即可看到 3 個任務入口與目錄搜尋框（US4 情境 1）。jsdom 無法量測版面，以 headless Chrome 截圖人工確認。
- 不做完整的手機版設計。
