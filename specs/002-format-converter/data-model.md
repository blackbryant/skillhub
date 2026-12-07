# Data Model: 格式轉換器（002-format-converter）

**Feature**: 002-format-converter | **Owner**: Developer | **Date**: 2026-12-07

本功能沒有資料庫；「資料」是來源檔、記憶體物件與輸出資料夾中的檔案。層：D＝`SkillHub.Domain/Conversion`、A＝`SkillHub.Application/Conversion`、I＝`SkillHub.Infrastructure/Conversion`、C＝`SkillHub.Cli`。

## 1. 輸入

### ConversionRequest（A）— spec Key Entity「轉換請求」

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `SourcePath` | string | 檔案或資料夾；路徑規則同 001 |
| `OutputDirectory` | string | 必填；R9 檢查 |
| `Targets` | `IReadOnlyList<CliTarget>?` | null＝每份 Skill 宣告的全部 CLI；已去除重複並依 claude、codex、gemini 排序 |

### SkillSnapshot（D）

001 驗證通過後組成，轉換只看這個物件（Domain 不讀檔）：

| 欄位 | 型別 | 來源 |
| --- | --- | --- |
| `Metadata` | `SkillMetadata`（001） | `SkillValidationResult.Skill` |
| `SourceText` | string | 001 `DocumentReadResult.SourceText`（已去 BOM），再經 `TextNormalizer` 轉 LF |
| `Document` | `SkillDocument`（001） | 行號、指令內容（`Body`、`BodyStartLine`）、`targets`／`name`／`scripts` 的行號 |
| `Scripts` | `IReadOnlyList<ScriptFile>` | 依 001 `scripts` 去除重複（`\`、`/` 相同）後讀入 |

### ScriptFile（D）

`RelativePath`（`/` 分隔，相對 Skill 資料夾）、`Content`（byte[]，原樣）、`DeclaredLine`（`scripts[i]` 的行號）。

## 2. 轉換

### TextNormalizer（D）

`Normalize(string) → string`：去 BOM、`\r\n`／`\r` → `\n`。純函式。

### ITargetRenderer（D）— 每個 CLI 一個實作

```text
Render(SkillSnapshot) → RenderResult
  ClaudeRenderer   → .claude/skills/<name>/…
  CodexRenderer    → .agents/skills/<name>/…、.skillhub/agents-md/<name>.md
  GeminiRenderer   → .gemini/commands/<name>.toml、.gemini/skillhub/<name>/…
```

- `RenderResult`：`Files`（`OutputFile` 清單）、`Units`（受管理單位，contracts/output-formats.md §1）、`Errors`、`Warnings`（001 `ValidationIssue` 型別，四欄位結構相同）。有錯誤時 `Files` 為空。
- 掃描器（D）：`GeminiSyntaxScanner`（SH-E212、SH-W211、SH-W212）、`SkillHubMarkerScanner`（SH-E213）——輸入指令內容與起始行號，回傳命中行號。
- 字串跳脫（D）：`YamlScalar.DoubleQuoted`、`TomlString.Basic`、`TomlString.MultilineBasic`。

### OutputFile（D）— spec Key Entity「轉換輸出」的一個檔案

`RelativePath`（`/` 分隔，相對輸出資料夾）、`Content`（byte[]）。

### ManagedUnit（D）

`RelativePath`、`Kind`（`Directory`／`File`）。成功時整份替換的範圍。

### TargetOutput（A）

`Cli`、`MinCli`（string?）、`Files`（序數排序）。

## 3. 結果

### SkillConversionResult（A）— spec Key Entity「轉換結果」的一列

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Path` | string | 來源 `SKILL.md`（SH-E214 時為輸出路徑） |
| `Name`、`Version` | string? | 001 驗證失敗時 null |
| `Targets` | `IReadOnlyList<TargetOutput>` | 本次要轉換的 CLI；失敗時 `Files` 為空 |
| `Errors`、`Warnings` | `IReadOnlyList<ValidationIssue>` | 001 的與 002 的一起；排序沿用 001 `ValidationIssue.Sort`（行號 → 欄位 → 碼） |
| `Passed` | bool | 沒有錯誤 |

### ConversionReport（A）

`OutputDirectory`、`Results`（依 `Path` 序數排序）、`Passed`（全部成功）、`Summary`（total、passed、failed、errors、warnings）。

### InMemoryConversion（A，給 003）

`ConvertInMemory(SkillSource, targets)` → `SkillConversionResult` ＋ 每個 CLI 的 `OutputFile` 清單（不寫磁碟、不做 R9 檢查與同名檢查——003 的 gate 已有 SH-E308）。

## 4. 寫入（I）

### IConversionOutputWriter（A port）／AtomicOutputWriter（I）

```text
WriteAsync(outputDirectory, IReadOnlyList<ManagedUnit> units, IReadOnlyList<OutputFile> files) → WriteOutcome (Written | Failed(原因))
```

- 步驟見 research R8。透過 `IOutputFileSystem`（I 內部介面）存取磁碟，測試注入失敗。

### OutputPathGuard（I）

`Check(sourcePath, outputDirectory) → ValidationIssue?`（SH-E214）。用 001 `ISkillFileSystem.TryResolveRealPath`。

## 5. 狀態（輸出資料夾中一份 Skill 一個 CLI）

```text
(不存在) ──轉換成功──▶ 存在（本次內容）
存在（舊）──轉換成功──▶ 存在（本次內容，舊單位整份替換）
任何狀態 ──轉換失敗──▶ 不變（SC-003）
```
