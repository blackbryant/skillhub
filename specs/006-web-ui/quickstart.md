# Quickstart: 006-web-ui 驗證指南

**Plan**: [plan.md](./plan.md) | **Contracts**: [contracts/](./contracts/)

說明怎麼證明 006 從頭到尾能動。Developer 自測與 QA 驗收都可以照著跑。程式碼細節見 tasks.md。

## 前置條件

- .NET SDK 8.0.4xx（`global.json` 鎖定）。
- Node.js ≥ 20 與 npm（建置前端用）。確認：`node --version`、`npm --version`。
- 在 repo 根目錄執行。範例使用 Git Bash；PowerShell 對照見 [001 quickstart](../001-skill-format/quickstart.md#前置條件)。
- 下文的 `FX` 代表 `tests/integration/SkillHub.IntegrationTests/Fixtures`（F01 的樣本）。

## 1. 建置與測試

```bash
dotnet build SkillHub.sln -c Release            # 會自動 npm ci + npm run build，輸出到 src/SkillHub.Web/wwwroot
dotnet test  SkillHub.sln -c Release
dotnet test  tests/acceptance/SkillHub.AcceptanceTests/SkillHub.AcceptanceTests.csproj -c Release   # QA 驗收測試不在 sln 內，要另外跑
(cd src/SkillHub.Web.Client && npm test)        # Vitest
```

**預期**：建置 0 警告 0 錯誤；`SkillHub.sln` 內的 .NET 測試（含 F01 原有測試）、QA 的 `tests/acceptance`（第二行指令）與 Vitest 全部通過。

## 2. 一個指令啟動（FR-012、SC-001）

```bash
dotnet run --project src/SkillHub.Web -c Release -- --skills "$FX/seed"
```

**預期**：1 分鐘內（不含第一次 `npm ci`）stdout 印出：

```text
SkillHub 網頁介面：http://localhost:5199/
Skill 資料夾：<完整路徑>/Fixtures/seed
按 Ctrl+C 結束
```

用瀏覽器開 `http://localhost:5199/`，看到 3 筆 Skill（gherkin-to-tests、log-redact、pr-check），都是「通過」。

## 3. 目錄：失敗、搜尋、篩選（US1）

準備一個混合資料夾：

```bash
mkdir -p /tmp/sh006 && cp -r "$FX/seed/"* /tmp/sh006/ && cp -r "$FX/invalid/missing-owner" /tmp/sh006/
dotnet run --project src/SkillHub.Web -c Release -- --skills /tmp/sh006
```

| 操作 | 預期 |
| --- | --- |
| 打開首頁 | 4 筆；missing-owner 顯示「失敗・1 個錯誤」，其他 3 筆「通過」（US1 情境 1、2） |
| 搜尋框輸入 `GHERKIN` | 只剩 gherkin-to-tests（情境 3） |
| 支援的 CLI 選 Antigravity | 只剩 targets 含 antigravity 的 Skill（情境 4） |
| 驗證狀態選「失敗」 | 只剩 missing-owner（情境 5） |
| 搜尋 `zzz` | 「找不到符合條件的 Skill」＋「清除條件」；按下後回到 4 筆（情境 6） |

API 對照：`curl -s http://localhost:5199/api/skills` 的 `skills` 有 4 筆，依 `path` 排序。

## 4. 空資料夾、資料夾不存在（US1 情境 7、Edge Cases）

```bash
mkdir -p /tmp/sh006-empty
dotnet run --project src/SkillHub.Web -- --skills /tmp/sh006-empty      # →「目前沒有 Skill」＋格式說明連結
dotnet run --project src/SkillHub.Web -- --skills /tmp/does-not-exist   # → 照常啟動；首頁「Skill 資料夾不存在」
```

## 5. 詳細頁（US2）

| 操作 | 預期 |
| --- | --- |
| 點 pr-check | 描述資訊表格（含最低版本需求、腳本路徑清單）；指令內容以 Markdown 排版；**沒有**腳本內容、執行或下載按鈕 |
| 點 missing-owner | 錯誤表格有一筆 `SH-E110`、欄位 `owner`、行號 1（與 `skillhub validate --ci` 相同）；下方顯示附行號的原始內容 |
| 網址改成 `/skill?path=../../etc/passwd` | 「找不到這個 Skill」＋回到目錄 |
| `curl -s "http://localhost:5199/api/skill?path=..%2F..%2FAGENTS.md"` | HTTP 404、`SH-E201` |

## 6. 線上驗證（US3、SC-003）

開 `/validate`：

| 操作 | 預期 |
| --- | --- |
| 編輯區清空 | 「驗證」按鈕停用，提示「請輸入或上傳 SKILL.md 內容」 |
| 貼上 `$FX/seed/pr-check/SKILL.md` 的內容 → 驗證 | 「通過」，列出名稱、版本、負責人、支援的 CLI；腳本每個都有 SH-W104 警告「線上驗證無法確認腳本檔案」 |
| 貼上 `$FX/invalid/three-errors/SKILL.md` | 3 筆錯誤 SH-E111、SH-E112、SH-E114，行號與 CLI 相同 |
| 上傳 `$FX/invalid/missing-owner/SKILL.md` | 內容放進編輯區、自動顯示結果；修改後可再驗證 |
| 上傳一個 `.txt` 檔 | 拒絕：「只接受副檔名為 .md 的單一文字檔」 |
| 貼上超過 1 MB 的內容 | 不送出：「內容超過 1 MB（1,048,576 bytes）上限」 |
| 停掉後端再按驗證 | 內容保留、按鈕恢復，顯示「驗證請求失敗，請稍後再試」 |

SC-003 的自動比對由整合測試 `OnlineValidationParityTests` 執行：對 `$FX/invalid` 中不需要檔案系統的每個案例，比較 `/api/validate` 與 `skillhub validate --ci` 的錯誤碼、欄位、行號。

```bash
dotnet test tests/integration/SkillHub.Web.IntegrationTests --filter OnlineValidationParity
```

## 7. 安全（FR-008、FR-009、SC-005）

```bash
curl -sI http://localhost:5199/ | grep -i "content-security-policy\|x-content-type-options"   # 兩個標頭都存在
curl -s -o /dev/null -w "%{http_code}\n" -H "Host: evil.example" http://localhost:5199/api/health   # 400
dotnet run --project src/SkillHub.Web -- --skills tests/integration/SkillHub.Web.IntegrationTests/Fixtures/xss
```

打開 xss 資料夾的每個 Skill 詳細頁：`<script>`、`<img onerror>`、`<svg onload>` 只以文字顯示；`javascript:`／`data:` 連結點了沒有作用；瀏覽器開發者工具 Console 沒有執行任何樣本程式碼。

只聽 localhost：`netstat -an | grep 5199` 只看到 `127.0.0.1:5199` 與 `[::1]:5199`。

## 8. 啟動錯誤（Edge Cases）

```bash
dotnet run --project src/SkillHub.Web -- --port abc; echo "exit=$?"     # stderr SH-E190，exit=64
# 另開一個終端機先啟動一個在 5199，再執行：
dotnet run --project src/SkillHub.Web; echo "exit=$?"                   # stderr SH-E206 … --port，exit=69
dotnet run --project src/SkillHub.Web -- --port 5200                    # 改用其他連接埠可正常啟動
```

## 9. 檔案修改後重新整理（Edge Cases）

服務開著時修改 `/tmp/sh006/missing-owner/SKILL.md` 補上 `owner: "@example-org/dev-team-a"`，重新整理首頁與詳細頁 → 該筆變成「通過」。

## 10. 效能（SC-002、Edge Cases）

由測試量測：`CatalogPerformanceTests`（50 份 Skill，`/api/skills` < 1 秒）、`CatalogPage.perf.test.tsx`（50 筆渲染與篩選 < 0.5 秒）、`DetailPage.perf.test.tsx`（2,000 行指令內容渲染 < 2 秒）。

## 走查紀錄（Developer，2026-12-03，T060）

以 curl 對真的服務走過第 2–9 節（瀏覽器操作的部分由 Vitest 元件測試涵蓋，下表標明）。

| 節 | 結果 |
| --- | --- |
| 1 | 建置 0 警告 0 錯誤；.NET、QA 驗收、Vitest 全部通過（數字見 1203-006-implement 報告） |
| 2 | `dotnet run` 7 秒內印出三行啟動訊息；`/` 200、`/api/skills` 3 筆皆通過。**走查時發現**：Web SDK 的 `dotnet run` 原本以專案資料夾為工作目錄，`--skills` 相對路徑會解析到 `src/SkillHub.Web/` 底下而得到空目錄；已在 `SkillHub.Web.csproj` 設定 `RunWorkingDirectory`，指令照本文件不需修改 |
| 3 | 混合資料夾 4 筆、依 path 排序；missing-owner `passed=false`、1 個錯誤。搜尋／篩選由 `CatalogPage.test.tsx` 驗證 |
| 4 | 空資料夾 `skillsRootExists=true`、0 筆；不存在的資料夾照常啟動、`skillsRootExists=false` |
| 5 | pr-check 含 minCli 與腳本路徑、無腳本內容；missing-owner 為 `SH-E110 / owner / 1`；`..%2F..%2FAGENTS.md` → 404 SH-E201 |
| 6 | 貼上 pr-check → 通過、`SH-W104 scripts[0]`；three-errors 的 (碼, 欄位, 行號) 與 CLI 完全相同；上傳 missing-owner 回傳原文；`.txt` → 400 SH-E203。按鈕停用、1 MB、後端停止等畫面行為由 `ValidatePage.test.tsx` 驗證 |
| 7 | CSP、nosniff、Referrer-Policy 都在；`Host: evil.example` → 400；只聽 `127.0.0.1:5199` 與 `[::1]:5199`。XSS 由 `DetailPage.test.tsx`、`SafeMarkdown.test.tsx` 驗證 |
| 8 | 連接埠被占用 → SH-E206、exit 69；`--port abc` → SH-E190、exit 64 |
| 9 | 服務開著時補上 owner，重新請求 `/api/skills` 該筆變成通過 |
| 10 | `CatalogPerformanceTests`、`CatalogPage.perf.test.tsx`、`DetailPage.perf.test.tsx` 通過 |

未在真的瀏覽器目視確認：768px 版面（T058）與第 7 節 Console 無執行樣本，留給 QA 驗收時確認。
