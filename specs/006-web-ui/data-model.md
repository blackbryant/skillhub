# Data Model: SkillHub 網頁畫面（006-web-ui）

**Date**: 2026-12-03 | **Plan**: [plan.md](./plan.md) | **Spec**: [spec.md](./spec.md)

沒有資料庫，每次請求都重新掃描 Skill 資料夾（research R17）。F01 的實體（`SkillDocument`、`SkillMetadata`、`ValidationIssue`、`SkillValidationResult`）照用，見 [001 data-model](../001-skill-format/data-model.md)。本文件只列**新增或修改**的部分。

## 總覽

```mermaid
classDiagram
  class SkillValidationResult { <<F01>> }
  class DocumentReadResult {
    +SkillDocument? Document
    +IReadOnlyList~ValidationIssue~ Issues
    +string? SourceText
    +SourceStatus SourceStatus
  }
  class SkillDisplayInfo {
    +string? Name
    +int? NameLine
    +string? Version
    +string? Description
    +string? Owner
    +IReadOnlyList~CliTarget~ Targets
  }
  class CatalogEntry {
    +string RelativePath
    +SkillDisplayInfo Display
    +SkillValidationResult Result
  }
  class Catalog {
    +string SkillsRoot
    +bool SkillsRootExists
    +IReadOnlyList~CatalogEntry~ Entries
  }
  class SkillDetail {
    +CatalogEntry Entry
    +string? Body
    +string? SourceText
    +SourceStatus SourceStatus
  }
  class OnlineValidation {
    +SkillValidationResult Result
    +string? Content
  }
  Catalog --> CatalogEntry
  CatalogEntry --> SkillDisplayInfo
  CatalogEntry --> SkillValidationResult
  SkillDetail --> CatalogEntry
  OnlineValidation --> SkillValidationResult
```

## Domain（修改／新增）

### `ScriptCheckMode`（新增，列舉）

| 值 | 使用者 | 腳本檢查 |
| --- | --- | --- |
| `FileSystem` | F01 CLI、網頁目錄與詳細頁 | 語法（SH-E118）、重複（SH-W103）、存在與否（SH-E119）、是否資料夾（SH-E119）、符號連結逃逸（SH-E118） |
| `SyntaxOnly` | 網頁線上驗證 | 語法（SH-E118）、重複（SH-W103）；其餘改為每個腳本一筆 **SH-W104**（research R2） |

`SkillFormatRules.Validate(path, skillDirectory, document, fileSystem, mode = FileSystem)`。`SyntaxOnly` 時 `fileSystem` 可為 null，`skillDirectory` 不使用。

### `PathContainment`（新增，由 F01 私有方法提升）

`static bool IsUnder(string path, string root)`：`/` 與 `\` 視為相同；Windows／macOS 不分大小寫，Linux 分大小寫。F01 腳本檢查與網頁目錄排除逃逸的 SKILL.md 共用。

### `SkillDisplayInfo`（新增，只供顯示）

| 欄位 | 型別 | 來源與規則 |
| --- | --- | --- |
| `Name` | `string?` | 頂層 `name` 是純量時取原文，否則 null |
| `NameLine` | `int?` | `name` 值的行號（SH-W105 使用） |
| `Version` | `string?` | 同上規則，取 `version` |
| `Description` | `string?` | 同上規則，取 `description` |
| `Owner` | `string?` | 同上規則，取 `owner` |
| `Targets` | `IReadOnlyList<CliTarget>` | `targets` 清單中合法且不重複的值；沒有就是空清單 |

- 由 `SkillDisplayReader.Read(SkillDocument?)` 產生。文件讀不到（SH-E101–E104）時，全部欄位為 null／空。
- **不影響通過與否**：判斷只看 `SkillFormatRules`（FR-006）。
- 顯示規則（FR-002、Edge Cases）：`Name` 為 null 時標題用相對路徑；其他 null 欄位顯示「—」。

### `CatalogRules`（新增）

`static IReadOnlyDictionary<string, ValidationIssue> FindDuplicateNames(IReadOnlyList<(string RelativePath, SkillDisplayInfo Display)>)`：名稱相同（序數）的每一筆，各產生一筆 SH-W105，欄位 `name`、行號 `NameLine`（沒有時 1），訊息列出其他同名的相對路徑。

### 錯誤碼常數（`ErrorCodes`，新增）

`SH-W104`、`SH-W105`、`SH-E201`–`SH-E204`、`SH-E206`、`SH-E299`（SH-E205 保留未用）。定義見 [contracts/error-codes.md](./contracts/error-codes.md)。

## Application（修改／新增）

### `DocumentReadResult`（修改）

| 欄位 | 型別 | 說明 |
| --- | --- | --- |
| `Document` | `SkillDocument?` | F01 原有 |
| `Issues` | `IReadOnlyList<ValidationIssue>` | F01 原有 |
| `SourceText` | `string?` | **新增**：能以 UTF-8 解碼時的原文（已去掉 BOM）；0 byte 時為 `""`；不是 UTF-8 或無法讀取時為 null |
| `SourceStatus` | `SourceStatus` | **新增**：`Ok`、`Empty`（0 byte）、`NotUtf8`、`Unreadable` |

### `ISkillDocumentReader`（修改）

新增 `DocumentReadResult Read(byte[] content)`。`ReadAsync` 改成「讀位元組 → `Read`」，F01 行為不變。

### `SkillValidator`（新增，由 F01 `ValidateSkillsUseCase` 抽出）

`Task<(SkillValidationResult Result, DocumentReadResult Read)> ValidateAsync(SkillSource source, CancellationToken)`。F01 `ValidateSkillsUseCase` 改用它（輸出不變）。

### `Catalog` / `CatalogEntry`（新增）

| 實體 | 欄位 | 說明 |
| --- | --- | --- |
| `Catalog` | `SkillsRoot` | Skill 資料夾的完整路徑 |
| | `SkillsRootExists` | 資料夾是否存在（Edge Cases） |
| | `Entries` | 依 `RelativePath` 序數排序（FR-002） |
| `CatalogEntry` | `RelativePath` | **唯一識別碼**：SKILL.md 相對於 Skill 資料夾的路徑，分隔符號 `/`（research R4） |
| | `Display` | `SkillDisplayInfo` |
| | `Result` | F01 驗證結果，**已加上** SH-W105 |
| | `HasDuplicateName` | 結果中有 SH-W105 時為 true（API `hasDuplicateName`，前端顯示「名稱重複」標籤） |

### `BrowseCatalogUseCase`（新增）

1. Skill 資料夾不存在 → `SkillsRootExists=false`、空清單。
2. 以 F01 `ISkillLocator` 掃描；回報 SH-E106（沒有 SKILL.md）時視為空清單。
3. 排除 SKILL.md 解析後不在 Skill 資料夾內者（research R4）。
4. 每筆用 `SkillValidator`（`FileSystem` 模式）驗證，產生 `SkillDisplayInfo`。
5. 套用 `CatalogRules.FindDuplicateNames`，把 SH-W105 加進對應結果。

### `GetSkillDetailUseCase`（新增）

輸入相對路徑字串 → 執行 `BrowseCatalogUseCase` → 以序數比較找相同 `RelativePath` → 找不到回傳 null（API 轉成 404 SH-E201）。找到時回傳 `SkillDetail`：

| 欄位 | 說明 |
| --- | --- |
| `Entry` | 目錄中的那一筆 |
| `Body` | `Document.Body`（YAML 合法時），否則 null |
| `SourceText` | 原文（`SourceStatus=Ok` 時） |
| `SourceStatus` | 決定內容區顯示「檔案無法以 UTF-8 顯示」或「檔案是空的」（Edge Cases） |

### `ValidateContentUseCase`（新增）

輸入 `byte[]` 與顯示用檔名：

1. 長度 > 1,048,576 → `ContentRejected(SH-E202)`。
2. 沒有 UTF-16／UTF-32 BOM 且含 `0x00` → `ContentRejected(SH-E203)`（research R7）。
3. `reader.Read(bytes)`；有 `Document` 時以 `SyntaxOnly` 模式套用 `SkillFormatRules`。
4. 回傳 `OnlineValidation { Result, Content = SourceText }`。

上傳副檔名（`.md`）在 Web 層檢查，因為那是 HTTP 上傳的屬性。

## 前端狀態（TypeScript）

型別與 API 回應一一對應，定義在 [contracts/web-api.md](./contracts/web-api.md)。頁面狀態：

| 頁面 | 狀態 |
| --- | --- |
| 目錄 | `loading` → `ready`（清單）／`empty`（資料夾內沒有 Skill）／`rootMissing`／`noMatch`（篩選後 0 筆）／`connectionError` |
| 詳細 | `loading` → `ready`／`notFound`／`connectionError` |
| 線上驗證 | `idle`（按鈕停用：空內容）→ `validating` → `result`／`rejected`（SH-E202、E203 或前端檢查）／`requestFailed`（保留內容、恢復按鈕） |

篩選條件（FR-003）：`keyword`（不分大小寫，比對 name、description、relativePath）、`cli`（`all`／`claude`／`codex`／`antigravity`，單選）、`status`（`all`／`passed`／`failed`），三者取交集。
