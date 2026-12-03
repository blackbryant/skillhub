# Contract: 網頁畫面（頁面、狀態與文字）

**Feature**: 006-web-ui | **Owner**: Developer | **Status**: Draft

介面語言是繁體中文；錯誤碼與欄位名稱維持 F01 原樣。下表的文字是測試斷言用的**固定字串**（Vitest 以文字查詢元素）。

## 路由

| 路徑 | 頁面 | 對應 |
| --- | --- | --- |
| `/` | Skill 目錄 | US1、FR-002、FR-003 |
| `/skill?path=<相對路徑>` | Skill 詳細 | US2、FR-004 |
| `/validate` | 線上驗證 | US3、FR-005–FR-007 |
| `/docs/skill-format` | 格式說明 | FR-013 |
| 其他 | 找不到頁面（「找不到這個頁面」＋回到目錄） | FR-011 |

所有頁面上方有導覽列：「Skill 目錄」、「線上驗證」、「格式說明」。

## 共用：連線失敗（FR-011、Edge Cases）

任何 API 請求發生網路錯誤（`fetch` 拋出例外）或回應不是 JSON 時，該頁顯示：

- 標題：**無法連線到 SkillHub 服務**
- 說明：`請在 repo 根目錄執行 dotnet run --project src/SkillHub.Web 啟動服務，再重新整理此頁。`
- 按鈕：**重新整理**

API 回傳 `ApiError` 時，顯示 `error.message` 與 `error.suggestion`。不出現空白頁；React 最上層有 Error Boundary，顯示「畫面發生錯誤」＋重新整理按鈕。

## 1. Skill 目錄（`/`）

### 工具列

- 搜尋框：placeholder「搜尋名稱、說明或路徑」。輸入即時篩選（不需按 Enter），不分大小寫，比對 `display.name`、`display.description`、`path`。
- 篩選「支援的 CLI」：單選下拉，選項 **全部、Claude、Codex、Gemini**。
- 篩選「驗證狀態」：單選下拉，選項 **全部、通過、失敗**。
- 三個條件取交集（FR-003）。

### 清單（每筆一張卡片，依 `path` 排序）

| 區塊 | 內容 | 讀不到時 |
| --- | --- | --- |
| 標題（連結到詳細頁） | `display.name` | 顯示 `path` |
| 版本 | `display.version` | 「—」 |
| 說明 | `display.description` | 「—」 |
| 負責人 | `display.owner` | 「—」 |
| 支援的 CLI | `targets` 以標籤顯示（Claude／Codex／Gemini） | 「—」 |
| 狀態 | **通過**（綠）或 **失敗・N 個錯誤**（紅） | — |
| 警告 | `warningCount > 0` 時顯示「N 個警告」；`hasDuplicateName` 為 true 時另顯示 **名稱重複** 標籤 | 不顯示 |

- 卡片的連結是 `/skill?path=` + `encodeURIComponent(path)`。
- 清單上方顯示「共 N 個 Skill」（篩選後為「顯示 M / N 個 Skill」）。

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
| 標題 | `display.name`，讀不到時用 `path`；下方小字顯示 `path` |
| 狀態 | **通過** 或 **失敗・N 個錯誤** |
| 描述資訊 | 表格：名稱、版本、說明、負責人、支援的 CLI、最低版本需求（`minCli`，沒有時「—」）。通過時取 `result.skill`；失敗時取 `display`，讀不到的欄位「—」 |
| 附帶腳本 | 只列路徑清單（`result.skill?.scripts`）。**不顯示內容、沒有執行或下載按鈕**（FR-008）。通過但沒有腳本時「沒有附帶腳本」；驗證失敗（`result.skill` 為 null）時顯示「—」 |
| 錯誤 | 有錯誤時顯示表格，欄位：**錯誤碼、欄位、行號、原因、建議**（行號 0 顯示「—」） |
| 警告 | 另一區、同樣欄位的表格（含 SH-W105） |
| 指令內容 | `body` 以安全 Markdown 元件排版（見「安全呈現」）。`body` 為 null 時不顯示此區 |
| 原始內容 | **只有驗證失敗**且 `source.status = ok` 時顯示：每行前面有行號的等寬文字，可捲到最後一行 |
| 內容無法顯示 | `source.status = notUtf8` →「檔案無法以 UTF-8 顯示」；`empty` →「檔案是空的」；`unreadable` →「無法讀取檔案」 |

| 狀態 | 顯示 |
| --- | --- |
| 找不到 | 404 SH-E201 或沒有 `path` 參數 → **找不到這個 Skill**；連結 **回到目錄** |
| 連線失敗 | 見「共用」 |

## 3. 線上驗證（`/validate`）

| 元件 | 規則 |
| --- | --- |
| 編輯區 | 多行文字框，標籤「SKILL.md 內容」，等寬字型 |
| 上傳 | 「上傳 .md 檔」按鈕（`accept=".md"`）。選檔後：前端先檢查副檔名與大小；通過後呼叫 `/api/validate/upload`，`content` 不為 null 時**放進編輯區**，並顯示結果（US3 情境 3） |
| 驗證按鈕 | 文字「驗證」。編輯區只有空白時**停用**，並顯示提示 **請輸入或上傳 SKILL.md 內容**（US3 情境 7）。驗證中顯示「驗證中…」並停用 |
| 大小檢查 | 按下驗證前，前端以 UTF-8 位元組計算；超過 1,048,576 時不送出，顯示 **內容超過 1 MB（1,048,576 bytes）上限** |
| 結果：通過 | **通過**；列出名稱、版本、負責人、支援的 CLI（US3 情境 1） |
| 結果：失敗 | **失敗・N 個錯誤**；錯誤表格（錯誤碼、欄位、行號、原因、建議） |
| 警告 | 另一區表格。SH-W104 的原因文字包含「線上驗證無法確認腳本檔案」（FR-007） |
| 請求被拒 | SH-E202／SH-E203／SH-E204：顯示 `message` 與 `suggestion`，不顯示驗證結果 |
| 請求失敗或逾時 | 逾時 15 秒。**保留編輯區內容**、驗證按鈕恢復可按，顯示 **驗證請求失敗，請稍後再試**（US3 情境 8） |

## 4. 格式說明（`/docs/skill-format`）

以安全 Markdown 元件顯示 `GET /api/docs/skill-format` 的 `markdown`。文件內的相對連結（例如 `./cli-validate.md`、`./error-codes.md`）在網頁中沒有對應頁面，依下方規則以純文字顯示，不會連到「找不到這個頁面」。

## 安全呈現（FR-008、SC-005）

所有來自 Skill 的文字（名稱、說明、指令內容、原始內容、錯誤訊息）都只能用下列兩種方式呈現：

1. React 文字節點（`{text}`），由 React 自動跳脫。
2. `SafeMarkdown` 元件：react-markdown，**不啟用原始 HTML**（不加 `rehype-raw`），網址使用預設 `defaultUrlTransform`（`javascript:`、`data:` 等協定變成空字串）。自訂 `a` 元件：只有 `http:`、`https:`、`mailto:` 的網址渲染成 `<a href rel="noopener noreferrer" target="_blank">`；網址為空（被清掉的危險協定）、相對路徑或錨點，一律渲染成沒有 `href` 的 `<span>`，只顯示連結文字。

禁止：`dangerouslySetInnerHTML`、`innerHTML`、`eval`、`new Function`。

測試樣本（Vitest 與整合測試共用，放在 `tests/integration/SkillHub.Web.IntegrationTests/Fixtures/xss/`）：

| 樣本 | 位置 | 預期 |
| --- | --- | --- |
| `<script>window.__xss=1</script>` | 指令內容、description | 以文字顯示；DOM 中沒有 `<script>` 元素；`window.__xss` 未定義 |
| `<img src=x onerror="window.__xss=1">` | 指令內容 | 以文字顯示；DOM 中沒有 `img[onerror]` |
| `<svg onload="window.__xss=1">` | 指令內容 | 以文字顯示；DOM 中沒有 `svg` |
| `[點我](javascript:window.__xss=1)` | 指令內容 | `<a>` 的 `href` 不以 `javascript:` 開頭 |
| `[點我](data:text/html,<script>...</script>)` | 指令內容 | `<a>` 的 `href` 不以 `data:` 開頭 |
| `![](javascript:...)`、`![](data:...)` | 指令內容 | `<img>` 的 `src` 不是危險協定 |

## 窄螢幕（Edge Cases）

- 視窗寬度 768px：卡片改為單欄、工具列換行；錯誤表格外層可水平捲動（`overflow-x: auto`），不截掉「驗證」「清除條件」等按鈕。
- 不做完整的手機版設計。
