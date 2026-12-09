# Contract: Skill 來源格式（作者說明）

**Feature**: 001-skill-format | **Owner**: Developer | **Status**: Draft
**對應**：FR-001～FR-005、FR-010。完整範例：`examples/skill-format/full-example/`（由 tasks.md 產出）。

> 這份文件就是 FR-010 要求的「格式說明文件」。如果 PM 希望放在 `docs/` 或 README，請由 PM 加連結或搬移（Constitution II）。

## 1. 檔案與資料夾

```text
<skill-name>/
├── SKILL.md          # 唯一的來源檔（檔名全大寫）
└── scripts/          # 選用：附帶的腳本，只能放在這個資料夾內
    └── check.ps1
```

一份 `SKILL.md` 就能發佈給 Claude Code、Codex CLI、Antigravity CLI，轉換由 F02 處理，作者不需要寫三份。

## 2. 檔案結構

```markdown
---
（描述資訊，YAML 格式）
---
（指令內容：給 AI 看的 Markdown，不能是空白）
```

- 第 1 行必須是 `---`，描述資訊結束後再寫一行 `---`。
- 以 UTF-8 儲存（可有或沒有 BOM），換行用 LF 或 CRLF 都可以。

## 3. 描述資訊欄位

| 鍵 | 必填 | 規則 | 範例 |
| --- | --- | --- | --- |
| `name` | 是 | 小寫英數和連字號，1–64 字元；不能以連字號開頭或結尾，不能有連續連字號 | `pr-check` |
| `version` | 是 | 語意化版本 2.0.0（主.次.修），可加預發布或建置資訊；不能加 `v`，不能有前導零 | `1.2.0`、`1.3.0-beta.1` |
| `description` | 是 | 一行文字，1–200 字（中文、英文、emoji 都算 1 字） | `提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單` |
| `owner` | 是 | GitHub 團隊 `@<組織>/<團隊>`，不接受個人帳號 | `@example-org/dev-team-a` |
| `targets` | 是 | 清單，至少一個；可用 `claude`、`codex`、`antigravity`（小寫） | `[claude, antigravity]` |
| `min_cli` | 否 | 對應表；鍵必須出現在 `targets`；值是「主.次」或「主.次.修」 | `{ claude: "2.0", antigravity: "1.2" }` |
| `scripts` | 否 | 清單；Skill 資料夾內的相對路徑，必須是已存在的檔案；`/` 和 `\` 都可以 | `[scripts/check.ps1]` |

其他鍵會得到警告（`SH-W101`），但不會讓驗證失敗。

> 版本號建議加引號（`version: "1.2.0"`、`min_cli: { claude: "2.0" }`），避免 YAML 把 `2.0` 當成數字。驗證器兩種寫法都接受。

## 4. 完整範例

```markdown
---
name: pr-check
version: 1.2.0
description: 提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單
owner: "@example-org/dev-team-a"
targets: [claude, codex, antigravity]
min_cli: { claude: "2.0", codex: "0.40", antigravity: "1.2" }
scripts: [scripts/check.ps1]
---
# PR 自檢

提交 PR 前，請依序執行：
1. `dotnet build`，確認沒有警告。
2. `dotnet test`，確認全部通過。
3. 對照 OWASP Top 10 檢查清單，逐項確認本次變更。
```

> `owner` 以 `@` 開頭，YAML 標準要求加引號。驗證器對頂層 `owner: @...` 沒加引號的寫法會自動當成字串處理（research R15），但建議還是加上引號，其他 YAML 工具才讀得懂。

## 5. 驗證

```bash
skillhub validate skills/pr-check            # 驗證一份
skillhub validate skills                     # 驗證資料夾內所有 Skill
skillhub validate skills --ci                # CI 呼叫模式（JSON）
```

指令細節見 [cli-validate.md](./cli-validate.md)，所有錯誤碼見 [error-codes.md](./error-codes.md)。

## 6. 不在 F01 檢查的項目

- 名稱在 Registry 內是否重複、`owner` 團隊是否真的存在：F03。
- 指令內容或腳本裡的機密、危險指令：F05。
- 轉換成各 CLI 的格式：F02，輸出說明見 [002 cli-outputs.md](../../002-format-converter/guide/cli-outputs.md)（2026-12-09 PM 核准補上反向連結，屬文件連結，不改 001 凍結的格式規則）。
