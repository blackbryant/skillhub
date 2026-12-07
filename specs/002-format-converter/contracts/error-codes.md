# Contract: 002 錯誤碼、警告碼與結束碼

**Feature**: 002-format-converter | **Owner**: Developer | **Status**: Draft（隨 spec/plan/tasks PR 送三方核准）

## 編號規則

- 002 使用 **`SH-E210`–`SH-E219`**、**`SH-W210`–`SH-W219`**（research R11）。
- 已被占用、不可使用：001 `SH-E101`–`E120`、`SH-E190`、`SH-E199`、`SH-W101`–`W103`；006 `SH-E201`–`E206`、`SH-E299`、`SH-W104`、`SH-W105`（006 保留 `SH-E201`–`E209`）；003 `SH-E3xx`、`SH-W3xx`；RFC-001 §4.6／004 `SH-E001`–`E006`。
- 001 的格式錯誤與警告（`SH-E1xx`、`SH-W1xx`）原樣出現在轉換結果中，不重新編號（FR-001、FR-010）。
- 每一筆都有 欄位／行號／原因／建議（沿用 001 的欄位結構）。`欄位` 用 001 的檔案層級標示（`（檔案）`、`（描述資訊）`、`（指令內容）`）或鍵名；行號 `0`＝不適用。
- 一經發佈不改號、不重用。

## 轉換錯誤（這份 Skill 失敗，不寫入任何輸出）

| 碼 | 欄位 | 行號 | 觸發條件 | 訊息範例 | 建議範例 | FR |
| --- | --- | --- | --- | --- | --- | --- |
| SH-E210 | `targets` | `targets` 的行號 | 指定的 CLI 不在這份 Skill 的 `targets` 中 | 這個 Skill 不支援 codex（支援：claude、gemini） | 在 targets 加入 codex，或不要指定 codex | FR-002、US2-AS2 |
| SH-E211 | `name` | `name` 的行號 | 同一次資料夾轉換有兩份以上 Skill 的 `name` 相同（每一份都回報） | 名稱「pr-check」重複：skills/a/SKILL.md、skills/b/SKILL.md | 改用不同名稱 | FR-009、US2-AS5 |
| SH-E212 | `（指令內容）` | 第一個命中的行（訊息列出全部行號） | 目標含 gemini，指令內容有 `!{`（Gemini 會執行 shell 指令） | 指令內容第 12、30 行有 Gemini 會執行 shell 指令的語法「!{」 | 移除這個語法；需要執行的步驟請寫成文字說明，由使用者自行執行 | FR-005、US1-AS6 |
| SH-E213 | `description` 或 `（指令內容）` | 第一個命中的行（訊息列出全部行號） | 目標含 codex，說明或指令內容有 SkillHub 區塊標記格式的文字 | 第 15 行有 SkillHub 區塊標記「<!-- skillhub:」，會讓 AGENTS.md 區塊切錯 | 移除或改寫這段文字 | FR-004、Edge Cases |
| SH-E214 | `（檔案）` | 0 | 輸出路徑是既有的一般檔案，或輸出資料夾（解析真實路徑後）是來源本身或在來源之下。**整個請求不轉換任何 Skill**，結果只有這一筆（`path` 為輸出路徑） | 輸出資料夾 skills/out 在來源資料夾 skills 之內 | 指定來源以外的輸出資料夾 | FR-011 |
| SH-E215 | `（檔案）` | 0 | 寫入輸出資料夾失敗（權限、磁碟已滿、檔案被鎖定）；已還原舊輸出、清除暫存 | 無法寫入輸出資料夾，這份 Skill 的輸出已還原 | 確認輸出資料夾可寫入後重新執行 | FR-008、US2-AS3 |
| SH-E216 | `scripts[i]` | 該值的行號 | 通過 001 驗證後讀取附帶腳本失敗（被刪除、被鎖定） | 無法讀取腳本 scripts/check.ps1 | 確認檔案存在且可讀取後重新執行 | FR-003 |

## 轉換警告（不影響成功）

| 碼 | 欄位 | 行號 | 觸發條件 | 訊息範例 | FR |
| --- | --- | --- | --- | --- | --- |
| SH-W210 | `scripts` | `scripts` 的行號 | 目標含 gemini，Skill 有附帶腳本 | gemini：Gemini 不會自動知道腳本位置，指令內容要用相對路徑描述（腳本在 .gemini/skillhub/pr-check/） | FR-005、US1-AS5 |
| SH-W211 | `（指令內容）` | 第一個命中的行 | 目標含 gemini，指令內容有 `{{args}}` | gemini：第 8 行的 {{args}} 會被替換成使用者輸入的參數 | FR-005、Edge Cases |
| SH-W212 | `（指令內容）` | 第一個命中的行 | 目標含 gemini，指令內容有 `@{` | gemini：第 9 行的 @{...} 會把檔案內容讀入提示 | FR-005、Edge Cases |
| SH-W213 | `scripts` | `scripts` 的行號 | 目標含 codex，Skill 有附帶腳本 | codex：AGENTS.md 備援方式不會自動提供腳本，請改用原生 Skill 或由 004 安裝腳本 | FR-004、US1-AS3 |
| SH-W214 | `（檔案）` | 0 | 目標含 codex，`AGENTS.md` 區塊超過 32768 位元組 | codex：AGENTS.md 區塊 40 KiB，超過 Codex 預設讀取上限 32 KiB | research R3 |

- 警告訊息以 CLI 名稱開頭（`gemini：`、`codex：`），讓 003 原樣轉成 `release-record.json` 的 SH-W304 警告。

## 參數錯誤與內部錯誤（stderr，沿用 001）

| 碼 | 結束碼 | 觸發條件 |
| --- | --- | --- |
| SH-E190 | 64 | `convert` 的參數錯誤：缺少路徑或 `--out`、不認識的選項、`--target` 不是 claude／codex／gemini |
| SH-E199 | 70 | 非預期內部錯誤 |

## `skillhub convert` 結束碼

| 結束碼 | 意義 |
| --- | --- |
| 0 | 全部 Skill 轉換成功（可有警告） |
| 20 | 至少一份 Skill 失敗（含 001 驗證失敗、SH-E210–E216） |
| 64 | 參數錯誤（SH-E190），沒有轉換任何 Skill |
| 70 | 非預期內部錯誤（SH-E199） |

- `20` 不與 001（10）、003（30–33、64、70、75）、004（1–6）重複。
