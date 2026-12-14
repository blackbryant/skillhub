# Contract: `skillhub.lock.json`

**Feature**: 004-cli-installer | **Owner**: Developer | **Status**: Draft
**結構定義**：[lock-file.schema.json](./lock-file.schema.json)（JSON Schema draft 2020-12）

## 位置與格式（FR-011）

- repo 根目錄 `skillhub.lock.json`（RFC-001 §4.5）。建議 commit，是否 commit 由各專案決定（spec Assumptions）。
- UTF-8 無 BOM、LF、2 格縮排、結尾一個換行。
- 屬性順序固定（依下方表格順序）；陣列依下方規則排序。同樣的安裝狀態在 Windows／Linux 產生逐位元組相同的內容（`installedAt` 除外，SC-006）。
- 不含絕對路徑、電腦名稱、使用者名稱、Registry 名稱（名稱是個人設定），只記 index URL。
- 第一次安裝時建立；移除最後一份 Skill 時刪除（FR-015）。

## 範例

只裝了 claude（原生）與 codex（`agents-md`）：codex 備援方式只改 `AGENTS.md`，不建立 `.agents/` 資料夾，所以 `createdDirectories` 只有 `.claude/…`。

```json
{
  "lockVersion": "1.0",
  "createdDirectories": [
    ".claude",
    ".claude/skills",
    ".claude/skills/pr-check",
    ".claude/skills/pr-check/scripts"
  ],
  "agentsMd": {
    "createdBySkillHub": false
  },
  "skills": [
    {
      "name": "pr-check",
      "installations": [
        {
          "cli": "claude",
          "mode": "native",
          "version": "1.2.0",
          "registry": "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json",
          "packageSha256": "<64 hex>",
          "minCli": "2.0",
          "installedAt": "2026-12-09T20:15:00+08:00",
          "files": [
            { "path": ".claude/skills/pr-check/SKILL.md", "sha256": "<64 hex>" },
            { "path": ".claude/skills/pr-check/scripts/check.ps1", "sha256": "<64 hex>" }
          ]
        },
        {
          "cli": "codex",
          "mode": "agents-md",
          "version": "1.2.0",
          "registry": "https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json",
          "packageSha256": "<64 hex>",
          "minCli": null,
          "installedAt": "2026-12-09T20:15:00+08:00",
          "files": [],
          "agentsMdBlock": { "sha256": "<64 hex>", "separatorAdded": true }
        }
      ]
    }
  ]
}
```

## 欄位

### 頂層

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `lockVersion` | string | 本版寫入 `"1.0"`。主版號不是 `1` → SH-E015；`1.x`（x > 0）以寬鬆讀取、只能讀，見下方「相容」 |
| `createdDirectories` | array of string | SkillHub 新建的資料夾，序數排序、唯一（research R10） |
| `agentsMd` | object | 只有存在 `agents-md` 安裝時才出現：`createdBySkillHub`（bool） |
| `skills` | array | 依 `name` 序數排序，`name` 唯一 |

### Installation

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `cli` | string | `claude`、`codex`、`antigravity`；依此順序排序；同一 Skill 內唯一 |
| `mode` | string | `native`、`agents-md`（只有 codex 可以是 `agents-md`） |
| `version` | string | SemVer |
| `registry` | string | 來源 Registry 的 index URL（`https`） |
| `packageSha256` | string | `^[0-9a-f]{64}$` |
| `minCli` | string 或 null | index `minCli[cli]` |
| `installedAt` | string | ISO 8601，含時區位移（本機時區），到秒 |
| `files` | array | `native`：`{path, sha256}`，依 `path` 序數排序；`agents-md`：`[]` |
| `agentsMdBlock` | object | 只有 `agents-md`：`sha256`（LF 正規化後的區塊文字，research R11）、`separatorAdded` |

## 讀取時的檢查（違反 → SH-E015，不覆寫）

1. JSON 可解析；`lockVersion` 為 `"1.0"` 時符合 schema（[lock-file.schema.json](./lock-file.schema.json) 描述的就是 `1.0`，任何層級的未知欄位 → SH-E015）；`1.x`（x > 0）依下方「相容」的寬鬆讀取。
2. 路徑：相對、`/` 分隔、無 `..`、無空段、不在 `.git/` 下。
3. data-model §3 的不變條件。
4. `native` 安裝記錄的每個檔案都在該 CLI 的 Skill 資料夾之下（claude：`.claude/skills/<name>/`；codex、antigravity：`.agents/skills/<name>/`）。更新與移除只刪除這個範圍內的檔案，被改壞或合併錯誤的 lock 檔不能讓 SkillHub 刪除範圍外的檔案（2026-12-14 PM 核准的加強防護）。
5. 排序不符**不**算損毀（使用者手動合併 Git 衝突時常見）；下次寫入時會重新排序。

## 相容

- 新版安裝器新增欄位時提高次版號（`1.1`），並發佈對應的 schema；本版的 schema 只描述 `1.0`（QA F3）。
- 本版讀到 `1.x`（x > 0）時用**寬鬆讀取**：不套用 schema 的 `additionalProperties: false`，**任何層級的未知欄位都忽略**；已知欄位仍照本文件與 schema 的型別、必填、格式規則檢查，上方第 2–5 點照常——違反 → SH-E015。
- 舊版寫回時會丟掉不認得的欄位，所以**遇到較新的次版號時只允許唯讀指令**（`list`）；寫入指令（install、update、uninstall）→ SH-E015「lock 檔由較新版本的 SkillHub 產生，請更新安裝器」，不改動任何檔案。
- 主版號不是 `1`（例如 `2.0`）→ 所有指令 SH-E015。
