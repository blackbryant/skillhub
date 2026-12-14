# Data Model: CLI 安裝器（004-cli-installer）

**Feature**: 004-cli-installer | **Owner**: Developer | **Date**: 2026-12-09

對應 spec Key Entities。檔案格式的逐欄位規則在 `contracts/`，這裡說明實體、關係、驗證與狀態轉換。

## 1. 實體總覽

```mermaid
erDiagram
  RegistrySource ||--o{ CacheEntry : "依來源分開"
  RegistrySource ||--|| RegistryCatalog : "讀取 index.json"
  RegistryCatalog ||--o{ CatalogSkill : contains
  CatalogSkill ||--o{ CatalogVersion : contains
  CatalogVersion ||--o{ CatalogPackage : "每個 CLI 一筆"
  InstallRequest }o--|| CatalogSkill : 指定
  LockFile ||--o{ LockedSkill : contains
  LockedSkill ||--o{ Installation : "每個 CLI 一筆"
  Installation ||--o{ InstalledFile : "原生方式"
  Installation |o--|| AgentsMdBlock : "codex 備援方式"
  Transaction ||--o{ FileChange : 套用
  AuditEntry }o--|| Installation : 記錄
```

## 2. Registry 端（唯讀，來自 003 index.json）

### RegistrySource（設定，FR-007）

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Name` | string | `^[a-z0-9]+(-[a-z0-9]+)*$`；`official` 保留給內建官方 Registry |
| `IndexUrl` | Uri | 必須 `https`，預設連接埠 |
| `PackageUrlPrefix` | string | 必須 `https://` 開頭、以 `/` 結尾；套件 `url` 必須以它開頭（FR-007a） |
| `RedirectHosts` | set of string | 轉址可以去的主機（小寫、不含萬用字元） |
| `Auth` | `none`／`github` | `github` 時加入 `api.github.com`（research R6） |
| `DefinedAt` | `builtin`／`org`／`user` | 只能來自這三層；專案層級不能定義（FR-007） |

`AllowedHosts(source)` ＝ `IndexUrl.Host` ∪ `PackageUrlPrefix` 的主機 ∪ `RedirectHosts` ∪（`Auth=github` 時）`api.github.com`。

### RegistryCatalog／CatalogSkill／CatalogVersion／CatalogPackage

讀取端模型，欄位與 003 [index.md](../003-registry-ci-gate/contracts/index.md) 相同（`name`、`description`、`owner`、`stale`、`allDeprecated`、`versions[]`；`version`、`prerelease`、`deprecated`、`deprecation`、`targets`、`minCli`、`publishedAt`、`packages[]`；`cli`、`url`、`sha256`、`size`）。

`RegistryIndexReader` 的驗證（失敗 → SH-E017，不覆寫既有快取）：

- JSON 可解析、根是物件；`schemaVersion` 是字串且主版號為 `1`。
- 每個 003 schema 的必要欄位存在且型別正確；`name`、`version`、`sha256`（`^[0-9a-f]{64}$`）、`cli` 值符合 schema。
- `packages` 的 `cli` 集合等於 `targets`；`size` ≥ 1。
- 未知欄位忽略（向前相容）。

## 3. 專案端

### InstallRequest（Key Entity「安裝請求」）

| 欄位 | 型別 | 來源 |
| --- | --- | --- |
| `Command` | `install`／`update`／`uninstall`／`list`／`search` | 指令 |
| `SkillName` | string? | `<name>`；`update` 可省略 |
| `Version` | SemVersion? | `<name>@<version>` |
| `Targets` | ordered set of `claude`／`codex`／`antigravity` | `--target`（可重複或逗號分隔，去重，依固定順序） |
| `CodexMode` | `native`／`agents-md`? | `--codex-mode`；`install` 預設 `native`，`update` 沿用 lock 檔 |
| `Force` | bool | `--force` |
| `AllowMajor` | bool | `update --major` |
| `RegistryName` | string? | `--registry` |

### LockFile（FR-011，[lock-file.md](./contracts/lock-file.md)）

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `LockVersion` | string | `"1.0"`；主版號不是 1 → SH-E015 |
| `CreatedDirectories` | sorted set of path | SkillHub 安裝時新建的資料夾（research R10） |
| `AgentsMd` | object? | `createdBySkillHub`；沒有任何備援安裝時省略 |
| `Skills` | list of LockedSkill | 依 `name` 序數排序 |

### LockedSkill／Installation

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Name` | string | 唯一 |
| `Installations` | list | 每個 CLI 最多一筆，依 `claude`、`codex`、`antigravity` 排序 |
| `Installation.Cli` | enum | |
| `Installation.Mode` | `native`／`agents-md` | `agents-md` 只允許 `codex` |
| `Installation.Version` | SemVersion | |
| `Installation.Registry` | string | 來源 Registry 的 **index URL**（不是名稱：名稱是個人設定，URL 才能跨成員一致） |
| `Installation.PackageSha256` | string | 套件 zip 的 sha256 |
| `Installation.MinCli` | string? | 該 CLI 的最低版本需求（顯示用，FR-018a） |
| `Installation.InstalledAt` | DateTimeOffset | ISO 8601 含時區 |
| `Installation.Files` | list of InstalledFile | 原生方式：相對 repo 根目錄、`/` 分隔、序數排序；備援方式為空 |
| `Installation.AgentsMdBlock` | AgentsMdBlock? | 備援方式才有 |

- `InstalledFile`：`Path`、`Sha256`。
- `AgentsMdBlock`：`Sha256`（LF 正規化後的區塊文字，research R11）、`SeparatorAdded`（bool）。

**不變條件**（讀入時檢查，違反 → SH-E015）：

1. 同一 Skill 的 codex（`native`）與 antigravity 同時存在時，兩者 `Version` 相同，`Files`（都在 `.agents/skills/<name>/` 之下）的路徑與 sha256 完全相同（FR-005a）。兩者的 `PackageSha256` 不同是正常的（codex 套件另含 `AGENTS.md` 區塊檔）。
2. 所有路徑都是相對路徑、`/` 分隔、不含 `..`、不在 `.git/` 之下。
3. 同一路徑只能屬於一個 Skill（可以被同一 Skill 的 codex 與 antigravity 共用）。

### 共用檔案的參照計數（FR-005a）

`RefCount(path)` ＝ lock 檔中列出該路徑的 Installation 數。刪除檔案（更新清除舊檔、移除、失敗復原）前，扣掉本次要移除的 Installation 後 `RefCount > 0` 的檔案保留。

## 4. 版本選擇決策表（FR-004、FR-013，research R12）

**選版單位**（QA F2，FR-010）：每個單位各自執行一次本表，各自成功或失敗。

**規則 6 與規則 15 的界線**（QA N1）：先確認單位中**每個** CLI 都至少有一個版本支援（否則 SH-E002，規則 6），再取成對交集（沒有共同版本 → SH-E009，規則 15）。

- 獨立單位：`claude`；codex（`agents-md`）；codex（原生）或 antigravity 其中**只有一個**要處理。
- 成對單位：同一次操作同時處理同一 Skill 的 codex（原生）**與** antigravity（共用 `.agents/skills/<name>/`，FR-005a）——兩者合成一個單位，一起成功或失敗。
- 只處理 codex（原生）／antigravity 其中一個，而另一個已安裝：選出的版本必須等於已安裝的版本，否則 SH-E009（規則 15）。

候選 `C` ＝ 該 Skill 中 `targets` 包含**這個單位的所有 CLI** 的版本（獨立單位只有一個 CLI；成對單位是兩者的交集）。`GA(v)`＝正式且未下架。

| # | 指令 | 情況 | 結果 |
| --- | --- | --- | --- |
| 1 | install／update | 指定版本 `v`，`v` 不存在 | SH-E001 |
| 2 | install／update | 指定版本 `v`，`v` 已下架 | SH-E007（附原因） |
| 3 | install／update | 指定版本 `v`，`v` 不支援這個單位的 CLI | 這個單位 SH-E002（列出 `v` 支援的 CLI）；其他單位不受影響 |
| 4 | install／update | 指定版本 `v` 可用（含預發布、降版） | 選 `v` |
| 5 | install | 未指定；`C` 中有 `GA` | 最高的 `GA` |
| 6 | install | 未指定；Skill 沒有任何版本支援這個單位的 CLI | 這個單位 SH-E002；其他單位不受影響 |
| 7 | install | 未指定；`C` 只有預發布或已下架 | SH-E001（「沒有可安裝的正式版本」，提示可指定的預發布版本） |
| 8 | update | 目前 `cur` 未下架；同 major 有 `GA` > `cur` | 最高者 |
| 9 | update | 目前 `cur` 未下架；同 major 沒有 `GA` > `cur` | `UpToDate`（含 `cur` 是預發布：不降版、不換到別的預發布） |
| 10 | update | 目前 `cur` 已下架；同 major 有 `GA` > `cur` | 最高者，SH-W003（原因） |
| 11 | update | 目前 `cur` 已下架；同 major 沒有 `GA` > `cur` | SH-E013（不降版、不說已是最新；提示指定版本、`--major` 或移除） |
| 12 | update | 有更高 major 的 `GA`、沒有 `--major` | 依 8–11，另加 SH-W002（新 major） |
| 13 | update | `--major` | 所有 major 中最高的 `GA` > `cur`；沒有 → 同 9／11 |
| 14 | update | 某些更高版本不支援要更新的 CLI | 從 `C` 排除，SH-W008 列出被略過的版本 |
| 15 | install／update | 成對單位沒有兩者都支援的候選；或只處理其中一個，選出的版本不等於另一個已安裝的版本 | SH-E009（QA recheck 提醒 4） |

## 5. 安裝單位的狀態（list、install、update、uninstall 共用）

每個 Installation 依磁碟比對得到一個狀態：

| 狀態 | 判斷 | list 顯示 | install 同版本 | update／uninstall |
| --- | --- | --- | --- | --- |
| `Intact` | 每個檔案存在且 sha256 相符（備援：區塊存在且雜湊相符） | 完整 | 已安裝，成功（`unchanged`） | 照常 |
| `Missing` | 有檔案不存在，其餘相符（備援：`AGENTS.md` 不存在或找不到區塊） | 缺少 N 個 | 補回（`repaired`） | update：補回或更新；uninstall：視為已刪除 |
| `Modified` | 至少一個檔案存在但 sha256 不符（修改優先於缺少） | 已修改 N 個 | SH-E011 | SH-E011；`--force` 才繼續 |
| `Corrupt` | `AGENTS.md` 區塊損毀 | 區塊損毀 | SH-E016 | SH-E016（`--force` 不能繞過） |

## 6. 交易（Transaction，FR-010，research R8）

```mermaid
stateDiagram-v2
  [*] --> Preparing: 取得寫入鎖、復原殘留交易
  Preparing --> Discarded: 任何驗證失敗（專案未動）
  Preparing --> Applying: 寫 journal.json
  Applying --> Committed: 全部移動完成、lock 檔寫入
  Applying --> RollingBack: 任何 I/O 失敗
  RollingBack --> RolledBack: 依 journal 反向復原
  Committed --> [*]: 刪除 tx 資料夾、寫稽核
  RolledBack --> [*]: 刪除 tx 資料夾、寫稽核（SH-E019）
  Discarded --> [*]: 刪除 tx 資料夾、寫稽核
```

- 一次指令處理多個單位時，**每個單位一個交易**，依「Skill 名稱序數、CLI 固定順序」逐一執行；同一 Skill 的 codex（原生）與 antigravity 合併成一個交易（FR-010 例外）。
- `FileChange`：`Add(path, stagedPath)`、`Replace(path, stagedPath, backupPath)`、`Delete(path, backupPath)`、`CreateDirectory(path)`、`RemoveDirectory(path)`、`WriteAgentsMd(newBytes)`、`WriteLock(newBytes)`／`DeleteLock`。

## 7. 使用者層級

| 實體 | 位置 | 內容 |
| --- | --- | --- |
| CacheEntry（index） | `~/.skillhub/cache/<key>/index.json`＋`index.meta.json` | 最近一次通過檢查的 index、`fetchedAt`（ISO 8601）、`sha256`、`indexUrl` |
| CacheEntry（套件） | `~/.skillhub/cache/<key>/packages/<sha256>.zip` | 驗證通過的套件；讀出時重新驗證 |
| AuditEntry | `~/.skillhub/audit/audit-<yyyy-MM>.jsonl` | 見 [config-and-network.md](./contracts/config-and-network.md) §6 |
