# Contract: `skillhub validate` 指令

**Feature**: 001-skill-format | **Owner**: Developer | **Status**: Draft

## 語法

```text
skillhub validate <path> [--format text|json] [--ci] [--verbose]
skillhub --help | -h
skillhub --version
```

| 參數 | 必填 | 預設 | 說明 |
| --- | --- | --- | --- |
| `<path>` | 是 | — | 一份 `SKILL.md`，或一個資料夾。只接受一個路徑 |
| `--format text\|json` | 否 | `text` | 一般模式的輸出格式 |
| `--ci` | 否 | 關閉 | **CI 呼叫模式**：等同 `--format json`，不輸出色彩，stdout 只有一份 JSON。與 `--format text` 同時出現時以 `--ci` 為準 |
| `--verbose` | 否 | 關閉 | stderr 日誌改為 Debug 等級 |

- 參數錯誤 → stderr 輸出 `SH-E190` 與用法說明，結束碼 `64`。
- 結束碼見 [error-codes.md](./error-codes.md)。

## 路徑規則（FR-009）

1. `<path>` 是檔案：直接驗證這一份。檔名不必是 `SKILL.md`（方便作者驗證草稿），Skill 資料夾＝這個檔案所在的資料夾。
2. `<path>` 是資料夾：
   - 找出底下所有檔名**剛好是** `SKILL.md` 的檔案（遞迴，序數比較，區分大小寫）。
   - 略過名稱為 `.git`、`bin`、`obj`、`node_modules` 的資料夾。
   - 不跟隨資料夾的符號連結，避免掃到 repo 以外或無限迴圈。
   - 一份都找不到 → 一筆結果，內含 `SH-E106`。
3. `<path>` 不存在 → 一筆結果，內含 `SH-E101`（行號 0）。這是驗證失敗（結束碼 10），不是參數錯誤。
4. 輸出的 `path`：相對於目前工作目錄、分隔符號統一為 `/`；不在工作目錄底下時輸出完整路徑（也用 `/`）。

## 文字輸出（`--format text`，一般模式預設）

範例（一份通過、一份失敗）：

```text
FAIL  skills/log-redact/SKILL.md
      ERROR SH-E110 owner (第 1 行): 缺少必填欄位「負責人」（owner）
           → 加上 owner: @<組織>/<團隊>
      ERROR SH-E112 version (第 3 行): 版本必須是「主版號.次版號.修訂號」，目前是「1.2」
           → 例如 1.2.0、1.3.0-beta.1、1.2.0+build.1

PASS  skills/pr-check/SKILL.md
      name=pr-check  version=1.2.0  owner=@example-org/dev-team-a  targets=claude,codex,antigravity
      scripts: scripts/check.ps1
      WARN SH-W101 tags (第 8 行): 不在格式定義內的欄位「tags」
           → 確認拼字；可用的鍵：name、version、description、owner、targets、min_cli、scripts

驗證 2 份 Skill：1 通過、1 失敗；錯誤 2 筆、警告 1 筆
```

- 各 Skill 依 `path` 序數排序，與 JSON 的 `results` 順序相同。

- 輸出到 stdout。只有在 stdout 是終端機、沒有設定 `NO_COLOR` 環境變數，而且不是 `--ci` 時，才加上色彩。
- 文字措辭可以調整，但「代碼、欄位、行號」三項必須與 JSON 輸出一致（SC-003）。

## JSON 輸出（`--format json` 與 `--ci`）

- stdout 只有一份 JSON 文件，UTF-8 無 BOM，結尾一個換行。
- 結構定義：[validation-result.schema.json](./validation-result.schema.json)（JSON Schema draft 2020-12）。這份 Schema 描述的是**輸出**格式，不是 Skill 的格式規則。
- `--format json` 和 `--ci` 的輸出，除了 `mode`（`"normal"`／`"ci"`）以外必須逐位元組相同（SC-003）。

範例：

```json
{
  "schemaVersion": "1.0",
  "tool": { "name": "skillhub", "version": "0.1.0" },
  "mode": "ci",
  "passed": false,
  "summary": { "total": 2, "passed": 1, "failed": 1, "errors": 2, "warnings": 1 },
  "results": [
    {
      "path": "skills/log-redact/SKILL.md",
      "passed": false,
      "skill": null,
      "errors": [
        { "code": "SH-E110", "severity": "error", "field": "owner", "line": 1,
          "message": "缺少必填欄位「負責人」（owner）", "suggestion": "加上 owner: @<組織>/<團隊>" },
        { "code": "SH-E112", "severity": "error", "field": "version", "line": 3,
          "message": "版本必須是「主版號.次版號.修訂號」，目前是「1.2」", "suggestion": "例如 1.2.0、1.3.0-beta.1、1.2.0+build.1" }
      ],
      "warnings": []
    },
    {
      "path": "skills/pr-check/SKILL.md",
      "passed": true,
      "skill": {
        "name": "pr-check", "version": "1.2.0",
        "description": "提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單",
        "owner": "@example-org/dev-team-a",
        "targets": ["claude", "codex", "antigravity"],
        "minCli": { "claude": "2.0" },
        "scripts": ["scripts/check.ps1"]
      },
      "errors": [],
      "warnings": [
        { "code": "SH-W101", "severity": "warning", "field": "tags", "line": 8,
          "message": "不在格式定義內的欄位「tags」", "suggestion": "確認拼字；可用的鍵：name、version、description、owner、targets、min_cli、scripts" }
      ]
    }
  ]
}
```

- `results` 依 `path` 序數排序。
- `skill.scripts` 一律用 `/` 分隔，已去除重複；`skill.targets` 已去除重複，保持原始順序。
- `tool.version` 取自組件版本。

## stderr

- 只放 Serilog 日誌、`SH-E190`、`SH-E199`。CI 解析時只讀 stdout。
- 日誌不輸出 Skill 的指令內容（避免機密進入 CI 日誌）。

## 給 003（CI 閘門）的呼叫方式

```bash
dotnet run --project src/SkillHub.Cli -c Release -- validate skills --ci > skillhub-validate.json
```

結束碼 `10` 代表有 Skill 格式錯誤，PR 檢查應判定失敗。把這段接進 GitHub Actions 屬於 003 的範圍。
