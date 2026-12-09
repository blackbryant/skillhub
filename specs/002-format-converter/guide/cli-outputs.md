# 各 CLI 會得到什麼（Skill 作者說明）

> 對象：寫 Skill 的人。格式本身（欄位、規則、錯誤碼）請看 001 [Skill 格式說明](../../001-skill-format/contracts/skill-format.md)；這份只說明 `skillhub convert` 把同一份 `SKILL.md` 轉成什麼。
> 精確規格：[contracts/output-formats.md](../contracts/output-formats.md)、[contracts/cli-syntax.md](../contracts/cli-syntax.md)、[contracts/cli-convert.md](../contracts/cli-convert.md)。

## 1. 一句話

你只寫一份 `SKILL.md`。轉換器依 `targets` 產生：

| CLI | 得到的檔案（相對輸出資料夾） | 說明 |
| --- | --- | --- |
| Claude Code（`claude`） | `.claude/skills/<name>/SKILL.md`＋腳本 | 你的 `SKILL.md` 原文（只統一換行與編碼） |
| Codex CLI（`codex`） | `.agents/skills/<name>/SKILL.md`＋腳本<br>`.skillhub/agents-md/<name>.md` | Agent Skill＋`AGENTS.md` 備援區塊 |
| Antigravity CLI（`antigravity`） | `.agents/skills/<name>/SKILL.md`＋腳本 | **與 Codex 是同一份 Agent Skill** |

輸出資料夾的配置就等於你專案的根目錄：把裡面的檔案原樣放進專案即可（004 安裝器會幫你做）。

## 2. Codex 與 Antigravity 共用同一份輸出

Codex CLI 與 Antigravity CLI 都讀 `.agents/skills/<name>/SKILL.md`（Agent Skill 格式）。所以：

- 兩者的 `.agents/skills/<name>/` **逐位元組相同**；同時轉換時只產生、只寫入一次。
- 只轉其中一個也會更新這個資料夾，內容與另一個 CLI 需要的相同，不會互相破壞。
- Agent Skill 的描述資訊只保留 `name`、`description`，`version` 與 `owner` 放在 `metadata` 底下；其他欄位（`targets`、`min_cli`、`scripts`、格式以外的欄位）不會出現。指令內容原樣保留。
- Antigravity 只預先載入 `SKILL.md` 的前 24,000 位元組；超過時轉換器會警告（SH-W215）。

## 3. Codex 的 `AGENTS.md` 備援

舊版 Codex 或沒有開啟 Skill 功能時，可以把 `.skillhub/agents-md/<name>.md` 的內容貼進專案的 `AGENTS.md`：

```markdown
<!-- skillhub:pr-check -->
<!-- pr-check 1.2.0｜由 SkillHub 產生，請勿手動修改 -->
## pr-check

（description）

（指令內容）
<!-- /skillhub:pr-check -->
```

- 開始、結束標記讓 004 安裝器能找到並更新這一段。所以你的說明或指令內容**不能**有長得像 `<!-- skillhub:` 的行（SH-E213，只在目標含 codex 時檢查）。
- 備援方式不會提供腳本；Skill 有腳本時會警告（SH-W213），請優先使用原生 Skill。
- Codex 預設只讀 `AGENTS.md` 前 32 KiB；這一段超過 32,768 位元組時會警告（SH-W214）。

## 4. Claude Code 會自動執行或替換的語法

Claude Code 載入 Skill 時，有些語法會**在不詢問你的情況下執行指令**或被替換。轉換成 `claude` 時：

| 語法 | Claude Code 的行為 | 轉換時 |
| --- | --- | --- |
| `` !`指令` `` | 送給 Claude 前先執行 shell 指令 | **拒絕**（SH-E212），列出所有行號 |
| ```` ```! ```` 程式碼區塊 | 同上（多行） | **拒絕**（SH-E212） |
| 描述資訊 `hooks` | 依事件自動執行指令 | **拒絕**（SH-E212） |
| `$ARGUMENTS`、`$0`、`$1`…、`arguments` 宣告的 `$名稱`、`${CLAUDE_…}` | 以參數或環境值替換 | 保留＋警告（SH-W210） |
| 描述資訊 `allowed-tools` | 列出的工具不再詢問 | 保留＋警告（SH-W211） |

- 這些檢查**只在轉成 `claude` 時**進行；同一份 Skill 轉成 codex、antigravity 不受影響。
- 需要執行的步驟請寫成文字說明，由使用者自己執行。

## 5. 失敗時

- 一份 Skill 只要有錯誤（001 格式錯誤、SH-E210–E216），這份 Skill **不會留下任何檔案**，輸出資料夾裡的舊版本保持原樣；其他 Skill 照常轉換。
- 同一次轉換中兩份 Skill 的 `name` 相同 → 兩份都失敗（SH-E211）。
- `min_cli` 不會寫進輸出檔，只出現在轉換結果（`最低版本：…`、JSON 的 `minCli`）。

## 6. 完整範例

001 的完整範例 [examples/skill-format/full-example](../../../examples/skill-format/full-example/SKILL.md)（`targets: [claude, codex, antigravity]`，一支腳本）轉換後的全部檔案在 [full-example-output/](./full-example-output/)：

```text
full-example-output/
├── .agents/skills/pr-check/SKILL.md          ← Codex 與 Antigravity 共用
├── .agents/skills/pr-check/scripts/check.ps1
├── .claude/skills/pr-check/SKILL.md          ← Claude Code（＝來源原文）
├── .claude/skills/pr-check/scripts/check.ps1
└── .skillhub/agents-md/pr-check.md           ← Codex AGENTS.md 備援
```

產生方式：

```bash
skillhub convert examples/skill-format/full-example --out <輸出資料夾>
```

這個資料夾與整合測試的快照逐位元組相同（`GuideExampleTests` 會檢查），不會過期。
