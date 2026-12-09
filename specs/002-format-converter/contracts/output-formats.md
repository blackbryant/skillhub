# Contract: 三種 CLI 的輸出格式（Claude / Codex / Antigravity）

**Feature**: 002-format-converter | **Owner**: Developer | **Status**: Draft（2026-12-08 Gemini 改為 Antigravity）

依據 [research.md](../research.md) R1–R5、R7。語法檢查見 [cli-syntax.md](./cli-syntax.md)。範例以 001 完整範例 `examples/skill-format/full-example/`（`pr-check` 1.2.0，附 `scripts/check.ps1`）為準；完整快照見 `tests/integration/SkillHub.IntegrationTests/Snapshots/convert/`（T027 測試、T035 建立並人工審查）。

## 共通規則

- 輸出資料夾的配置**等同使用者專案根目錄**：004 安裝器把同一個相對路徑寫進專案即可；003 打包時，每個 CLI 一個 zip，zip 內路徑就是下表的相對路徑（codex 與 antigravity 的 zip 都含同一份 `.agents/skills/<name>/`，codex 另含 `AGENTS.md` 區塊）。
- 文字檔：UTF-8 無 BOM、LF。來源文字先去 BOM、`\r\n` 與 `\r` 轉 `\n`（research R7）。
- 附帶腳本：位元組原樣；路徑相對於 Skill 資料夾，`\` 一律轉成 `/`，重複宣告只輸出一次；符號連結複製目標內容。
- 檔案清單依相對路徑序數排序，分隔符號 `/`。
- 輸出不含時間、電腦名稱、絕對路徑、工具版本。

## 1. 每個 CLI 的「受管理單位」（全有或全無與整份替換的範圍，research R8）

| CLI | 受管理單位（相對輸出資料夾） | 內容 |
| --- | --- | --- |
| `claude` | `.claude/skills/<name>/`（整個資料夾） | `SKILL.md`＋附帶腳本 |
| `codex` | `.agents/skills/<name>/`（整個資料夾）<br>`.skillhub/agents-md/<name>.md`（單一檔案） | Agent Skill（§3a）＋附帶腳本<br>`AGENTS.md` 備援區塊 |
| `antigravity` | `.agents/skills/<name>/`（整個資料夾） | Agent Skill（§3a）＋附帶腳本——**與 codex 的同一個單位、同一份檔案** |

- 轉換成功時，這份 Skill 本次轉換的每個 CLI 的每個單位都整份替換（舊單位中這次沒有的檔案會消失）。
- codex 與 antigravity 同時轉換時，`.agents/skills/<name>/` 只產生、只寫入一次；結果中兩個 CLI 的 `files` 都列出它。只轉其中一個時，同樣替換整個 `.agents/skills/<name>/`（內容與另一個 CLI 需要的相同，所以不會破壞另一個 CLI）。
- 沒有轉換的 CLI 的單位、其他 Skill 的單位、輸出資料夾中其他檔案都不動。

## 2. Claude Code（FR-003）

```text
.claude/skills/pr-check/SKILL.md
.claude/skills/pr-check/scripts/check.ps1
```

- `SKILL.md`＝來源全文（只做正規化），不重新序列化描述資訊；格式以外的欄位也保留。結尾換行照來源。
- 轉換前依 [cli-syntax.md](./cli-syntax.md) §1 檢查：`` !` ``、```` ```! ````、描述資訊 `hooks` → SH-E212；參數與變數佔位符 → SH-W210；`allowed-tools` → SH-W211。

## 3. Codex CLI 與 Antigravity CLI（FR-004、FR-005）

### 3a. Agent Skill（Codex 原生 Skill＝Antigravity Skill）

兩個 CLI 都從 `.agents/skills/<name>/` 讀取 Agent Skills 開放標準格式的 Skill（research R2、R4），所以只有一種輸出，由同一個 renderer 產生，**逐位元相同**（spec FR-005、SC-004）。

```text
.agents/skills/pr-check/SKILL.md
.agents/skills/pr-check/scripts/check.ps1
```

`SKILL.md` 內容（逐位元組；`⏎` 代表 LF，以下省略）：

```markdown
---
name: pr-check
description: "提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單"
metadata:
  version: "1.2.0"
  owner: "@example-org/dev-team-a"
---
# PR 自檢
（以下為來源指令內容，正規化後原樣）
```

- 描述資訊**只有**這些鍵，**順序固定**：`name`、`description`、`metadata`（`version`、`owner`）。
- `name`、`metadata` 的鍵不加引號；所有值以 YAML 雙引號字串輸出（`name` 例外：001 名稱規則保證只有 `[a-z0-9-]`，直接輸出）。跳脫：`\` → `\\`、`"` → `\"`、控制字元 → `\uXXXX`。
- 第二個 `---` 後緊接指令內容（來源結尾 `---` 下一行起的全部文字，正規化後原樣）；內容結尾沒有換行時補一個 `\n`。
- `targets`、`min_cli`、`scripts` 與格式以外的欄位不輸出（research R2）。
- 目標含 antigravity 且 `SKILL.md` 超過 24,000 位元組時警告 SH-W215（Antigravity 只預先載入前 24,000 位元組，research R4）。

### 3b. `AGENTS.md` 備援區塊

```text
.skillhub/agents-md/pr-check.md
```

```markdown
<!-- skillhub:pr-check -->
<!-- pr-check 1.2.0｜由 SkillHub 產生，請勿手動修改 -->
## pr-check

提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單

# PR 自檢
（以下為來源指令內容，正規化後原樣）
<!-- /skillhub:pr-check -->
```

- 第 1 行開始標記、最後一行結束標記（標記中的名稱＝Skill `name`），檔案以 `\n` 結尾。
- 指令內容結尾沒有換行時補一個 `\n`，結束標記獨立成行。
- 不含腳本；Skill 有腳本時警告 SH-W213。檔案超過 32768 位元組時警告 SH-W214。
- 說明或指令內容任一行符合 `<!--\s*/?\s*skillhub:`（不分大小寫）→ SH-E213（只在目標含 codex 時檢查，列出所有來源 `SKILL.md` 行號）。

## 4. 最低版本需求（FR-010、Edge Cases）

- 轉換器不檢查使用者電腦上的 CLI 版本；只在結果的 `targets[].minCli` 帶出本次轉換之 CLI 在 `min_cli` 中的值（沒有宣告時為 `null`）。輸出檔案中不寫最低版本。
