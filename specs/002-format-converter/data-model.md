# Data Model: 格式轉換器（002-format-converter）

**Feature**: 002-format-converter | **Owner**: Developer | **Date**: 2026-12-08（Gemini 改為 Antigravity）

本功能沒有資料庫；「資料」是來源檔、記憶體物件與輸出資料夾中的檔案。層：D＝`SkillHub.Domain/Conversion`、A＝`SkillHub.Application/Conversion`、I＝`SkillHub.Infrastructure/Conversion`、C＝`SkillHub.Cli`。

## 1. 輸入

### ConversionRequest（A）— spec Key Entity「轉換請求」

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `SourcePath` | string | 檔案或資料夾；路徑規則同 001 |
| `OutputDirectory` | string | 必填；R9 檢查 |
| `Targets` | `IReadOnlyList<CliTarget>?` | null＝每份 Skill 宣告的全部 CLI；已去除重複並依 claude、codex、antigravity 排序 |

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

### CliTarget（D，001 既有列舉）

`Claude`、`Codex`、`Antigravity`（2026-12-08 由 `Gemini` 改名；YAML 值 `antigravity`，research R13）。

### ITargetRenderer（D）— 每種輸出格式一個實作

```text
Render(SkillSnapshot) → RenderResult
  ClaudeRenderer          → .claude/skills/<name>/…                     （claude）
  AgentSkillRenderer      → .agents/skills/<name>/…                     （codex、antigravity 共用）
  AgentsMdBlockRenderer   → .skillhub/agents-md/<name>.md               （codex）
```

- CLI 與 renderer 的對應：claude＝`ClaudeRenderer`；codex＝`AgentSkillRenderer`＋`AgentsMdBlockRenderer`；antigravity＝`AgentSkillRenderer`。同一次轉換中 `AgentSkillRenderer` 最多執行一次，結果給 codex 與 antigravity 共用（同一個 `OutputFile` 物件，FR-005 逐位元相同）。
- `RenderResult`：`Files`（`OutputFile` 清單）、`Units`（受管理單位，contracts/output-formats.md §1）、`Errors`、`Warnings`（001 `ValidationIssue` 型別，四欄位結構相同）。有錯誤時 `Files` 為空。
- 掃描器（D）：
  - `CliSyntaxRules`：contracts/cli-syntax.md 的資料表（CLI、規則編號、比對方式、拒絕或警告、碼）。
  - `CliSyntaxScanner.Scan(SkillSnapshot, CliTarget) → (Errors, Warnings)`：依規則掃描指令內容與描述資訊最上層的鍵（SH-E212、SH-W210、SH-W211）。只在該 CLI 是本次目標時呼叫。
  - `SkillHubMarkerScanner`（SH-E213）：輸入說明、指令內容與起始行號，回傳命中行號。
- 字串跳脫（D）：`YamlScalar.DoubleQuoted`。
- 大小警告：`AgentsMdBlockRenderer` → SH-W214（> 32768 位元組）；目標含 antigravity 時，`AgentSkillRenderer` 產生的 `SKILL.md` > 24000 位元組 → SH-W215。

### OutputFile（D）— spec Key Entity「轉換輸出」的一個檔案

`RelativePath`（`/` 分隔，相對輸出資料夾）、`Content`（byte[]）。

### ManagedUnit（D）

`RelativePath`、`Kind`（`Directory`／`File`）。成功時整份替換的範圍。

### TargetOutput（A）

`Cli`、`MinCli`（string?）、`Files`（序數排序）。codex 與 antigravity 的 `Files` 可以包含同一批 `.agents/skills/<name>/…` 路徑。

## 3. 結果

### SkillConversionResult（A）— spec Key Entity「轉換結果」的一列

| 欄位 | 型別 | 規則 |
| --- | --- | --- |
| `Path` | string | 來源 `SKILL.md`（SH-E214 時為輸出路徑） |
| `Name`、`Version` | string? | 001 驗證失敗時 null |
| `Targets` | `IReadOnlyList<TargetOutput>` | 本次要轉換的 CLI。未通過目標檢查（001 驗證失敗、SH-E214、SH-E210）→ 空清單；通過目標檢查但之後失敗（SH-E211、SH-E212、SH-E213、SH-E215、SH-E216）→ 列出本次每個 CLI（含 `MinCli`），各自 `Files` 為空；成功 → 寫入的檔案 |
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
- `units`、`files` 由 use case 先合併、去除重複（codex 與 antigravity 共用的單位只出現一次）再傳入；writer 不需要知道 CLI。

### OutputPathGuard（I）

`Check(sourcePath, outputDirectory) → ValidationIssue?`（SH-E214）。用 001 `ISkillFileSystem.TryResolveRealPath`。

## 5. 狀態（輸出資料夾中一份 Skill 一個 CLI）

```text
(不存在) ──轉換成功──▶ 存在（本次內容）
存在（舊）──轉換成功──▶ 存在（本次內容，舊單位整份替換）
任何狀態 ──轉換失敗──▶ 不變（SC-003）
```
