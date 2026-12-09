# Data Model: 統一 Skill 格式與格式驗證（001-skill-format）

**Date**: 2026-12-03 | **Plan**: [plan.md](./plan.md) | **Spec**: [spec.md](./spec.md)

F01 沒有資料庫，也不寫檔，所有實體都只存在記憶體中。下表的「層」對應 plan.md 的 Clean Architecture 分層。

## 總覽

```mermaid
classDiagram
  class SkillSource {
    +string Path
    +string SkillDirectory
  }
  class SkillDocument {
    +int FrontmatterStartLine
    +int FrontmatterEndLine
    +FieldNode? Root
    +string Body
    +int BodyStartLine
  }
  class FieldNode {
    +FieldKind Kind
    +string? Scalar
    +IReadOnlyList~FieldNode~ Items
    +IReadOnlyList~FieldEntry~ Entries
    +int Line
  }
  class SkillMetadata {
    +string Name
    +string Version
    +string Description
    +string Owner
    +IReadOnlyList~CliTarget~ Targets
    +IReadOnlyDictionary~CliTarget,string~ MinCli
    +IReadOnlyList~string~ Scripts
  }
  class ValidationIssue {
    +string Code
    +Severity Severity
    +string Field
    +int Line
    +string Message
    +string Suggestion
  }
  class SkillValidationResult {
    +string Path
    +bool Passed
    +SkillMetadata? Skill
    +IReadOnlyList~ValidationIssue~ Errors
    +IReadOnlyList~ValidationIssue~ Warnings
  }
  class ValidationReport {
    +bool Passed
    +IReadOnlyList~SkillValidationResult~ Results
  }
  SkillSource --> SkillDocument : 讀取並切割
  SkillDocument --> FieldNode : Root
  SkillDocument --> SkillMetadata : 套用 SkillFormatRules
  SkillValidationResult --> ValidationIssue
  SkillValidationResult --> SkillMetadata
  ValidationReport --> SkillValidationResult
```

## 實體

### 1. Skill 來源檔（`SkillSource`）— Application

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `Path` | `string` | `SKILL.md` 的完整路徑 |
| `SkillDirectory` | `string` | `SKILL.md` 所在資料夾，也就是腳本路徑的根目錄 |

- 來源：使用者傳入的路徑。是檔案就直接用；是資料夾就依 [contracts/cli-validate.md](./contracts/cli-validate.md) 的規則找出所有 `SKILL.md`。

### 2. 已切割的文件（`SkillDocument`）— Domain

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `FrontmatterStartLine` | `int` | 開頭 `---` 的行號（一般是 1） |
| `FrontmatterEndLine` | `int` | 結尾 `---` 的行號 |
| `Root` | `FieldNode?` | YAML 解析後的根節點；語法錯誤時為 `null` |
| `Body` | `string` | 指令內容（結尾 `---` 之後的全部文字） |
| `BodyStartLine` | `int` | `FrontmatterEndLine + 1` |

- 由 Infrastructure 的 `FrontmatterSplitter` + `YamlFieldTreeReader` 產生。`SH-E101`–`SH-E104` 在這一步產生，並中止流程，不套用欄位規則；此時若指令內容也空白，一併回報 `SH-E105`。
- YAML 合法時一定回傳 `SkillDocument`（即使指令內容空白），`SH-E105` 由 `SkillFormatRules` 和欄位規則一起檢查，確保不會漏報欄位錯誤（FR-006）。
- 「指令內容是否空白」的判斷只寫在 Domain 的 `BodyRules`，讀檔階段與欄位規則階段共用。

### 3. 欄位節點（`FieldNode`）— Domain

把 YAML 節點轉成不依賴 YamlDotNet 的樹，讓 Domain 規則可以單獨做單元測試。

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `Kind` | `FieldKind`（`Scalar`、`Sequence`、`Mapping`） | 節點種類 |
| `Scalar` | `string?` | `Kind=Scalar` 時的值（YAML 原文，已去引號） |
| `Items` | `IReadOnlyList<FieldNode>` | `Kind=Sequence` 時的元素 |
| `Entries` | `IReadOnlyList<FieldEntry>` | `Kind=Mapping` 時的鍵值，保留原始順序 |
| `Line` | `int` | 這個節點在**檔案中**的行號（已加上 frontmatter 起始位移） |

`FieldEntry` = `(string Key, int KeyLine, FieldNode Value)`。

### 4. 描述資訊（`SkillMetadata`）— Domain

只有在**沒有任何錯誤**時才會產生，用來回報讀到的內容（US1 情境 1–3）。

| 欄位 | YAML 鍵 | 型別 | 必填 | 驗證規則（錯誤碼） |
| --- | --- | --- | --- | --- |
| `Name` | `name` | `string` | 是 | 只能用小寫英數和連字號，長度 1 到 64 個字元，不能以連字號開頭或結尾，也不能有連續的連字號（`SH-E111`） |
| `Version` | `version` | `string` | 是 | 遵循語意化版本 2.0.0，可以有預發布標記和建置資訊，但不能有 `v` 前綴，也不能有前導零（`SH-E112`） |
| `Description` | `description` | `string` | 是 | 1 到 200 個字元，以 Unicode 字元數（code point）計算；不能只有空白，也不能有換行（`SH-E113`） |
| `Owner` | `owner` | `string` | 是 | GitHub 團隊，格式為 `@<組織>/<團隊>`，不接受個人帳號（`SH-E114`） |
| `Targets` | `targets` | `IReadOnlyList<CliTarget>` | 是 | 至少一個，可用的值是 claude、codex、antigravity（`SH-E115`）；重複值為警告 `SH-W102`，並自動去除重複 |
| `MinCli` | `min_cli` | `IReadOnlyDictionary<CliTarget,string>` | 否 | 鍵只能使用 `targets` 已宣告的值（`SH-E116`）；值格式為「主版號.次版號」或「主版號.次版號.修訂號」（`SH-E117`） |
| `Scripts` | `scripts` | `IReadOnlyList<string>` | 否 | 相對路徑，實際位置（含解析符號連結）在 Skill 資料夾內（`SH-E118`）；必須是已存在的檔案（`SH-E119`）；重複項目為警告 `SH-W103`；空清單視為沒有腳本 |

- 必填欄位缺少：`SH-E110`，行號＝`FrontmatterStartLine`。
- 欄位型別不對（例如 `targets: claude` 是純量而不是清單）：`SH-E120`。
- 不認識的鍵：警告 `SH-W101`，不影響結果。
- 規則全部集中在 `SkillHub.Domain/Rules/SkillFormatRules.cs`，這是本機與 CI 唯一的規則來源（FR-008）。

### 5. 支援的 CLI（`CliTarget`）— Domain

列舉：`Claude`、`Codex`、`Antigravity`。YAML 中的文字值固定為小寫 `claude`、`codex`、`antigravity`，區分大小寫。輸出時也一律用小寫。

### 6. 驗證問題（`ValidationIssue`）— Domain

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `Code` | `string` | `SH-E1xx` 或 `SH-W1xx`，見 [contracts/error-codes.md](./contracts/error-codes.md) |
| `Severity` | `Severity`（`Error`、`Warning`） | 由 `Code` 決定 |
| `Field` | `string` | YAML 鍵路徑（`owner`、`targets[2]`、`min_cli.claude`、`scripts[0]`），或檔案層級標示 `（檔案）`、`（描述資訊）`、`（指令內容）` |
| `Line` | `int` | 1-based 行號；`0` 代表不適用（檔案不存在、無法讀取、空檔） |
| `Message` | `string` | 錯誤原因（繁體中文） |
| `Suggestion` | `string` | 修正建議或可用的值；不可為空字串（FR-006、FR-007） |

### 7. 單一 Skill 的驗證結果（`SkillValidationResult`）— Domain

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `Path` | `string` | 顯示用路徑，見 contracts 的路徑規則 |
| `Passed` | `bool` | `Errors.Count == 0` |
| `Skill` | `SkillMetadata?` | 通過時才有值 |
| `Errors` | `IReadOnlyList<ValidationIssue>` | 依 `Line` 再依 `Field` 排序，**一次列出全部** |
| `Warnings` | `IReadOnlyList<ValidationIssue>` | 同上排序 |

### 8. 整體驗證報告（`ValidationReport`）— Application

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `Passed` | `bool` | 所有 `Results` 都通過才是 `true` |
| `Results` | `IReadOnlyList<SkillValidationResult>` | 依 `Path` 以序數（ordinal）排序，讓輸出穩定可比對 |

## 狀態轉換

驗證是單次、無狀態的流程，沒有持久化狀態：

```text
讀取位元組 ──失敗──▶ SH-E101 / SH-E102（停止，不套用欄位規則）
   │
切割 frontmatter ──失敗──▶ SH-E103（停止）
   │
解析 YAML ──失敗──▶ SH-E104（停止；若指令內容也空白，一併回報 SH-E105）
   │（YAML 合法，一定進入下一步，不論指令內容是否空白）
套用欄位規則（全部跑完，不在第一個錯誤停下）──▶ SH-E110–SH-E120、SH-W101–SH-W103
   │
檢查指令內容（同一輪，不中止）──空白──▶ SH-E105
   │
無錯誤 ──▶ Passed + SkillMetadata
```

「全部跑完」是 US2 情境 4 的要求：同一份檔案有 3 個欄位錯誤時，3 個都要列出。
