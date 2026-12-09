# QA 驗收報告：SkillHub 網頁畫面（006-web-ui，含 C 版「第一次用」改版）

| 項目 | 內容 |
| --- | --- |
| 功能目錄 | `specs/006-web-ui/` |
| 受測版本 | `developer` / `006-web-ui` @ `d14092c`（已 fast-forward 合併至 `qa` 分支執行驗收；前次基準為 `24b1d99`） |
| 測試日期 | 2026-12-04（C 版「第一次用」改版驗收；初版驗收於 2026-12-03） |
| 測試環境 | Windows 11 (win-x64) / .NET SDK `8.0.427` / Node.js `v24.22.1` / npm `11.19.1` / Headless Chromium 1248 / Gemini CLI (agy) |
| 結論 | **Conditional Go（放行，對應 `VERIFY: GO`；006 改版本身無 Critical／High／Medium 缺陷，附 2 項 Low 建議與既有 1 項 Windows 實體符號連結環境未測條件待 003 Linux CI 補跑）** |

> 驗收原則：QA 黑箱驗收測試（`tests/acceptance/SkillHub.AcceptanceTests/WebUiAcceptanceTests.cs`）完全依據 `spec.md`、`ui-spec.md` 與 `contracts/` 獨立撰寫，實際啟動 `SkillHub.Web.dll` 並以真實 HTTP 請求與真實 Headless Chromium 1248（CDP）操作與截圖驗證；**未修改 `src/` 或任何 Developer 權責檔案**。未實際執行項目（Windows 實體符號連結逃逸、試用期指標 `SC-004`／`SC-006`）均如實標記「未測」，絕不寫「通過」。

---

## 0. 實測指令與執行摘要（2026-12-04 @ `d14092c`）

| 項目 | 實測指令 / 環境 | 結果 |
| --- | --- | --- |
| 建置（Release＋前端） | `dotnet build SkillHub.sln -c Release`（含 `tsc --noEmit` + `vite build`） | 成功，**0 警告、0 錯誤**（29.72 秒） |
| .NET 單元測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.UnitTests`） | **245 通過、0 失敗、0 略過**（259 ms） |
| F01 整合回歸測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.IntegrationTests`） | **35 通過、0 失敗、3 略過**（Windows 符號連結權限） |
| Web API 整合測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.Web.IntegrationTests`） | **134 通過、0 失敗、1 略過**（含新增 6 項 `TemplateValidationTests`；1 項為 Windows 符號連結權限） |
| **QA 黑箱驗收測試** | `dotnet test tests/acceptance/SkillHub.AcceptanceTests/SkillHub.AcceptanceTests.csproj -c Release` | **59 通過、0 失敗、1 略過**（23 秒；含 F01 50 項＋006 9 組黑箱套件，新增 `Web_US4_FR016_ThreeFrontendTemplates_LiveApiAndCliParity`） |
| 前端單元／元件測試 | `npm --prefix src/SkillHub.Web.Client test`（Vitest 5.1.2） | **16 檔、144 通過、0 失敗**（16.63 秒；含 50 筆目錄 459 ms、2,500 行詳頁 976/1,237 ms、新增 `ValidatePage.guided.test.tsx` 20 項、`requiredFields.test.ts` 10 項與行內樣式靜態掃描） |
| **真實 Chromium 1248（CDP）實測** | 啟動 `SkillHub.Web.dll`（`seed + broken-demo` 與 `Fixtures/xss`）＋真實鍵鼠事件與截圖檢視 | 1366×640／1366×768 首屏、768px 全 4 頁單欄與防裁切、Skip Link 與全站鍵盤操作／焦點、3 範本驗證、覆蓋確認對話框、必填欄位清單只依後端結果、全站 0 行內樣式、XSS 0 執行與 0 CSP 違規**皆通過**（發現 2 項 Low 建議，詳第 5 節） |

---

## 1. 驗收條件追溯（spec.md + ui-spec.md → 測試）

### 1.1 既有核心功能回歸（US1–US3、FR-001～FR-013）

| 來源 | 情境 / 需求 | 測試（檔案::測試名稱） | 狀態 | 證據 |
| --- | --- | --- | --- | --- |
| US1-AS1～AS7 | 目錄清單、失敗錯誤數、搜尋「gherkin」、CLI 篩選、狀態篩選、0 筆清除條件、空資料夾格式說明 | `WebUiAcceptanceTests::Web_US1_CatalogApi_*`、`CatalogPage.test.tsx`（19 項）、`filterSkills.test.ts`、Chromium 1366px & 768px 實測 | 通過 | 4 張卡片（3 通過＋1 失敗）渲染正確，改為單選 chips 後交集篩選與清除條件皆通過 |
| US2-AS1～AS4 | 詳細頁完整描述資訊（含 `min_cli`、腳本只列路徑不洩露內容）、失敗錯誤表＋警告區＋附行號原文、不存在 Skill 404 | `WebUiAcceptanceTests::Web_US2_*`、`DetailPage.test.tsx`（16 項）、`SourceView.test.tsx`（4 項）、Chromium 768px 詳細頁實測 | 通過 | 麵包屑、摘要卡正常；失敗 Skill 錯誤行（3,5,7）與警告行（8）正確上色；無「複製相對路徑」與腳本執行／下載鈕 |
| US3-AS1～AS8 | 貼上正確／錯誤驗證、上傳 UTF-8 回填編輯區並自動驗證、>1 MiB／非 `.md`／空位元組拒絕、`SH-W104` 警告、`../` 錯誤、空內容停用按鈕、請求失敗保留內容 | `WebUiAcceptanceTests::Web_US3_*`、`Web_SC003_*`、`ValidatePage.test.tsx`（14 項）、`inputLimits.test.ts`、Chromium 真實檔案上傳實測 | 通過 | 透過 CDP `DOM.setFileInputFiles` 上傳 `.md` 實測回填、自動驗證並同步更新必填清單 |
| FR-001～FR-007 | 三頁介面、目錄排序篩選、詳細頁、1 MiB 上限、與 F01 同源規則、腳本檢查切分 | 上列 `Web_US1`～`Web_US3`、`Web_SC003_*`、Vitest 144/144 | 通過 | 與 CLI 100% 一致；未重複實作驗證規則 |
| FR-008 | 不執行／不回傳腳本、XSS 防護、無行內樣式、路徑穿越與符號連結逃逸防護 | `Web_US2_*`、`Web_FR008_*`、`security.test.ts`（11 項）、Chromium `Fixtures/xss` 實測、`PathTraversalTests`（1 SKIP） | 部分通過／實體符號連結未測 | DOM 0 個 `[style]`、0 CSP 違規、`window.__xss` 未執行、Console 0 JS 錯誤；實體 OS 符號連結逃逸因 Windows 權限限制 `[SKIP]` |
| FR-009～FR-013 | 僅聽 localhost、免登入、`--skills`、降級錯誤頁、單指令＋`--port`、內嵌格式說明 | `Web_US1_*`、`Web_FR012_*`、`FormatDocPage.test.tsx`、Chromium `/docs/skill-format` 實測 | 通過 | 頁首新增 1 分鐘重點摘要（7 欄速查表）＋下方完整 F01 原文（相對連結 0 個 `<a>`） |

### 1.2 C 版「第一次用」介面改版（US4、FR-014～FR-018、ui-spec.md）

| 來源 | 情境 / 需求 | 測試（檔案::測試名稱） | 狀態 | 證據 |
| --- | --- | --- | --- | --- |
| US4-AS1 / FR-014 | 首頁上方 3 任務入口（找 Skill、照範本寫、檢查檔案），下方緊接目錄；1366×768 不捲動可見搜尋框 | Chromium `1366×640`（扣工具列視口）與 `1366×768` 實測＋截圖、`CatalogPage.test.tsx` | 通過 | `1366×640` 實測：`topbarBottom=59`、`heroBottom=296`、3 任務卡水平並列、搜尋框 `top=371..bottom=413`（≤640）、CLI chips `bottom=457`（≤640）；`1366×768` 連首排目錄卡（`top=486`）亦在首屏內 |
| US4-AS2 / FR-014 | 點「找 Skill」捲到目錄並聚焦搜尋框 | Chromium 實測點擊「找 Skill」、`CatalogPage.test.tsx` | 通過 | 點擊後 `document.activeElement` 為 `INPUT[aria-label="搜尋"]` |
| US4-AS3 / FR-014 | 點「照範本寫」進 `/validate` 首焦點在「最小可用範本」；點「檢查檔案」首焦點在「上傳 .md 檔」；直接進入或點導覽列不搶焦點 | Chromium 實測兩入口、直接開啟 `/validate`、點頂部「線上驗證」、點格式說明 CTA、`ValidatePage.guided.test.tsx`、`App.test.tsx` | 通過 | 兩入口首焦點皆正確（`最小可用範本`、`上傳 .md 檔`）；直接輸入 `/validate` 焦點在 `BODY`、點頂部導覽焦點留在連結；隱藏 `<input type="file">` 具 `tabIndex=-1` |
| US4-AS4 / FR-016 | 3 個前端範本（最小可用、含腳本、出錯練習題），不新增後端 API，帶入不自動驗證；驗證結果符合 F01 預期 | `WebUiAcceptanceTests::Web_US4_FR016_*`、`TemplateValidationTests`（6 項）、`ValidatePage.guided.test.tsx`、Chromium 實測網路監控＋結果比對 | 通過 | `/api/templates` 回 404 `SH-E204`；帶入時 `POST /api/validate` 請求增量為 **0**；①最小可用→通過（0 錯 0 警）；②含腳本→通過＋1 警 `SH-W104\|scripts[0]\|8`；③出錯練習題→失敗 3 錯（`SH-E112\|version\|3`、`SH-E114\|owner\|5`、`SH-E118\|scripts[0]\|7`）＋1 警（`SH-W101\|tags\|8`），皆與 CLI 一致 |
| US4-AS5 / ui-spec 4.4 | 編輯區有內容時點範本先彈出 `alertdialog` 詢問覆蓋；取消／Esc／點遮罩保留原內容並還原焦點；確認後覆蓋且不自動驗證 | Chromium 實測 `alertdialog`、`Tab`/`Shift+Tab` 鎖定、`Esc`、取消、點遮罩、確認覆蓋、`ValidatePage.guided.test.tsx` | 通過（附 1 項 Low 鍵鼠邊界） | 初焦點在「取消」；純鍵盤 `Tab`/`Shift+Tab` 循環於「取消」↔「確定覆蓋」；`Esc`/取消/遮罩均保留原內容並還原焦點至觸發按鈕；確認後清空舊結果、不自動驗證、焦點移至編輯區。（註：滑鼠誤點標題後焦點脫離詳見 `BUG-006-R1`） |
| US4-AS6 / FR-017 | 必填欄位提示清單（5 欄）只依後端 `ValidationResult` 標示；未驗證前不標通過／失敗；編輯後回復未驗證；`SH-E101`～`E104` 標示無法判斷 | `requiredFields.test.ts`（10 項）、`ValidatePage.guided.test.tsx`、Chromium 實測（初始、帶入、出錯練習題、修改未重驗、`SH-E103`、上傳 `.md`） | 通過 | 未驗前全 `○ 尚未驗證`；出錯練習題精準標示 `name/description/targets=通過`、`version/owner=未通過`；修改文字立即不發 API 並全回 `○ 尚未驗證`（`.is-warn` 條）；`SH-E103` 全顯 `— 無法判斷`；上傳合法 `.md` 後全顯 `✓ 通過` |
| FR-015 | 目錄 CLI 與驗證狀態改為可直接點選的單選選項（`aria-pressed`），鍵盤可操作，篩選規則同 FR-003 | Chromium 實測 `Tab` + `Space`/`Enter` 切換 `Gemini`＋`失敗`、`CatalogPage.test.tsx` | 通過 | `role="group"` 兩組每次僅 1 個 `aria-pressed="true"`；`Gemini` ∩ `失敗` 精準篩出 `deploy-helper`（1/4），點「清除條件」回復 4 筆 |
| FR-018 / ui-spec §3, §8 | WCAG 2.1 AA（對比 tokens、非僅靠顏色、Skip Link、鍵盤操作、`:focus-visible`、單一 `<h1>`、ARIA 地標）、768px 窄螢幕單欄且按鈕不截斷 | Chromium 實測 Skip Link、`getComputedStyle` 外框、全 4 頁 `768×900` 佈局量測＋截圖、`App.test.tsx`、`styles.css` tokens 檢核 | 通過（附 1 項 Low 視覺建議） | Skip Link 首焦點可見（`left=12px`）並跳至 `#main-content`；`:focus-visible` 實測 `3px solid rgb(22, 101, 52)`；全 4 頁 `h1Count=1`、`inlineStyles=0`；768px 下 3 任務入口／目錄卡／3 步驟／驗證左右欄／詳細摘要皆單欄、0 水平溢位、所有按鈕在 768px 內。（註：錯誤表欄位欄字中斷行詳見 `BUG-006-R2`） |
| SC-001～SC-003、SC-005 | 啟動 ≤ 1 分鐘、50 份 ≤ 2 秒／篩選 ≤ 0.5 秒、SC-003 100% 一致、SC-005 XSS 0 次 | `CatalogPage.perf.test.tsx`（459 ms）、`DetailPage.perf.test.tsx`（976/1,237 ms）、`Web_SC002`/`Web_SC003`、Chromium XSS 實測 | 通過 | 全部量化門檻持續達標 |
| SC-004、SC-006 | 試用期成員 2 分鐘找 Skill、5 分鐘套範本驗證通過（規格明定不列入 006 Go/No-Go） | — | 未測 | 試用期指標，由 PM 於試用階段量測 |

---

## 2. 契約測試（contracts/）

| 契約 | 項目 | 狀態 | 備註 |
| --- | --- | --- | --- |
| `web-api.md` | 6 支既有 API、SPA 路由、未知 `/api/*`（含 `/api/templates`）→ 404 `SH-E204`、不暴露 Skill 資料夾 | 通過 | 改版遵守 FR-016 未新增後端範本 API |
| `error-codes.md` | `SH-W104`、`SH-W105`、`SH-E201`～`SH-E204`、`SH-E190`、`SH-E206`、`SH-E299` | 通過 | 全數回歸通過 |
| `ui-pages.md` & `ui-spec.md` | 頂部導覽（含詳細頁高亮目錄）、Skip Link、首頁任務入口與單選 chips、詳細頁摘要／錯誤行標示／無複製按鈕、線上驗證 3 步驟／3 範本／覆蓋對話框／必填清單、格式說明 1 分鐘摘要＋原文、0 行內樣式、768px 單欄 | 通過 | Vitest 144/144 + 真實 Chromium 1248（1366×640、1366×768、768×900）實測＋截圖確認 |

---

## 3. 邊界與負面測試

| 情境（來自 spec.md Edge Cases、ui-spec.md 或 QA 補充） | 狀態 | 備註 |
| --- | --- | --- |
| 子資料夾無 `SKILL.md`、忽略清單、同名 `hasDuplicateName`、讀不到名稱、Big5/UTF-16/0-byte、目錄不存在、port 佔用／參數錯、路徑穿越 `SH-E201`、熱更新、2,500 行詳頁、斷線降級 | 通過 | 全數於 `SkillHub.AcceptanceTests`（59/59 執行通過）與 Vitest（144/144）回歸通過 |
| `SKILL.md` 符號連結指到 Skill 資料夾外 → 從目錄排除並回 404 | **未測** | Windows 未開開發人員模式，無法建立實體符號連結（`PathTraversalTests` 1 項與 F01 4 項 `[SKIP]`） |
| 編輯區僅空白時點範本直接帶入不彈確認框；「清空編輯區」不彈確認框 | 通過 | Chromium 實測＋`ValidatePage.guided.test.tsx` |
| 編輯區驗證通過後修改單字，必填欄位清單立即回到「尚未驗證」且不觸發 API | 通過 | Chromium 網路監控確認請求增量 0、5 欄位全回復 `○ 尚未驗證` 與 `.is-warn` 條 |
| 貼入無法解析之無 front matter 文字（`SH-E103`），必填欄位清單全數標示「無法判斷」 | 通過 | Chromium 實測＋`requiredFields.test.ts` |
| 覆蓋確認框內以滑鼠點擊非互動標題後再按 `Esc` / `Tab` | **發現 Low 缺陷** | 詳第 5 節 `BUG-006-R1`（焦點落至 `<main tabIndex={-1}>`） |
| 瀏覽器載入時 `/favicon.ico` 請求 | 備註（非缺陷） | 無提供 `favicon.ico` 致瀏覽器網路紀錄出現 404，不影響任何功能與 CSP；無任何 JS 錯誤或 API 錯誤 |

---

## 4. 非功能驗證

| 類別 | 要求（spec SC / 非功能需求） | 量測結果 | 狀態 |
| --- | --- | --- | --- |
| 效能 | `SC-001` 啟動 ≤ 1 分鐘；`SC-002` 50 份 ≤ 2 秒、篩選 ≤ 0.5 秒；2,000 行 ≤ 2 秒 | 啟動 ~1 秒；50 份 API < 1 秒＋前端渲染篩選 459 ms；2,500 行 976 ms / 1,237 ms | 通過 |
| 資安 | `FR-008`、`SC-005` XSS 0 次、CSP 無 `unsafe-inline`、全站 0 行內樣式、不回傳／不執行腳本 | Chromium `xssExecuted=false`、0 CSP violation、DOM `querySelectorAll('[style]').length === 0`、`security.test.ts` 11/11 通過 | 通過 |
| 無障礙 | `FR-018` WCAG 2.1 AA（對比 ≥ 4.5:1、Skip Link、鍵盤操作、`:focus-visible`、單一 `<h1>`、ARIA） | `styles.css` tokens 對比與 `ui-spec.md` §3.1 一致（最低 5.2:1）；Skip Link／鍵盤／`:focus-visible`／地標皆通過實測（僅鍵鼠混合操作見 `BUG-006-R1`） | 通過 |
| 回歸 | F01 CLI 與 006 既有測試不受改版影響 | Unit 245/245、F01 Integration 35/35 (+3 skip)、Web Integration 134/134 (+1 skip)、QA Acceptance 59/59 (+1 skip)、Vitest 144/144 | 通過 |

---

## 5. 缺陷

| ID | 標題 | 嚴重度 | 重現步驟 | 預期 | 實際 | 狀態 |
| --- | --- | --- | --- | --- | --- | --- |
| `BUG-006-R1` | 覆蓋確認對話框內點擊非互動文字後，`Esc` 無法關閉且 `Tab` 會焦點逃逸至背景頁面 | **Low** | 1. 進入 `/validate`，點「最小可用範本」使編輯區有內容。<br>2. 點「含腳本範本」開啟覆蓋確認 `alertdialog`。<br>3. 用滑鼠點擊對話框標題文字「覆蓋目前編輯區內容？」（非按鈕區域）。<br>4. 按 `Escape` 或 `Tab`。 | 對話框維持模態鎖定：`Esc` 關閉對話框並還原焦點；`Tab` 仍鎖定於對話框內的「取消」／「確定覆蓋」。 | 焦點移至對話框外層的 `<main id="main-content" tabIndex={-1}>`，導致掛在 `.modal-dialog` 的 `onKeyDown` 未觸發：`Esc` 無反應，按 `Tab` 焦點逃逸至背景頁面的「最小可用範本」按鈕。 | Open（不阻斷放行；建議後續於 `ConfirmDialog.tsx` 改掛 `document` `keydown` 監聽並為 `.modal-dialog` 加 `tabIndex={-1}`） |
| `BUG-006-R2` | 768px 窄螢幕下，錯誤表格「欄位」欄英文欄位名出現字中斷行 | **Low** | 1. 將視窗設為 `768×900`。<br>2. 進入 `/validate` 帶入「出錯練習題」並驗證（或進入含錯 Skill 詳細頁）。<br>3. 檢視錯誤表格的「欄位」欄。 | `version`、`scripts[0]` 等短欄位名完整單行顯示（若寬度不足則由外層 `.table-wrap` 水平捲動）。 | 因 `td { overflow-wrap: anywhere; }`，`version` 折為 `versio`／`n`、`scripts[0]` 折為 `script`／`s[0]`。內容仍可閱讀且無整頁水平溢位。 | Open（視覺微調建議，不阻斷放行；可於 `IssueTable` 欄位欄套用 `white-space: nowrap`） |

> **既有環境驗證缺口（非程式碼缺陷，風險等級 Medium）**：
> - 本機 Windows 11 未啟用「開發人員模式」，無法建立實體符號連結，導致 `SkillHub.Web.IntegrationTests`（1 項）與 F01（4 項）符號連結測試 `[SKIP]`（未測）。須於 `003-registry-ci-gate` 的 GitHub Actions `ubuntu-latest` runner 上補跑確認 0 skipped。

---

## 6. 放行判斷

- **驗收情境（User Stories US1–US4）**：通過 **25 / 25**（P1：**11 / 11**、P2：**14 / 14**，含 US4 新增 6/6；失敗 0、未測 0）
- **自動化測試總計**：
  - `.NET`（Unit 245 + F01 Integration 35 + Web Integration 134 + QA Acceptance 59）：**473 通過、0 失敗、5 略過**（皆為 Windows 符號連結權限）
  - 前端 Vitest（16 檔）：**144 通過、0 失敗**
- **真實瀏覽器（Chromium 1248）驗證**：1366×640／1366×768 首屏、768px 全 4 頁單欄與防裁切、Skip Link 與全站鍵盤操作／焦點、3 範本驗證、覆蓋確認、必填欄位清單只依後端結果、0 行內樣式與 XSS 0 執行 **全數通過**
- **未解決 Critical / High / Medium 產品缺陷**：**0**（僅 2 項 Low 鍵鼠邊界／視覺微調建議，不阻斷放行）
- **已知問題與緩解**：
  1. 實體 OS 符號連結逃逸測試於 Windows 本機受權限限制未測；緩解：於 `003` GitHub Actions `ubuntu-latest` CI 納入全套 `.NET`（含 `tests/acceptance`）與 `npm test`，確保 0 skipped 驗證。
  2. `SC-004`、`SC-006` 依規格明定為試用期指標，由 PM 於試用階段量測。
  3. `BUG-006-R1`、`BUG-006-R2`（皆 Low）列入後續小修清單，不阻斷本次 C 版改版合併。
- **最終結論**：**Conditional Go（放行，對應 `VERIFY: GO` — 006 C 版「第一次用」改版驗收通過，建議可合併至 `main`）**。
