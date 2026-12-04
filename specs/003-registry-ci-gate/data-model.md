# Data Model: Skill Registry 與 CI 品質閘門（003-registry-ci-gate）

**Feature**: 003-registry-ci-gate | **Owner**: Developer | **Date**: 2026-12-04

本功能沒有資料庫。所有「資料」都是 repo 中的檔案、GitHub Release 與其資產，或執行期間的記憶體物件。檔案格式見 [contracts/registry-files.md](./contracts/registry-files.md)，index.json 見 [contracts/index.md](./contracts/index.md)。

下表的「層」：D＝`SkillHub.Domain/Registry`、A＝`SkillHub.Application/Registry`、I＝`SkillHub.Infrastructure/Registry`、R＝`SkillHub.Registry.Cli`。

## 1. PR 品質閘門（Phase A）

### SkillTag（D）— Phase B 使用，但解析規則在 Domain

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Name` | string | 001 名稱規則 `^[a-z0-9]+(-[a-z0-9]+)*$`、1–64 字 |
| `Version` | `SemVersion` | SemVer 2.0.0；**有 `+build` → SH-E322** |

- `SkillTag.TryParse(string tag)`：只有 `<name>@<version>` 且兩部分都合法才回傳；否則 `null`（＝不是 Skill tag，略過不報錯）。
- 以第一個 `@` 分割（名稱規則不允許 `@`）。

### SemVersion（D）

- `Major`、`Minor`、`Patch`（非負整數，無前導零）、`PreRelease`（識別碼清單，可空）、`Build`（可空）。
- `CompareTo` 依 SemVer 2.0.0 §11 優先順序（`Build` 不參與比較）。
- 001 已有版本格式的正規表示式（`FieldPatterns`），解析時共用同一個樣式，避免兩份規則。

### ChangedSkill（A）

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `SkillDirectory` | string | 相對 repo 根目錄，`/` 分隔 |
| `Change` | enum `Added`／`Modified`／`Deleted`／`Full` | research R11；`Full` 用於 publish |
| `ChangedFiles` | list of string | 該資料夾內變更的檔案 |

### RepoChange（A）

`git diff --name-status` 的一筆：`Status`（A／M／D）、`Path`。由 `IGitRepository.GetChangesAsync(base, head)` 產生。

### ExceptionList / ExceptionEntry（D）

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `File` | string | 相對 Skill 資料夾；不可絕對、不可含 `..`；`\` 正規化為 `/` |
| `Line` | string | 命中行完整原文（不含換行），序數比較 |
| `Reason` | string | 去空白後不可為空 |
| `SourceLine` | int | 在 `skillhub-exceptions.yml` 中的行號（錯誤訊息用） |

- YAML 解析在 Infrastructure（`ExceptionListReader`，Domain 不可參考 YamlDotNet），產生原始項目；`ExceptionList.Create(原始項目)` 做欄位驗證，回傳 `(ExceptionList? List, IReadOnlyList<GateIssue> Errors)`。有任何錯誤 → `List = null`（整份不生效，SH-E303）。

### DangerousCommandRule / DangerousCommandPolicy（D）

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Id` | string | 唯一，kebab-case |
| `Category` | enum `Network`／`RecursiveDelete`／`DynamicExecution` | |
| `Description` | string | 顯示在錯誤訊息 |
| `Pattern` | `Regex` | `IgnoreCase \| CultureInvariant`，逾時 1 秒 |

### CommandHit（D）

`File`、`LineNumber`（從 1 起）、`LineText`（只在記憶體中比對例外，**不寫進 Gate Report 的 issue message**；`exceptionsUsed.line` 只輸出例外清單中已登記的內容）、`RuleIds`。

### DependencyDeclaration（D）

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Ecosystem` | enum `Npm`／`NuGet` | |
| `Name` | string | npm 依原樣；NuGet 比對時不分大小寫 |
| `VersionText` | string | 宣告中的原文 |
| `ExactVersion` | string 或 null | 確定版本才有值；否則 SH-E307。NuGet Central Package Management：`.csproj` 沒寫版本時取 Skill 資料夾內最近的 `Directory.Packages.props`（`VersionOverride` 優先），找不到 → SH-E307（research R9） |
| `File`、`Line` | string、int | 宣告位置；lock 檔中的間接相依以 lock 檔位置回報 |
| `IsTransitive` | bool | 來自 lock 檔 |

- 同一 `(Ecosystem, Name 正規化, ExactVersion)` 只查一次、只回報一次（取第一個出現位置）。

### LicenseExpression（D）

- SPDX 運算式的語法樹：`Id`（含 `WITH` 例外時只保留主授權）、`And(左, 右)`、`Or(左, 右)`、括號。`AND` 優先於 `OR`（SPDX 規範）。
- `IsApproved(ISet<string> approved)`：`Id` → 在清單（不分大小寫）；`And` → 兩邊都是；`Or` → 任一邊是。
- 無法解析、`LicenseRef-*`、`UNLICENSED`、`SEE LICENSE IN` → 視為「查不到授權」（SH-E305）。

### PackageLookupResult（A）

`Found(license 文字或 null)`、`NotFound`、`Unavailable(原因)`。由 `IPackageRegistry.LookupAsync(ecosystem, name, version)` 產生。

### GateIssue（D）

對應 [gate-report.schema.json](./contracts/gate-report.schema.json) 的 `issue`：`Code`、`Severity`、`File`、`Line`、`Field?`、`Rule?`、`Package?`、`Related?`、`Message`、`Suggestion`。
001 的 `ValidationIssue` 以 `GateIssue.FromValidation` 轉換（檔案＝該 `SKILL.md`，欄位、行號、碼原樣保留，FR-002「結果與本機一致」）。

### CheckResult / SkillGateResult / GateReport（A）

- `CheckResult`：`Check`（enum，十種，見 schema）、`Status`（`Pass`／`Fail`／`Skipped`）、`SkippedReason?`、`Issues`。`Status = Fail` 若且唯若 `Issues` 中有 `error`。
- `SkillGateResult`：`Path`、`Name?`、`Change`、`Checks`（固定順序，見 [registry-cli.md](./contracts/registry-cli.md) gate 檢查流程）、`ExceptionsUsed`、`Passed`。
- `GateReport`：`Mode`、`Base?`、`Head`、`Skills`（依 `Path` 序數排序）、`Repository`、`Passed`（沒有任何錯誤且沒有 `Skipped`）、`Summary`。
- 錯誤與警告排序：檔案 → 行號 → 碼（序數），讓結果可以逐筆比對。

### RegistryPolicy（A）

一次執行讀一次：`DangerousCommandPolicy`、`ApprovedLicenses`（不分大小寫集合）、`ApprovedTeams`（不分大小寫集合）。任一份缺少或無效 → 對所有 Skill 的相關檢查 SH-E313。

## 2. 發佈與 index.json（Phase B）

### ReleaseRecord（D）

對應 `release-record.json`（[registry-files.md](./contracts/registry-files.md) §7）：`Name`、`Version`、`Prerelease`、`Description`、`Owner`、`Targets`、`MinCli`、`PublishedAt`（`DateTimeOffset`，UTC，到秒）、`Source`（`Tag`、`Commit`）、`PublishedBy`、`Packages`（`Cli`、`File`、`Sha256`、`Size`）、`Warnings`、`Tool`。

### PackageArtifact（A）

`Cli`、`FileName`、`Bytes`、`Sha256`。由 `DeterministicZip.Create(IReadOnlyList<(string Path, byte[] Content)>)`（D，純函式）產生。

### RegistryRelease（A）

GitHub Release 的抽象：`Tag`、`IsDraft`、`Assets`（`Name`、`Id`、`Size`）、`Id`。`IReleaseStore` 的實作：`GitHubReleaseStore`（I）、`FileReleaseStore`（I，本機演練與測試：資料夾 `<store>/releases/<tag>/` ＋ `release.json` 記錄 draft 狀態）。

**狀態轉換**（一個 `name@version`）：

```text
(不存在) ──建立 draft、上傳、驗證──▶ Draft ──改為公開＋寫入 index──▶ Published（終態，不可覆蓋）
   ▲                                  │  │
   └──────── 失敗：刪除 draft ◀────────┘  └─ 公開後 index 寫入失敗：補償改回 Draft
Draft ──再次發佈同版本──▶ 覆寫 Draft（US2-AS5，不算重複發佈）
Published ──再次發佈──▶ 拒絕 SH-E324（US2-AS3）
Published ──下架紀錄合併──▶ Published＋deprecated（套件保留，FR-019）
```

### Deprecation / DeprecationLedger（D）

`Name`、`Version`、`Reason`（非空白）、`DeprecatedAt`。`DeprecationLedger.ValidateChange(base, head, publishedVersions)` 回傳 SH-E314 清單：不可刪除、不可修改、不可重複、必須是已發佈版本。

### RegistryIndex（D）

對應 [index.md](./contracts/index.md)：`AsOf`（`DateOnly`）、`Skills`。

- `IndexBuilder.Build(IEnumerable<ReleaseRecord> published, DeprecationLedger ledger, DateOnly asOf, string repoSlug)`（D，純函式）：
  - 依 `Name` 分組、序數排序；版本依 `SemVersion` 排序。
  - 代表版本：最高未下架正式版 → 最高未下架預發布版 → 最高版本（QA 提醒 2）。
  - `stale`：未下架版本中最大 `PublishedAt` 的 UTC 日期，`asOf - 該日 > 180 天`；沒有未下架版本 → `false`。
  - `url`：`https://github.com/{repoSlug}/releases/download/{Uri.EscapeDataString(tag)}/{file}`。
- `IndexInvariants.Check(RegistryIndex)` → SH-E328 清單。
- `IndexSerializer.Serialize(RegistryIndex) → byte[]`：確定性輸出（research R16）。

### IndexStore（A port）

```text
IIndexStore
  ReadAsync()               → (byte[]? Content, string? VersionToken)   // 不存在時兩者皆 null
  WriteAsync(content, expectedToken) → WriteOutcome (Written | Conflict)
  AcquireAsync(timeout)     → IAsyncDisposable 鎖（FileIndexStore：獨占 FileStream；GitHub：no-op，由 concurrency group 負責）
```

- `GitHubIndexStore.WriteAsync`：`registry-index` Release 不存在就自動建立；上傳前先刪除殘留的 `index.next.json`；寫入步驟見 research R18。
- `IndexUpdateUseCase`：取鎖（逾時 → SH-E327）→ 讀來源（公開 Release 的 record、deprecations）→ Build → Invariants → 與現有內容相同就結束 → `WriteAsync`；`Conflict` 從頭重試，最多 3 次 → SH-E327。

## 3. 程式碼 CI（Phase A）

### CoverageReport（A）

- `CoberturaReader`（I）：讀 `package name`、`class filename`、`line number`、`hits`。
- `CoverageAggregator`（A）：以 `(assembly, 正規化後的原始檔路徑, 行號)` 取聯集，`hits > 0` 任一即覆蓋；每個組件 `LineRate = 覆蓋行 / 可量測行`。
- `TrxReader`（I）：`UnitTestResult/@outcome` 計數：`Passed`、`Failed`、`NotExecuted`（＝略過）；略過的測試名稱。
- `CoverageVerdict`：每個組件是否 ≥ 門檻、略過數是否 ≤ 上限。
