# Contract: index.json

**Feature**: 003-registry-ci-gate（Phase B） | **Owner**: Developer | **Status**: Draft
**讀取者**：004 安裝器、006 網頁 | **結構定義**：[index.schema.json](./index.schema.json)（JSON Schema draft 2020-12）

## 位置

`https://github.com/<owner>/<repo>/releases/download/registry-index/index.json`

- 替換時有一次 API 呼叫的時間讀不到（404），讀取端請沿用 RFC SH-E006 的重試（3 次、指數退避）。
- 檔案：UTF-8 無 BOM、LF、2 格縮排、結尾一個換行。

## 範例

```json
{
  "schemaVersion": "1.0",
  "asOf": "2026-12-04",
  "staleAfterDays": 180,
  "skills": [
    {
      "name": "pr-check",
      "description": "提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單",
      "owner": "@example-org/dev-team-a",
      "stale": false,
      "allDeprecated": false,
      "lastPublishedAt": "2026-12-04T08:15:00Z",
      "versions": [
        {
          "version": "1.2.0",
          "prerelease": false,
          "deprecated": false,
          "deprecation": null,
          "targets": ["claude", "codex", "antigravity"],
          "minCli": { "claude": "2.0" },
          "publishedAt": "2026-11-20T02:00:00Z",
          "packages": [
            { "cli": "claude", "url": "https://github.com/example-org/skillhub/releases/download/pr-check%401.2.0/pr-check-1.2.0-claude.zip", "sha256": "…", "size": 2048 }
          ]
        },
        {
          "version": "1.3.0",
          "prerelease": false,
          "deprecated": true,
          "deprecation": { "reason": "腳本會刪除錯誤的暫存資料夾，請改用 1.3.1", "deprecatedAt": "2026-12-20T03:00:00Z" },
          "targets": ["claude", "codex", "antigravity"],
          "minCli": { "claude": "2.0" },
          "publishedAt": "2026-12-04T08:15:00Z",
          "packages": [
            { "cli": "claude", "url": "https://github.com/example-org/skillhub/releases/download/pr-check%401.3.0/pr-check-1.3.0-claude.zip", "sha256": "…", "size": 2112 }
          ]
        }
      ]
    }
  ]
}
```

（範例為節省篇幅，每個版本只列出 claude 一筆、`sha256` 以 `…` 表示；實際每個版本的 `packages` 會列出 `targets` 中每個 CLI 各一筆。）

## 欄位與取值規則

### 頂層

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `schemaVersion` | string | 固定 `"1.0"`；不相容變更才升主版號 |
| `asOf` | string `yyyy-MM-dd` | 產生時的 UTC 日期，stale 以這一天計算 |
| `staleAfterDays` | integer | 固定 180 |
| `skills` | array | 依 `name` 序數排序。Registry 還沒有任何發佈時為 `[]`（FR-017） |

### Skill

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `name` | string | Skill 名稱 |
| `description`、`owner` | string | 取自「代表版本」的 `release-record.json`（見下） |
| `stale` | boolean | 所有**未下架**版本中最近的 `publishedAt` 的 UTC 日期，距 `asOf` **大於** 180 天 → `true`；剛好 180 天 → `false`。全部下架時 → `false`（沒有可安裝版本，改看 `allDeprecated`）（FR-018） |
| `allDeprecated` | boolean | 所有版本都下架 → `true`（FR-019） |
| `lastPublishedAt` | string ISO 8601 UTC | 所有版本（含已下架）中最近的 `publishedAt`，供顯示 |
| `versions` | array | 依 SemVer 2.0.0 優先順序**由低到高**排序（預發布低於同號正式版），不依發佈時間（Edge Cases） |

**代表版本**（決定 Skill 層級的 `description`、`owner`；Edge Cases L122，QA 提醒 2）：依序取第一個存在的：

1. 最高的**未下架正式版**（沒有預發布標記）。
2. 最高的**未下架預發布版**（Skill 只發佈過預發布版，例如只有 `0.1.0-beta.1`）。
3. 最高版本（全部下架時，不論正式或預發布）。

### Version

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `version` | string | SemVer，不含 `+build`（FR-011） |
| `prerelease` | boolean | 版本有 `-` 預發布標記 → `true` |
| `deprecated` | boolean | `registry/deprecations.json` 有這個 `name@version` |
| `deprecation` | object 或 null | `deprecated` 為 `true` 時：`reason`（非空白字串）、`deprecatedAt`（ISO 8601 UTC）；否則 `null` |
| `targets` | array of string | 支援的 CLI，原順序 |
| `minCli` | object | 最低版本需求，可為 `{}`；鍵依 `claude`、`codex`、`antigravity` 順序 |
| `publishedAt` | string ISO 8601 UTC（`Z`） | 取自 `release-record.json` |
| `packages` | array | 每個 `targets` 的 CLI 一筆，依 `cli` 序數排序 |

### Package

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `cli` | string | `claude`、`codex`、`antigravity` |
| `url` | string | 公開 Release 的下載網址；tag 中的 `@` 編碼為 `%40` |
| `sha256` | string | 小寫 16 進位 64 字元（`^[0-9a-f]{64}$`） |
| `size` | integer | 位元組數 |

## 不變條件（寫入前檢查，違反 → SH-E328）

1. 結構符合 schema；`skills` 名稱唯一且已排序；每個 Skill 的 `versions` 唯一且依 SemVer 排序。
2. 每個版本的 `packages` 的 `cli` 集合等於 `targets` 集合。
3. `deprecated` 與 `deprecation` 一致；`allDeprecated` 等於「每個版本都 `deprecated`」。
4. 同一組來源資料（公開 Release 的 `release-record.json`、`deprecations.json`）在同一個 `asOf` 產生的內容逐位元組相同（FR-017、US3-AS4）。

## 給 004 的提醒（不在 003 範圍）

- 已下架版本：拒絕新安裝、提示已安裝者（US3-AS3）。
- `prerelease` 是否預設安裝由 004 決定（Edge Cases）。
- 下載後以 `sha256` 驗證；`url` 必須在 allowlist 內（constitution 資安紅線）。
