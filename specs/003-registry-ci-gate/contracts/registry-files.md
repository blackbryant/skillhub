# Contract: Registry 中的檔案格式

**Feature**: 003-registry-ci-gate | **Owner**: Developer | **Status**: Draft

Registry repo 的配置（與 SkillHub 程式碼同 repo，spec Assumptions）：

```text
skills/<任意路徑>/<skill>/          # Skill 來源；以 SKILL.md 的 name 識別，不以資料夾名稱
  SKILL.md
  skillhub-exceptions.yml           # §1，選用
  scripts/ …、tests/fixtures/ …
registry/
  policy/
    dangerous-commands.json         # §3（安全負責人）
    approved-licenses.json          # §4（安全負責人）
    approved-teams.txt              # §2（安全負責人）
  deprecations.json                 # §6（安全負責人，Phase B）
.gitleaks.toml、.gitleaksignore     # gitleaks 設定與忽略清單（安全負責人）
.github/workflows/*.yml、.github/rulesets/*.json、CODEOWNERS   # 安全負責人（FR-005a）
```

所有文字檔 UTF-8（可有 BOM）。路徑一律相對、以 `/` 分隔。

## 1. 危險指令例外清單 `skillhub-exceptions.yml`（FR-005）

位置：Skill 資料夾根目錄（與 `SKILL.md` 同層），檔名固定。

```yaml
# 每一筆：file（相對於 Skill 資料夾）、line（命中行的完整原文）、reason（不可空白）
exceptions:
  - file: scripts/clean.ps1
    line: "Remove-Item -Recurse -Force $env:TEMP/skillhub-pr-check"
    reason: 清除本 Skill 自己建立的暫存資料夾，路徑固定
```

| 欄位 | 規則 |
| --- | --- |
| `exceptions` | 必填，清單；空清單合法 |
| `file` | 必填；相對路徑、不可含 `..`、不可是絕對路徑；`\` 視同 `/` |
| `line` | 必填字串；與命中行（去掉行尾 `\r\n`／`\n`）**序數比較完全相同**才算登記。前後空白都算內容 |
| `reason` | 必填；去掉空白後不可為空 |
| 其他鍵 | 不允許 |

- 同一 `file`＋`line` 重複 → SH-E303。
- 任何格式錯誤 → SH-E303，**整份例外清單不生效**（所有命中都當作未登記）。
- 一筆登記涵蓋該行所有命中的規則；同一檔案中內容完全相同的多行，一筆登記涵蓋全部（因為它們是同一個指令）。
- 被採用的每一筆都列在 Gate Report 的 `exceptionsUsed`，並以 SH-W301 顯示「須安全負責人核准」。
- 沒有對應命中的登記 → SH-W302。

## 2. 核准團隊清單 `registry/policy/approved-teams.txt`（FR-007a）

```text
# 一行一個 GitHub 團隊；與 CODEOWNERS 使用的團隊一致
@example-org/dev-team-a
@example-org/dev-team-b
@example-org/qa-team
```

- 初始內容就是上面 3 個佔位團隊：001 完整範例與 3 份種子樣本的 `owner` 都在其中（見 [ci-workflows.md](./ci-workflows.md) §6 佔位團隊表）。

- 每行去掉前後空白；空行與 `#` 開頭的行略過。
- 必須符合 001 的 `owner` 格式 `@<組織>/<團隊>`，否則整份無效 → SH-E313。
- 比對不分大小寫（序數忽略大小寫）。

## 3. 危險指令清單 `registry/policy/dangerous-commands.json`（FR-004）

```json
{
  "schemaVersion": "1.0",
  "rules": [
    {
      "id": "del-remove-item-recurse",
      "category": "recursive-delete",
      "description": "遞迴刪除（Remove-Item -Recurse 與別名）",
      "pattern": "\\b(Remove-Item|ri|rm|del|erase|rd|rmdir)\\b.*\\s-(r|re|rec|recu|recur|recurs|recurse)\\b"
    }
  ]
}
```

- `category`：`network`、`recursive-delete`、`dynamic-execution`。
- `id` 唯一，符合 `^[a-z0-9]+(-[a-z0-9]+)*$`。
- `pattern` 必須能以 .NET `Regex` 編譯；任何一條無效 → 整份無效 → SH-E313。
- 初始內容見 [dangerous-commands.md](./dangerous-commands.md)。

## 4. 核准授權清單 `registry/policy/approved-licenses.json`（FR-006）

```json
{
  "schemaVersion": "1.0",
  "licenses": ["MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC", "0BSD"]
}
```

- SPDX 識別碼，比對不分大小寫。必須至少包含 MIT、Apache-2.0、BSD-2-Clause、BSD-3-Clause（spec）。ISC、0BSD 已於 2026-12-07 由使用者核准列入（research R9）。
- `WITH` 例外子句：`Apache-2.0 WITH LLVM-exception` 以主授權 `Apache-2.0` 判斷。
- `LicenseRef-*`、`UNLICENSED`、`SEE LICENSE IN …`、空字串 → 查不到授權 SH-E305。

## 5. 套件（Package）格式（FR-013，Phase B）

- 檔名：`<name>-<version>-<cli>.zip`，例如 `pr-check-1.3.0-antigravity.zip`。
- 內容：002 轉換器對該 CLI 的輸出中所有檔案，zip 內路徑＝002 輸出的相對路徑（等同使用者專案根目錄，002 contracts/output-formats.md）：
  - `claude`：`.claude/skills/<name>/…`
  - `codex`：`.agents/skills/<name>/…`＋`.skillhub/agents-md/<name>.md`
  - `antigravity`：`.agents/skills/<name>/…`（與 codex 的 `.agents/skills/<name>/` 逐位元相同）
- 確定性規則（research R7）：
  1. 項目依路徑（`/` 分隔）序數排序。
  2. 只有檔案項目，沒有資料夾項目。
  3. 不壓縮（stored，等同 `CompressionLevel.NoCompression`）。
  4. 每個項目 `LastWriteTime = 1980-01-01T00:00:00`、`ExternalAttributes = 0`。
  5. 沒有封存註解、沒有項目註解、沒有額外欄位；中央目錄的「建立者」固定 MS-DOS 相容（research R22）。
- sha256：整個 zip 檔位元組的 SHA-256，小寫 16 進位 64 字元。
- 同一份 Skill 內容在 Windows／Linux、不同時間打包，zip 位元組完全相同（SC-004；CI 雙 OS 測試以寫死的期望 sha256 驗證）。

## 6. 下架紀錄 `registry/deprecations.json`（FR-019，Phase B）

```json
{
  "schemaVersion": "1.0",
  "deprecations": [
    {
      "name": "pr-check",
      "version": "1.3.0",
      "reason": "腳本會刪除錯誤的暫存資料夾，請改用 1.3.1",
      "deprecatedAt": "2026-12-20T03:00:00Z"
    }
  ]
}
```

- 只能經 PR 修改，CODEOWNERS 指定安全負責人。
- `gate` 對這個檔案的檢查（SH-E314）：
  - 格式正確；`reason` 去空白後不可為空；`deprecatedAt` 為 UTC ISO 8601。
  - `name@version` 必須是已發佈版本（在 index.json 中）。
  - 與 base 比較：既有紀錄不可刪除、不可修改（不可撤銷）；只能新增。
  - 同一 `name@version` 不可重複。
- 檔案不存在＝沒有任何下架。

## 7. 發佈紀錄 `release-record.json`（FR-017、FR-021，Phase B）

每個 Skill Release 的一個資產，在 draft 階段上傳，公開後不再修改。它是重新產生 index.json 的資料來源（FR-017：不依賴 index.json 本身）。

```json
{
  "schemaVersion": "1.0",
  "name": "pr-check",
  "version": "1.3.0",
  "prerelease": false,
  "description": "提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單",
  "owner": "@example-org/dev-team-a",
  "targets": ["claude", "codex", "antigravity"],
  "minCli": { "claude": "2.0" },
  "publishedAt": "2026-12-04T08:15:00Z",
  "source": { "tag": "pr-check@1.3.0", "commit": "0123456789abcdef0123456789abcdef01234567" },
  "publishedBy": "github-actor-name",
  "packages": [
    { "cli": "claude", "file": "pr-check-1.3.0-claude.zip", "sha256": "…64 hex…", "size": 2048 }
  ],
  "warnings": [
    { "code": "SH-W304", "message": "codex：AGENTS.md 備援方式不會自動提供腳本，請改用原生 Skill 或由 004 安裝腳本" }
  ],
  "tool": { "name": "skillhub-registry", "version": "0.1.0" }
}
```

- `packages` 依 `cli` 序數排序；`targets`、`minCli` 原樣取自 001 驗證結果。
- 不包含任何機密、Token、Skill 指令內容。
