# Contract: `skillhub install / update / uninstall / list / search`

**Feature**: 004-cli-installer | **Owner**: Developer | **Status**: Draft

與 001 `validate`、002 `convert` 同一個程式（`skillhub`，.NET global tool，FR-001）。共通選項與 002 [cli-convert.md](../../002-format-converter/contracts/cli-convert.md) 一致。

## 1. 語法

```text
skillhub install   <name>[@<version>] --target <cli>… [--codex-mode native|agents-md] [--force] [--registry <name>]
skillhub update    [<name>[@<version>]] [--target <cli>…] [--major] [--force]
skillhub uninstall <name> [--target <cli>…] [--force]
skillhub list
skillhub search    [<keyword>] [--registry <name>]

共通：[--format text|json] [--ci] [--verbose]
```

| 選項 | 適用 | 說明 |
| --- | --- | --- |
| `<name>[@<version>]` | install（必填）、update（選填）、uninstall（必填，不可帶版本） | `name` 符合 001 名稱規則；`version` 符合 SemVer（不含 `+build`）。格式錯誤 → SH-E190 |
| `--target <cli>` | install（必填）、update、uninstall（選填：省略＝該 Skill 已安裝的全部 CLI） | `claude`、`codex`、`antigravity`；可重複或逗號分隔；重複只算一次；其他值（含 `gemini`）→ SH-E190 |
| `--codex-mode native\|agents-md` | install | 預設 `native`。不含 codex 時指定 → SH-E190。update 不接受（沿用 lock 檔，FR-005b） |
| `--force` | install、update、uninstall | 範圍見 research R17 |
| `--major` | update | 允許跨 major（FR-013）。與 `@<version>` 同時使用 → SH-E190 |
| `--registry <name>` | install、search | 允許清單中的名稱。`update`、`list` 一律用 lock 檔記錄的來源（FR-020），`uninstall` 不連網，所以這三個指令指定 `--registry` → SH-E190（QA F6） |
| `--format`、`--ci`、`--verbose` | 全部 | 同 002 |
| `--scope` | — | 不支援。`--scope project` 接受且無作用；`--scope user` → SH-E190「user 範圍尚未支援」（spec Assumptions） |

## 2. 處理順序

| 步驟 | install、update | uninstall | list | search |
| --- | --- | --- | --- | --- |
| 1 解析參數 | ✓ | ✓ | ✓ | ✓ |
| 2 找 repo 根目錄 | ✓ | ✓ | ✓ | 選用（QA F5） |
| 3 讀設定 | ✓ | — | ✓ | ✓ |
| 4 讀 lock 檔 | ✓ | ✓ | ✓ | — |
| 5 寫入鎖、復原 | ✓ | ✓ | — | — |

1. 解析參數（SH-E190，不連線、不讀檔）。
2. 找 repo 根目錄：從目前目錄往上找 `.git`（資料夾或 `gitdir:` 檔案）。找不到 → SH-E014。**`search` 例外**：不需要 Git repo（FR-002 只限制安裝）；找得到時才讀專案設定，找不到時只用組織／使用者設定與 official。
3. 讀設定（組織 → 使用者 → 專案，[config-and-network.md](./config-and-network.md) §1）；專案設定有不允許的鍵 → SH-W007。組織或使用者設定無效：install、update、search → SH-E004「設定無效」，整個指令停止（不可退回預設值，否則組織的 `disableOfficial` 等限制會失效）；list → SH-W014，照常顯示本機狀態但不檢查更新；uninstall 不連網、不讀設定，不受影響（QA F7）。
4. 讀 lock 檔（不存在＝空）。損毀 → SH-E015。`search` 不讀 lock 檔，所以 lock 檔損毀不影響搜尋（QA F5）。
5. **寫入指令**（install、update、uninstall）：取得寫入鎖（SH-E018）→ 復原殘留交易（SH-W012）→ 重新讀 lock 檔。

### install

6. 檢查 Registry 在允許清單（SH-E004）→ 取得 index（網路或快取，SH-E006、SH-E017、SH-W004）。
7. 找 Skill（SH-E001）→ 選版本（data-model §4，SH-E001、E002、E007、E009）。
8. 每個 `--target`：已安裝？同版本 → 依狀態（`Intact`：`unchanged`；`Missing`：補回；`Modified`：SH-E011）；不同版本 → SH-E008；codex 方式不同 → SH-E010。版本與 codex 方式**都不同**時先檢查版本：即使有 `--force` 也是 SH-E008（不會順便升降版）；要改方式請指定已安裝的版本 `@<已裝版本>` 加 `--force`（QA F10）。
9. 下載或取快取套件 → sha256、大小（SH-E003）→ 內容檢查（SH-E003）→ 寫入位置檢查（SH-E003）→ 衝突檢查（SH-E005）。
10. 套用交易（SH-E019）→ 寫 lock 檔 → 稽核（SH-W006）。

### update

6. 決定要處理的 (Skill, CLI)：未指定 Skill → lock 檔全部；未指定 CLI → 該 Skill 已安裝的全部。指定但沒有安裝 → SH-E012（整個指令不改動任何檔案）。lock 檔沒有任何 Skill 且未指定 Skill → 「沒有已安裝的 Skill」，結束碼 0。
7. 依每份 Skill 的來源 Registry 取得 index（來源不在允許清單 → SH-E004）。
8. 若只指定了 codex（原生）與 antigravity 其中一個，而另一個也已安裝 → SH-E009（FR-005a；QA recheck 提醒 4 同樣歸 SH-E009）。
9. 選版本（data-model §4）。`UpToDate` 且檔案 `Intact` → `unchanged`；`UpToDate` 但 `Missing` → 補回（`repaired`）。
10. 修改檢查（SH-E011，`--force` 才繼續）→ 下載與驗證（同 install 9）→ 交易：寫入新檔、刪除新版本沒有的舊檔（參照計數保護共用檔）→ lock 檔 → 稽核。

### uninstall

6. 決定要處理的 CLI（同 update 6；沒有安裝 → SH-E012）。
7. 修改檢查（SH-E011）；只移除共用檔案的其中一個 CLI 時不檢查（FR-014）。
8. 交易：刪除參照計數歸零的檔案、`AGENTS.md` 區塊（含分隔空行）、變空的 `createdDirectories`；lock 檔沒有任何 Skill → 刪除 lock 檔（FR-015）→ 稽核。
9. 不連網。

### list

6. 每個 Installation 比對磁碟（data-model §5）。
7. 依各來源 Registry 取得 index（網路 → 快取 → 都沒有則只顯示本機，SH-W004／SH-W005）。顯示可用更新（依 data-model §4 規則 8／12／13 的結果）、是否已下架與原因。來源不在允許清單 → SH-W013；組織或使用者設定無效 → SH-W014（見步驟 3）。
8. 結束碼 0（lock 檔損毀、非 Git repo 除外）。不取寫入鎖。

### search

6. 取得 index（網路 → 快取；都沒有 → SH-E006）。
7. 關鍵字（不分大小寫，序數比對）比對 `name`、`description`、`owner` 的子字串；沒有關鍵字＝全部。排除 `allDeprecated`。
8. 每份顯示代表版本：最高正式未下架版本；沒有則最高未下架預發布版本（標示「預發布」）。顯示該版本的 `targets`、`stale`（久未更新）。依 `name` 序數排序。沒有結果 → 空清單，結束碼 0。

## 3. 結果的 `action`

| action | 意義 |
| --- | --- |
| `installed` | 新安裝 |
| `updated` | 版本改變（升或降） |
| `repaired` | 同版本，補回缺少的檔案 |
| `unchanged` | 已安裝／已是最新，沒有寫入 |
| `switched` | `--force` 改變 codex 安裝方式 |
| `removed` | 已移除 |
| `failed` | 失敗，沒有改動（交易已復原或未開始） |

## 4. 文字輸出

```text
Registry：official（https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json）

OK    pr-check 1.2.0 → claude       installed
      .claude/skills/pr-check/SKILL.md
      .claude/skills/pr-check/scripts/check.ps1
      WARN SH-W011 claude 需要 2.0 以上
OK    pr-check 1.2.0 → codex (agents-md)  installed
      AGENTS.md（pr-check 區塊）
      WARN SH-W001 備援方式不包含腳本（scripts/check.ps1 不會安裝）
FAIL  pr-check → antigravity
      ERROR SH-E002 pr-check 1.2.0 不支援 antigravity（支援：claude、codex）
           → 改用支援的 CLI

安裝 3 個項目：2 成功、1 失敗；lock 檔 skillhub.lock.json
```

`list`：

```text
pr-check     1.2.0   claude       native      完整       有更新 1.3.1；2.0.0 為新 major
pr-check     1.2.0   codex        agents-md   已修改 1   有更新 1.3.1
log-redact   1.0.0   antigravity  native      缺少 1     已下架：<原因>
（index：2026-12-09T10:00:00+08:00 的快取）
```

- 措辭可調整；碼、檔案清單、版本必須與 JSON 一致。
- 檔案路徑一律相對 repo 根目錄、`/` 分隔。

## 5. JSON 輸出（`--format json`、`--ci`）

- stdout 只有一份 JSON，UTF-8 無 BOM、LF、結尾換行。結構：[installer-result.schema.json](./installer-result.schema.json)。
- `--format json` 與 `--ci` 只差 `mode`：`"normal"`／`"ci"`，與 001 `validate`、002 `convert` 相同（QA F8）。
- `results` 依「Skill 名稱序數、CLI 固定順序」排序；`files` 序數排序。
- `exitCode` 欄位等於程序結束碼。參數錯誤（SH-E190，結束碼 64）與 002 相同：只在 stderr 輸出錯誤與用法，stdout 沒有 JSON。
- 不含絕對路徑（repo 根目錄只輸出為 `"."`）、Token、含簽章的網址。

## 6. 與 002、003 的關係

- 寫入的檔案就是 003 套件中的檔案（＝002 轉換器輸出），**不重新轉換、不修改內容**（spec Clarification）。codex 原生方式只寫 `.agents/skills/<name>/`，不寫 `.skillhub/agents-md/<name>.md`；備援方式只把 `.skillhub/agents-md/<name>.md` 的內容合併進 `AGENTS.md`，換行轉成 `AGENTS.md` 原本的格式（research R11）。
- 不讀、不寫 Registry repo；只讀 index.json 與套件。
