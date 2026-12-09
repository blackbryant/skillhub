# Contract: `skillhub convert` 指令

**Feature**: 002-format-converter | **Owner**: Developer | **Status**: Draft

與 001 `skillhub validate`（specs/001-skill-format/contracts/cli-validate.md）同一個程式、同樣的使用方式（FR-013）。

## 語法

```text
skillhub convert <path> --out <dir> [--target <cli>]… [--format text|json] [--ci] [--verbose]
```

| 參數 | 必填 | 預設 | 說明 |
| --- | --- | --- | --- |
| `<path>` | 是 | — | 一份 `SKILL.md`，或一個資料夾。路徑規則與 001 `validate` 完全相同（FR-009）：檔案直接轉換；資料夾遞迴找檔名剛好是 `SKILL.md` 的檔案，略過 `.git`、`bin`、`obj`、`node_modules`，不跟隨資料夾符號連結；找不到 → `SH-E106`；路徑不存在 → `SH-E101` |
| `--out <dir>` | 是 | — | 輸出資料夾（配置等同專案根目錄，見 [output-formats.md](./output-formats.md)）。不存在時自動建立，但**只在第一份 Skill 實際寫入時才建立**（全部失敗時不會留下空資料夾，FR-001、SC-003）；規則見 error-codes.md SH-E214 |
| `--target <cli>` | 否 | 每份 Skill 宣告的全部 CLI | `claude`、`codex`、`antigravity`。可重複（`--target claude --target antigravity`）或逗號分隔（`--target claude,antigravity`），重複值只算一次。其他值（含 `gemini`）→ SH-E190 |
| `--format text\|json` | 否 | `text` | 輸出格式 |
| `--ci` | 否 | 關閉 | 等同 `--format json`，不輸出色彩；`mode` 為 `"ci"` |
| `--verbose` | 否 | 關閉 | stderr 日誌改為 Debug |

- 參數錯誤 → stderr 輸出 `SH-E190` 與用法說明，結束碼 64，不轉換任何 Skill（Edge Cases：指定三種以外的 CLI）。
- 不執行腳本、不連網、不寫輸出資料夾以外的任何位置（FR-011）。

## 處理順序

1. 解析參數。
2. 輸出路徑檢查（research R9）。失敗 → 結果只有一筆 SH-E214，結束碼 20。
3. 找出 Skill（001 `ISkillLocator`），依來源路徑序數排序。
4. 每份 Skill：001 驗證（失敗 → 001 錯誤清單，不輸出）→ 目標檢查（SH-E210）。
5. 同名檢查：在**所有通過 001 驗證的 Skill** 中比較（不論步驟 4 的目標檢查是否通過、不受 `--target` 影響），`name` 相同者全部 SH-E211，不寫入這個名稱的任何輸出（FR-009）。同一份同時有 SH-E210 與 SH-E211 時兩筆都回報。
   - 例：A、B 同名，A 宣告 `[claude]`、B 宣告 `[codex]`，執行 `--target claude` → A：SH-E211；B：SH-E210＋SH-E211；兩份都不輸出。
6. 每份剩下的 Skill：讀腳本（SH-E216）→ 依本次目標做語法檢查（SH-E212、SH-E213、警告，[cli-syntax.md](./cli-syntax.md)）→ 產生所有目標的檔案（codex 與 antigravity 共用的 `.agents/skills/<name>/` 只產生一次）→ 全有或全無寫入（SH-E215；輸出資料夾不存在時在這一步才建立，research R8、R9）。一份失敗不影響其他份。
7. 輸出結果；任一份失敗 → 結束碼 20。

## 文字輸出（`--format text`）

```text
OK    skills/pr-check/SKILL.md  pr-check 1.2.0
      claude  .claude/skills/pr-check/SKILL.md
              .claude/skills/pr-check/scripts/check.ps1
      codex   .agents/skills/pr-check/SKILL.md
              .agents/skills/pr-check/scripts/check.ps1
              .skillhub/agents-md/pr-check.md
      antigravity  .agents/skills/pr-check/SKILL.md
              .agents/skills/pr-check/scripts/check.ps1
      最低版本：claude 2.0、codex 0.40、antigravity 1.0
      WARN SH-W213 scripts (第 8 行): codex：AGENTS.md 備援方式不會自動提供腳本，請改用原生 Skill 或由 004 安裝腳本
           → 優先使用原生 Skill

FAIL  skills/log-redact/SKILL.md  log-redact 1.0.0
      ERROR SH-E210 targets (第 6 行): 這個 Skill 不支援 codex（支援：claude、antigravity）
           → 在 targets 加入 codex，或不要指定 codex

轉換 2 份 Skill：1 成功、1 失敗；錯誤 1 筆、警告 1 筆；輸出資料夾 out
```

- 措辭可調整，但碼、欄位、行號、檔案清單必須與 JSON 一致。

## JSON 輸出（`--format json`、`--ci`）

- stdout 只有一份 JSON，UTF-8 無 BOM、結尾換行。結構：[conversion-result.schema.json](./conversion-result.schema.json)。
- `--format json` 與 `--ci` 的輸出除了 `mode` 之外逐位元組相同。
- `path`：與 001 相同（相對於目前工作目錄、`/` 分隔；不在工作目錄下時輸出完整路徑）。`outputDirectory` 同樣規則。
- `files`：相對輸出資料夾、`/` 分隔、序數排序。`targets` 依 `claude`、`codex`、`antigravity` 順序。codex 與 antigravity 的 `files` 中的 `.agents/skills/<name>/…` 是同一批檔案。

## 給 003 的程式介面（不經過指令列）

- `ConvertSkillsUseCase.ConvertInMemory(SkillSource, IReadOnlyList<CliTarget>?)` → 每個 CLI 的 `(相對路徑, 位元組)` 清單、警告、錯誤；不寫磁碟（data-model §3）。codex 與 antigravity 的清單中 `.agents/skills/<name>/…` 的位元組相同（同一個 byte[] 物件）。003 的 `ConverterAdapter`（003 T091）直接呼叫，zip 內路徑＝這裡的相對路徑。
