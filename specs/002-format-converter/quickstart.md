# Quickstart: 驗證 002 格式轉換器

**Feature**: 002-format-converter | **Owner**: Developer | **Date**: 2026-12-08（Gemini 改為 Antigravity）

「怎麼證明它能用」的操作步驟，QA 步驟 #8 可以直接沿用。分兩層：

- **本機可驗證**（§1–§6）：Go 的必要條件。
- **實機**（§7，SC-006）：對應 CLI 未安裝時標「未測」，不阻擋 Go。Linux 雜湊（SC-002）本機無 Linux 時由 003 `ci.yml` 補測，qa-report 標「未測」直到 CI 實際執行。

指令以 PowerShell 為例，在 repo 根目錄執行：

```powershell
$sh = 'dotnet run --project src/SkillHub.Cli -c Release --'
```

## 1. 建置與自動化測試

```powershell
dotnet build SkillHub.sln -c Release
dotnet test SkillHub.sln -c Release --no-build
```

預期：全部通過（Windows 未開開發人員模式時，符號連結測試會略過——本機限制，CI 上為 0）。

## 2. 一份來源產生三種輸出（US1、SC-001）

```powershell
& $sh convert examples/skill-format/full-example --out ./out
Get-ChildItem ./out -Recurse -File | ForEach-Object { $_.FullName }
```

預期：結束碼 0；檔案清單與 contracts/output-formats.md 相同：

```text
.agents/skills/pr-check/SKILL.md
.agents/skills/pr-check/scripts/check.ps1
.claude/skills/pr-check/SKILL.md
.claude/skills/pr-check/scripts/check.ps1
.skillhub/agents-md/pr-check.md
```

`.agents/skills/pr-check/` 是 codex 與 antigravity 共用的同一份檔案（結果中兩個 CLI 都列出）。警告：SH-W213（AGENTS.md 不含腳本）。內容與 `tests/integration/SkillHub.IntegrationTests/Snapshots/convert/full-example/` 逐位元組相同（`ConvertSnapshotTests` 自動比對；種子樣本 `Fixtures/seed/*` 同樣有快照）。

| 情境 | 指令 | 預期 |
| --- | --- | --- |
| 只轉 Claude | `convert <skill> --out o --target claude` | 只有 `.claude/...`；`SKILL.md` 與來源（LF、去 BOM）相同 |
| Codex | `--target codex` | `.agents/skills/<name>/` 與 `.skillhub/agents-md/<name>.md`；區塊首尾標記含名稱 |
| Antigravity | `--target antigravity` | 只有 `.agents/skills/<name>/`（沒有 `AGENTS.md` 區塊）；與 `--target codex` 產生的 `.agents/skills/<name>/` 逐位元相同（SC-004） |
| Claude＋`` !`ls` ``、```` ```! ```` | `Fixtures/convert/claude-shell` | `--target claude`：SH-E212，列出所有行號；`--target codex,antigravity` 成功（US1-AS6） |
| Claude＋`hooks` | `Fixtures/convert/claude-hooks` | `--target claude`：SH-E212（欄位 `hooks`）；`--target codex` 成功 |
| Claude＋`$ARGUMENTS`、`$1`、`${CLAUDE_SKILL_DIR}`、`allowed-tools` | `Fixtures/convert/claude-placeholders` | 成功，原文保留；SH-W210（列出全部行號）、SH-W211 |
| Codex 標記衝突 | `Fixtures/convert/marker-conflict` | SH-E213，列出所有行號；`--target claude,antigravity` 成功 |
| Antigravity 大檔 | `Fixtures/convert/large-body`（`SKILL.md` > 24000 位元組） | 成功；`--target antigravity` 有 SH-W215，`--target codex` 沒有 |

## 3. 不合格時拒絕且不留半成品（US2、SC-003）

每個情境都分「輸出資料夾原本是空的」與「先放好舊輸出」兩次執行，比對執行前後輸出資料夾所有檔案的 sha256（`ConvertAtomicityTests` 自動化）：

| 情境 | 預期 |
| --- | --- |
| 001 錯誤範例集（`Fixtures/invalid/*`） | 001 相同的錯誤（碼、欄位、行號與 `validate --ci` 相同）；結束碼 20；輸出資料夾不變 |
| `log-redact`（只宣告 claude、antigravity）`--target codex` | SH-E210，列出支援的 CLI |
| 資料夾 3 份、1 份格式錯誤 | 2 份成功、1 份失敗；結束碼 20 |
| 資料夾 2 份同名＋1 份不同名 | 同名 2 份 SH-E211；另 1 份成功 |
| `--out` 在來源內（含經符號連結或 `..`） | SH-E214；不轉換任何 Skill |
| `--out` 是既有檔案 | SH-E214 |
| 寫入途中失敗（測試注入） | SH-E215；無舊輸出時沒有任何檔案；有舊輸出時位元組不變；沒有 `.skillhub-staging` 殘留 |
| `--target copilot`、`--target gemini` | SH-E190、結束碼 64 |

## 4. 可重現（US3、SC-002）

`ConvertDeterminismTests`：每個樣本做 LF／CRLF／BOM＋CRLF 三種變體、各轉兩次，所有輸出檔案 sha256 相同。手動：

```powershell
& $sh convert examples/skill-format/full-example --out ./o1
& $sh convert examples/skill-format/full-example --out ./o2
Compare-Object (Get-ChildItem o1 -Recurse -File | Get-FileHash).Hash (Get-ChildItem o2 -Recurse -File | Get-FileHash).Hash   # 預期沒有輸出
```

## 5. CI 呼叫模式（US3-AS3）

```powershell
& $sh convert examples/skill-format --out ./out --ci
```

預期：stdout 只有一份 JSON，符合 contracts/conversion-result.schema.json；與 `--format json` 只差 `mode`。

## 6. 效能（SC-005）

`ConvertPerformanceTests`：單一 Skill 轉三種 CLI（子程序，含啟動）≤ 2 秒。

## 7. 實機（SC-006，CLI 已安裝時才測）

把 `./out` 的內容複製到測試專案根目錄：

1. Claude Code：`/` 選單出現 `pr-check`，可以呼叫。
2. Codex CLI：`/skills` 列出 `pr-check`（位置 `.agents/skills/`）。另把 `.skillhub/agents-md/pr-check.md` 附加到 `AGENTS.md`，`codex "Summarize the current instructions."` 能看到內容。
3. Antigravity CLI（`agy`）：在測試專案中，Skill 清單出現 `pr-check`，可以用 `/pr-check` 呼叫。**記錄描述資訊有 `metadata` 時是否正常載入**（plan 待決事項 2）。
4. 共用檔案：同一個測試專案同時有 Codex 與 Antigravity 時，兩者都列出同一個 `pr-check`（`.agents/skills/pr-check/` 只有一份）。
5. Claude 語法：把含 `` !`echo hi` `` 的 Skill **手動**放進 `.claude/skills/`（不經轉換器）可確認 Claude Code 確實執行——這是 SH-E212 要擋的情況。只在拋棄式測試專案中做，指令只用 `echo`。

## 已知限制

- 程序被強制終止時可能留下 `<out>/.skillhub-staging/`；下次寫入時自動清除超過 1 小時的殘留（research R8；未過期的可能屬於同時執行的另一個程序，不刪）。
