# Contract: 各 CLI 會自動處理的語法

**Feature**: 002-format-converter | **Owner**: Developer（清單變更需安全負責人核准） | **Status**: Draft（2026-12-08 取代 `gemini-syntax.md`）

依 spec Clarifications 2026-12-08 的通用規則：

- 目標 CLI 在載入或呼叫 Skill 時**會自動執行指令**的語法 → 轉換到該 CLI 時**拒絕**（SH-E212），這份 Skill 的所有輸出都不寫入。
- 目標 CLI **會自動讀入檔案或替換參數**的語法 → **原樣保留並警告**。
- 只檢查本次轉換目標包含的 CLI。例如含 `` !`ls` `` 的 Skill 轉到 codex、antigravity 成功，轉到 claude 失敗（US1-AS6）。

查證來源與日期見 [research.md](../research.md) R5（2026-12-08，官方文件）。

## 共通比對規則

- 以「行」為單位；行號＝來源 `SKILL.md` 的行號（與 001 相同：從 1 起算，BOM 不算一行；指令內容第 1 行＝結尾 `---` 的下一行）。同一行多處命中只列一次；同一條規則的多行在**一則**訊息中全部列出，`line` 欄位＝第一個命中的行。
- 比對在 FR-007 正規化（去 BOM、LF）之後進行；序數比較、區分大小寫。
- 不分辨 Markdown 程式碼區塊或行內程式碼：寧可誤擋（紅線：不自動執行腳本）。
- 「描述資訊的鍵」只看最上層的鍵（001 的 `SkillDocument` 已提供鍵與行號）。

## 1. claude（Claude Code）

| # | 語法 | Claude Code 的行為 | 比對方式 | 002 的處理 | 碼 |
| --- | --- | --- | --- | --- | --- |
| C1 | `` !`<指令>` `` | Skill 內容送給 Claude **之前**執行 shell 指令，以輸出取代；不詢問使用者；預設開啟（`disableSkillShellExecution` 預設未設定） | 指令內容中的子字串 `` !` ``（不論前一個字元） | **拒絕** | SH-E212 |
| C2 | ```` ```! ```` 程式碼區塊 | 同上（多行指令） | 指令內容中，去掉行首空白後符合 `^(`{3,}\|~{3,})[ \t]*!` 的行 | **拒絕** | SH-E212 |
| C3 | 描述資訊 `hooks` | Skill 啟用期間依事件自動執行 hook 指令 | 最上層鍵 `hooks` | **拒絕**（欄位 `hooks`、行號＝鍵的行號；PM 2026-12-08 決定，與 C1 同等處理） | SH-E212 |
| C4 | `$ARGUMENTS`、`$ARGUMENTS[N]` | 以使用者輸入的參數取代 | 子字串 `$ARGUMENTS` | 保留＋警告 | SH-W210 |
| C5 | `$N`（`$0`、`$1`…） | 以第 N 個參數取代 | `$` 緊接數字，且前一個字元不是 `\` | 保留＋警告 | SH-W210 |
| C6 | `$<名稱>` | 描述資訊 `arguments` 宣告的具名參數 | 描述資訊有 `arguments` 鍵時，`$` 緊接宣告的名稱、其後不是英數或 `_` | 保留＋警告 | SH-W210 |
| C7 | `${CLAUDE_SESSION_ID}`、`${CLAUDE_EFFORT}`、`${CLAUDE_SKILL_DIR}`、`${CLAUDE_PROJECT_DIR}` 等 | 以執行環境的值取代 | 子字串 `${CLAUDE_` | 保留＋警告 | SH-W210 |
| C8 | 描述資訊 `allowed-tools` | Skill 啟用後，列出的工具（含 Bash）不再詢問使用者 | 最上層鍵 `allowed-tools` | 保留＋警告（001 另有 SH-W101） | SH-W211 |

- C1 比文件的規則嚴格：文件說 `!` 必須在行首或空白後才會執行（`` KEY=!`cmd` `` 不會執行）。002 一律拒絕，避免 Claude Code 日後放寬時漏擋；作者可改寫成 `` ! ` `` 或用文字描述。
- C4–C7 合併成一則 SH-W210，訊息列出命中的語法與行號，例如「claude：第 8、12 行的 $ARGUMENTS、${CLAUDE_SKILL_DIR} 會被 Claude Code 替換」。
- 沒有任何佔位符時，Claude Code 會把使用者輸入以 `ARGUMENTS: <value>` 附加到結尾——這是預設行為，不警告。
- `SKILL.md` 中的 `@path`：Claude Code Skill 文件沒有描述會自動展開，不檢查。

## 2. codex（Codex CLI 原生 Skill 與 `AGENTS.md` 區塊）

- 官方文件沒有描述 Skill 本文或 `AGENTS.md` 中任何執行指令、讀入檔案或參數替換的語法。`$1`–`$9`、`$ARGUMENTS` 只屬於已 deprecated 的 custom prompts，不是 002 的輸出。
- **沒有規則**。（`AGENTS.md` 區塊的 SkillHub 標記衝突 SH-E213 見 [output-formats.md](./output-formats.md) §3b，與本表無關。）

## 3. antigravity（Antigravity CLI）

- 官方文件沒有描述 Skill 或 workflow 中任何執行指令、讀入檔案或參數替換的語法。
- **沒有規則**。

## 4. 讀入檔案的語法

- 三個 CLI 的 Skill 文件目前都沒有「自動讀入檔案」的語法，因此沒有對應規則與警告碼。之後查到時新增一列，使用新的 `SH-W21x`（不重用已定義的碼）。

## 5. 變更程序

- CLI 文件新增或改變這類語法時：Developer 更新本表、research.md R5、`CliSyntaxScannerTests`，PR 需安全負責人核准。
- 把「警告」改為「拒絕」只需要改本表與對應碼，程式結構不變（規則以資料表實作）。
