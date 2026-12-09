# Contract: 設定、允許清單、網路、套件限制、快取與稽核

**Feature**: 004-cli-installer | **Owner**: Developer | **Status**: Draft

spec 要求由 Developer 在 `contracts/` 鎖定的數值與格式：允許清單設定方式（FR-007、Assumptions）、官方下載主機（FR-007a）、重試參數（Edge Cases）、解壓上限（FR-008a）、快取與稽核（FR-019、FR-020）。理由見 [research.md](../research.md) R3–R7、R13。

## 1. 設定檔

三個層級，JSON（UTF-8，可有 BOM），未知鍵忽略。不存在＝沒有設定。

| 層級 | 位置 | 可以設定 |
| --- | --- | --- |
| 組織 | `SKILLHUB_ORG_CONFIG` 指定的檔案；否則 Windows `%ProgramData%\SkillHub\config.json`、macOS／Linux `/etc/skillhub/config.json` | `registries`、`defaultRegistry`、`allowUserRegistries`、`disableOfficial` |
| 使用者 | `$SKILLHUB_HOME/config.json`；`SKILLHUB_HOME` 預設 `~/.skillhub`（Windows `%USERPROFILE%\.skillhub`） | `registries`（組織 `allowUserRegistries: false` 時忽略並以 SH-W007 提示）、`defaultRegistry` |
| 專案 | `<repo>/.skillhub/config.json` | **只有** `registry`（名稱）。其他鍵 → SH-W007，忽略 |

```json
{
  "defaultRegistry": "contoso-internal",
  "allowUserRegistries": false,
  "disableOfficial": false,
  "registries": [
    {
      "name": "contoso-internal",
      "indexUrl": "https://github.com/contoso/skills/releases/download/registry-index/index.json",
      "packageUrlPrefix": "https://github.com/contoso/skills/releases/download/",
      "redirectHosts": ["release-assets.githubusercontent.com", "objects.githubusercontent.com"],
      "auth": "github"
    }
  ]
}
```

| 欄位 | 規則（違反 → 該層設定整份無效，指出檔案與欄位；install、update、search → SH-E004「設定無效」並停止，list → SH-W014，uninstall 不讀設定，見 [cli-installer.md](./cli-installer.md) §2 步驟 3） |
| --- | --- |
| `name` | `^[a-z0-9]+(-[a-z0-9]+)*$`；不可為 `official`；同層不可重複；使用者層與組織層同名時以組織層為準 |
| `indexUrl` | `https://`、預設連接埠、沒有使用者資訊（`user:pass@`）、沒有查詢字串 |
| `packageUrlPrefix` | `https://` 開頭、以 `/` 結尾；省略時＝`indexUrl` 去掉最後兩段（`registry-index/index.json`）後的前綴 |
| `redirectHosts` | 主機名稱（小寫、無萬用字元、無連接埠），可為空 |
| `auth` | `none`（預設）或 `github` |

**允許清單** ＝ 內建 `official`（組織 `disableOfficial: true` 時移除）∪ 組織 `registries` ∪ 使用者 `registries`（組織允許時）。

**選用的 Registry**：`--registry` ＞ 專案 `registry` ＞ 使用者 `defaultRegistry` ＞ 組織 `defaultRegistry` ＞ `official`。名稱不在允許清單 → SH-E004。

## 2. 內建官方 Registry（FR-007a，2026-12-09 查證，research R3）

| 項目 | 值 |
| --- | --- |
| `name` | `official` |
| `indexUrl` | `https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json` |
| `packageUrlPrefix` | `https://github.com/blackbryant/skillhub/releases/download/` |
| `redirectHosts` | `release-assets.githubusercontent.com`、`objects.githubusercontent.com`（使用者 2026-12-09 決定保留舊主機，QA F9 已決） |
| `auth` | `none`（公開 repo） |

## 3. 網路

| 項目 | 值 |
| --- | --- |
| 協定 | 只接受 `https`；每一次請求（含轉址後）都檢查 |
| 轉址 | 自行跟隨，最多 5 次；每次的目標主機必須在該 Registry 的允許主機（data-model §2）；換主機時不帶 `Authorization` |
| 每次請求逾時 | 10 秒 |
| 重試 | 3 次，等待 1、2、4 秒 |
| 可重試 | 連線失敗、逾時、HTTP 5xx、429；**只有 index.json** 的 404 也重試 |
| 不重試 | 其他 4xx（套件 404 → SH-E003；index 401／403 → SH-E006，訊息提示私人 Registry 需要憑證） |
| index.json 大小上限 | 16 MiB |
| 套件下載 | 讀到的位元組超過 index `size` 立即中止 → SH-E003；結束時大小必須等於 `size` |
| User-Agent | `skillhub/<版本>`（不含使用者或電腦資訊） |

## 4. 套件內容上限與規則（FR-008a，research R7）

| 項目 | 上限 |
| --- | --- |
| 套件 `size`（zip 檔） | 32 MiB |
| zip 項目數 | 1,000 |
| 單一檔案解壓後 | 8 MiB |
| 全部解壓後 | 32 MiB |

項目名稱、檔案類型、允許範圍、寫入位置的規則見 research R7。任一不符 → SH-E003，不寫入任何檔案。

## 5. 快取（FR-020）

| 內容 | 位置 |
| --- | --- |
| index | `$SKILLHUB_HOME/cache/<key>/index.json`、`index.meta.json`（`indexUrl`、`fetchedAt`、`sha256`） |
| 套件 | `$SKILLHUB_HOME/cache/<key>/packages/<sha256>.zip` |

- `<key>` ＝ Registry 名稱中 `[a-z0-9-]` 字元＋`-`＋`sha256(indexUrl)` 前 12 個小寫 16 進位字元。
- index：下載成功**且**通過 SH-E017 檢查後，才以暫存檔＋`File.Move` 取代快取；否則保留舊快取。
- 什麼時候用快取：網路請求重試後仍失敗（SH-E006 的情況）時改用快取並顯示 SH-W004（含 `fetchedAt`）。能連線時一律用新的 index。
- 套件：寫入專案前一律重新計算 sha256。不符時：能連線 → 刪除快取、重新下載一次（SH-W009），仍不符 → SH-E003；離線 → SH-E003。
- 快取不自動清除（MVP）。

## 6. 稽核紀錄（FR-019）

位置 `$SKILLHUB_HOME/audit/audit-<yyyy-MM>.jsonl`（本機時間的年月），每行一筆 JSON，每個安裝單位一筆；參數錯誤（SH-E190）不記錄。

```json
{"time":"2026-12-09T20:15:00+08:00","command":"install","repo":"F:/work/app","skill":"pr-check","cli":"claude","mode":"native","fromVersion":null,"toVersion":"1.2.0","registry":"https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json","packageSha256":"<64 hex>","result":"installed","code":null,"force":false,"tool":"0.4.0"}
```

| 欄位 | 說明 |
| --- | --- |
| `time` | ISO 8601 含時區 |
| `command` | `install`、`update`、`uninstall` |
| `repo` | repo 根目錄完整路徑（只在使用者層級紀錄中出現，不寫進專案）；找不到 repo（SH-E014）時為 `null` |
| `skill`、`cli`、`mode` | 取自參數與 lock 檔；在確定之前就失敗時為 `null`（例如 `uninstall pr-check` 未帶 `--target` 且 lock 檔損毀，`cli` 為 `null`）。前置失敗（SH-E014、SH-E015、SH-E018、SH-E004）每個由參數可確定的單位各寫一筆，無法確定時寫一筆 `cli: null` |
| `fromVersion`、`toVersion` | 更新前後版本 |
| `registry` | index URL；尚未選定 Registry 就失敗（SH-E014、設定無效等）或 `uninstall` 時 lock 檔沒有記錄可用時為 `null` |
| `packageSha256` | 下載或快取套件的 sha256；未取得時 null |
| `result` | 同 [cli-installer.md](./cli-installer.md) §3 的 `action` |
| `code` | 失敗時的錯誤碼 |
| `force` | 是否使用 `--force` |
| `tool` | 安裝器版本 |

- 不記錄 Token、Authorization 標頭、含簽章的轉址網址、檔案內容。
- 寫入失敗 → SH-W006，操作結果不變（FR-019）。
