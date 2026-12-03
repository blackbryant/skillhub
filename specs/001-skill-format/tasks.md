---

description: "Task list for 001-skill-format（統一 Skill 格式與格式驗證）"
---

# Tasks: 統一 Skill 格式與格式驗證

**Input**: Design documents from `/specs/001-skill-format/`

**Prerequisites**: plan.md、spec.md、research.md、data-model.md、contracts/、quickstart.md

**Tests**: Constitution III 要求測試先行（xUnit）。每個 Phase 的測試任務都排在實作任務之前；測試寫完後要先執行、確認**失敗**，再開始實作。

**Organization**: 依 User Story 分組，每個 Story 都能獨立實作與測試。

## Format: `[ID] [P?] [Story] Description`

- **[P]**: 可平行執行（不同檔案、不依賴未完成的任務）
- **[Story]**: 所屬 User Story（US1、US2、US3）
- 路徑都相對於 repo 根目錄

## Path Conventions

- 產品程式碼：`src/SkillHub.{Domain,Application,Infrastructure,Cli}/`
- 單元測試：`tests/unit/SkillHub.UnitTests/`（以下簡稱 `UT/`）
- 整合測試：`tests/integration/SkillHub.IntegrationTests/`（以下簡稱 `IT/`）
- 所有測試資料只能用假值，例如 `@example-org/dev-team-a`（資安紅線）

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: 建立解決方案與建置設定

- [X] T001 在 repo 根目錄建立 `global.json`，SDK `8.0.400`、`rollForward: latestFeature`（research R13）
- [X] T002 [P] 建立 `Directory.Build.props`（`TargetFramework=net8.0`、`Nullable=enable`、`ImplicitUsings=enable`、`TreatWarningsAsErrors=true`、`LangVersion=12`），以及 `Directory.Packages.props`，集中列出 research R12 的套件版本：YamlDotNet 18.1.0、Serilog 4.4.1、Serilog.Sinks.Console 6.1.1、xunit 2.9.3、xunit.runner.visualstudio 4.0.1、Microsoft.NET.Test.Sdk 18.12.0、coverlet.collector 10.1.1
- [X] T003 建立 `SkillHub.sln` 與 6 個專案，設定專案參考：`src/SkillHub.Domain`（無參考）、`src/SkillHub.Application`（→ Domain）、`src/SkillHub.Infrastructure`（→ Application、Domain；YamlDotNet）、`src/SkillHub.Cli`（→ Application、Infrastructure；Serilog；`AssemblyName=skillhub`、`OutputType=Exe`）、`tests/unit/SkillHub.UnitTests`（→ 4 個 src 專案）、`tests/integration/SkillHub.IntegrationTests`（→ Cli；Fixtures 設為 `CopyToOutputDirectory=PreserveNewest`）。執行 `dotnet restore` 與 `dotnet build`，確認全部套件都能在 net8.0 上還原；若有版本不支援 net8.0，改用支援的最新版本並回寫 `specs/001-skill-format/research.md` R12 表格

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: 所有 User Story 都會用到的模型、連接埠、解析器與 CLI 骨架

**⚠️ CRITICAL**: 這個 Phase 完成前，不能開始任何 User Story

### Tests for Foundational ⚠️ 先寫、先確認失敗

- [X] T004 [P] 撰寫架構相依測試 `UT/Architecture/LayerDependencyTests.cs`：用 `Assembly.GetReferencedAssemblies()` 斷言 Domain 不參考 Application／Infrastructure／Cli／YamlDotNet／Serilog；Application 不參考 Infrastructure／Cli／YamlDotNet；Infrastructure 不參考 Cli（Constitution IV）
- [X] T005 [P] 撰寫 `UT/Infrastructure/FrontmatterSplitterTests.cs`：第 1 行 `---`、結尾 `---` 的切割；LF 與 CRLF 行號相同；`FrontmatterStartLine=1`、`BodyStartLine=結尾行+1`；行尾空白的 `--- ` 視為分隔線（research R3）
- [X] T006 [P] 撰寫 `UT/Infrastructure/YamlFieldTreeReaderTests.cs`：scalar、flow sequence `[claude, codex]`、flow mapping `{ claude: "2.0" }`、block sequence 都能轉成 `FieldNode`；`Line` 為**檔案行號**（YAML 行號＋frontmatter 起始行）；mapping 保留原始鍵順序
- [X] T007 [P] 撰寫 `UT/Cli/CommandLineParserTests.cs`：`validate <path>`、`--format text|json`、`--ci`（覆蓋 `--format text`）、`--verbose`、`--help`、`--version`；沒有路徑、多個路徑、不認識的選項、`--format xml` 都回傳 `SH-E190`（contracts/cli-validate.md）

### Implementation for Foundational

- [X] T008 [P] 在 `src/SkillHub.Domain/Model/` 建立 `CliTarget`（Claude、Codex、Gemini；文字值固定小寫 `claude`、`codex`、`gemini`，區分大小寫）、`Severity`、`FieldNode`／`FieldEntry`／`FieldKind`、`SkillDocument`、`SkillMetadata`、`ValidationIssue`、`SkillValidationResult`（欄位依 data-model.md；`ValidationIssue.Suggestion` 不可為空字串；`SkillValidationResult.Passed == (Errors.Count == 0)`）
- [X] T009 [P] 在 `src/SkillHub.Domain/ErrorCodes.cs` 定義 contracts/error-codes.md 的全部代碼常數（SH-E101–E106、E110–E120、E190、E199、SH-W101–W103），以及檔案層級欄位標示常數 `（檔案）`、`（描述資訊）`、`（指令內容）`
- [X] T010 [P] 在 `src/SkillHub.Application/Ports/` 建立 `ISkillDocumentReader`（`Task<DocumentReadResult> ReadAsync(SkillSource, CancellationToken)`；YAML 合法時一定回傳 `SkillDocument`，即使指令內容空白；只有 `SH-E101`–`SH-E104` 時回傳 `ValidationIssue` 清單，`SH-E104` 時若指令內容空白再加上 `SH-E105`）、`ISkillFileSystem`（實作時改放 `src/SkillHub.Domain/Abstractions/`，因為 Domain 的 `SkillFormatRules` 要用它；**只有**中繼資料方法：`FileExists`、`DirectoryExists`、`TryResolveRealPath`；不得有讀取內容或執行的方法，research R5）、`ISkillLocator`（`Task<IReadOnlyList<SkillSource>> LocateAsync(string path, CancellationToken)`），以及 `SkillSource`
- [X] T011 實作 `src/SkillHub.Infrastructure/FrontmatterSplitter.cs`，讓 T005 通過（先處理正常切割；錯誤情況在 US2 的 T038 加上）
- [X] T012 實作 `src/SkillHub.Infrastructure/YamlFieldTreeReader.cs`（YamlDotNet `RepresentationModel` → `FieldNode`），讓 T006 通過
- [X] T013 實作 `src/SkillHub.Infrastructure/FileSkillDocumentReader.cs` 的正常路徑：`File.ReadAllBytesAsync` → 去除 UTF-8 BOM → 解碼 → `FrontmatterSplitter` → `YamlFieldTreeReader`（編碼與檔案錯誤在 US2 的 T039 加上）
- [X] T014 實作 `src/SkillHub.Cli/CommandLineParser.cs` 與 `src/SkillHub.Cli/ExitCodes.cs`（0、10、64、70），讓 T007 通過
- [X] T015 實作 `src/SkillHub.Cli/Program.cs` 骨架：建立 Serilog logger 輸出到 **stderr**（預設 Warning，`--verbose` 改 Debug），參數錯誤時在 stderr 輸出 `SH-E190` 與用法並回傳 64，未處理的例外回傳 70 並輸出 `SH-E199`（不輸出 Skill 內容）；讓 T004 通過

**Checkpoint**: 建置成功、T004–T007 全部通過，可以開始 User Story

---

## Phase 3: User Story 1 - 作者寫出一份符合格式的 Skill (Priority: P1) 🎯 MVP

**Goal**: 符合格式的 Skill 驗證通過，並列出讀到的名稱、版本、負責人、支援的 CLI、腳本

**Independent Test**: 驗證 `IT/Fixtures/seed/` 的 3 份種子樣本（PR 自檢、Gherkin 轉測試、Log 去識別化）都通過，且每份必填資訊都正確讀出（SC-001）

### Tests for User Story 1 ⚠️ 先寫、先確認失敗

- [X] T016 [P] [US1] 建立種子樣本 `IT/Fixtures/seed/pr-check/SKILL.md`（含 `scripts: [scripts/check.ps1]` 與該檔案）、`IT/Fixtures/seed/gherkin-to-tests/SKILL.md`、`IT/Fixtures/seed/log-redact/SKILL.md`；三份的 `owner` 都用 `@example-org/...` 假值，指令內容只放格式測試用的簡短文字
- [X] T017 [P] [US1] 建立合法變化樣本 `IT/Fixtures/valid/claude-gemini-only/SKILL.md`（`targets: [claude, gemini]`，US1 情境 2）與 `IT/Fixtures/valid/with-scripts/SKILL.md` + `scripts/a.ps1`、`scripts/sub/b.sh`（US1 情境 3）
- [X] T018 [P] [US1] 撰寫 `UT/Domain/SkillFormatRulesValidTests.cs`：齊全的必填欄位產生 `SkillMetadata`，且 `Name`、`Version`、`Description`、`Owner`、`Targets`、`MinCli`、`Scripts` 都正確；只宣告 claude、gemini 時 `Targets` 只有這兩個；空的 `scripts: []` 視為沒有腳本且通過；接受 `1.3.0-beta.1` 與 `1.2.0+build.1`
- [X] T019 [P] [US1] 撰寫 `UT/Application/ValidateSkillsUseCaseTests.cs`：用假的 `ISkillLocator`／`ISkillDocumentReader`／`ISkillFileSystem`，驗證多份 Skill 時每份各一筆結果、`Results` 依 `Path` 序數排序、全部通過時 `ValidationReport.Passed=true`
- [X] T020 [P] [US1] 撰寫 `UT/Cli/TextReportWriterPassTests.cs`：通過時輸出 `PASS  <path>`、`name=… version=… owner=… targets=…`、`scripts:` 清單，以及摘要行「驗證 N 份 Skill：…」（contracts/cli-validate.md 文字輸出）
- [X] T021 [US1] 撰寫 `IT/CliProcessTests.cs` 的 US1 案例：以子程序執行 `skillhub validate Fixtures/seed`，斷言 3 份都 `PASS`、結束碼 0；分別驗證 `Fixtures/valid/claude-gemini-only` 與 `Fixtures/valid/with-scripts`，斷言支援清單和腳本清單正確

### Implementation for User Story 1

- [X] T022 [P] [US1] 在 `src/SkillHub.Domain/Rules/FieldPatterns.cs` 實作 Regex（research R6）：name `^[a-z0-9]+(-[a-z0-9]+)*$` 且長度 1–64；version 使用 semver.org 官方 SemVer 2.0.0 regex；owner `^@[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$`；min_cli `^(0|[1-9]\d*)\.(0|[1-9]\d*)(\.(0|[1-9]\d*))?$`；全部使用 `RegexOptions.CultureInvariant`，並設定逾時
- [X] T023 [US1] 在 `src/SkillHub.Domain/Rules/SkillFormatRules.cs` 實作 `Validate(SkillDocument, SkillSource, ISkillFileSystem)` 的正常路徑：讀出 7 個欄位、套用 T022 的格式、`targets` 轉成 `CliTarget`、`scripts` 將 `\` 正規化為 `/`，全部合法時回傳含 `SkillMetadata` 的通過結果；讓 T018 通過
- [X] T024 [P] [US1] 實作 `src/SkillHub.Infrastructure/PhysicalSkillFileSystem.cs` 的 `FileExists`、`DirectoryExists`（只呼叫中繼資料 API；符號連結解析在 US2 的 T043 加上）
- [X] T025 [P] [US1] 實作 `src/SkillHub.Infrastructure/FileSystemSkillLocator.cs`：路徑是檔案就回傳一筆；是資料夾就遞迴找檔名剛好是 `SKILL.md` 的檔案（序數比較），略過 `.git`、`bin`、`obj`、`node_modules`，不跟隨資料夾符號連結（contracts/cli-validate.md 路徑規則 1–2）
- [X] T026 [US1] 實作 `src/SkillHub.Application/ValidateSkillsUseCase.cs` 與 `ValidationReport.cs`：locate → read → rules → 彙整，`Results` 依 `Path` 序數排序；讓 T019 通過
- [X] T027 [US1] 實作 `src/SkillHub.Cli/TextReportWriter.cs` 的通過輸出與摘要行，以及顯示路徑規則（相對於工作目錄、分隔符號 `/`；不在工作目錄下時輸出完整路徑）；讓 T020 通過
- [X] T028 [US1] 在 `src/SkillHub.Cli/Program.cs` 組裝 Infrastructure 實作與 `ValidateSkillsUseCase`，`validate` 依 `ValidationReport.Passed` 回傳 0 或 10；讓 T021 通過

**Checkpoint**: US1 可以單獨展示：種子樣本全部通過（SC-001）

---

## Phase 4: User Story 2 - 格式錯誤時得到明確、可直接修正的回饋 (Priority: P1)

**Goal**: 一次列出所有錯誤與警告，每筆都有錯誤碼、欄位、行號、原因、建議

**Independent Test**: 驗證 `IT/Fixtures/invalid/` 的每一個錯誤範例，確認每個錯誤都被找到，且都有欄位與行號；`three-errors` 範例一次列出 3 筆

### Tests for User Story 2 ⚠️ 先寫、先確認失敗

- [ ] T029 [P] [US2] 撰寫 `UT/Domain/SkillFormatRulesRequiredAndTypeTests.cs`：缺少 `name`／`version`／`description`／`owner`／`targets` 或值為 null → `SH-E110`，欄位為該鍵、行號為開頭 `---` 的行號；`targets: claude`（純量）、`scripts: x`、`min_cli: [a]`、`name: [a]` → `SH-E120`；巢狀元素不是純量也回報 `SH-E120` 並帶元素路徑：`targets: [{claude: true}]` → 欄位 `targets[0]`、`scripts: [[a]]` → `scripts[0]`、`min_cli: { claude: ["2.0"] }` → `min_cli.claude`
- [ ] T030 [P] [US2] 撰寫 `UT/Domain/SkillFormatRulesFieldTests.cs`，逐條覆蓋 spec Edge Cases：
  - name「只能用小寫英數和連字號，長度 1 到 64 個字元，不能以連字號開頭或結尾，也不能有連續的連字號」→ `Foo`、`foo bar`、`foo_bar`、65 字元、`-foo`、`foo-`、`foo--bar` 都是 `SH-E111`
  - version「遵循語意化版本 2.0.0，可以有預發布標記和建置資訊，但不能有 `v` 前綴，也不能有前導零」→ `1.2`、`v1.2.0`、`01.2.0` 是 `SH-E112`，且建議含「主版號.次版號.修訂號」
  - description「1 到 200 個字元，以 Unicode 字元數計算；不能只有空白，也不能有換行」→ 只有空白、含 `\n`、201 個中文字是 `SH-E113`；200 個單一 code point 的 emoji（例如 `😀` U+1F600，UTF-16 中是 surrogate pair）通過、201 個失敗（以 code point 計，不使用 ZWJ 組合 emoji）
  - owner「GitHub 團隊（格式為 `@<組織>/<團隊>`），不接受個人帳號」→ `@alice` 是 `SH-E114`，訊息說明不接受個人帳號、建議含 `@<組織>/<團隊>`
  - targets「至少一個，可用的值是 claude、codex、gemini」→ `[]` 與 `[copilot]` 是 `SH-E115`，建議列出 claude、codex、gemini；`[claude, claude]` 是警告 `SH-W102` 且結果去除重複
  - min_cli「以 CLI 為鍵，只能使用『支援的 AI CLI』中已宣告的值。版本格式是『主版號.次版號』，或『主版號.次版號.修訂號』」→ 未宣告的鍵是 `SH-E116`；`2`、`""`、`v2.0` 是 `SH-E117`
  - 未知鍵 `tags` 是警告 `SH-W101`，結果仍為通過
- [ ] T031 [P] [US2] 撰寫 `UT/Domain/ScriptPathRulesTests.cs`：空字串、`/abs.ps1`、`C:\x.ps1`、`\\server\share\x.ps1`、`../x.ps1`、`a/../../x.ps1` 是 `SH-E118`；`scripts\a.ps1` 與 `scripts/a.ps1` 視為相同，重複時是警告 `SH-W103`；斷言去除重複後的清單為 `["scripts/a.ps1"]`，並保留第一次出現的順序
- [ ] T032 [P] [US2] 撰寫 `UT/Domain/SkillFormatRulesAggregationTests.cs`：同時有 3 個錯誤時一次回報 3 筆（US2 情境 4）；YAML 合法、缺少 `owner` 且指令內容空白 → 同時回報 `SH-E110` 與 `SH-E105`（QA analyze F2）；錯誤與警告各自依「行號 → 欄位（序數） → 錯誤碼」排序；每筆 `Message`、`Suggestion` 都不是空字串
- [ ] T033 [P] [US2] 撰寫 `UT/Infrastructure/DocumentErrorTests.cs`：第 1 行不是 `---` 或沒有結尾 `---` → `SH-E103`、`（檔案）`、第 1 行；YAML 語法錯誤與重複鍵 → `SH-E104`、`（描述資訊）`、第一個無法讀取的行；YAML 錯誤且指令內容空白 → 同時回報 `SH-E104` 與 `SH-E105`；YAML 合法但指令內容空白 → reader 仍回傳 `SkillDocument`（不在讀檔階段中止）；頂層 `owner: @alice` 沒加引號 → 不是 `SH-E104`，而是讀成字串 `@alice`，行號不變；`owner: @org/team # 註解` 與行尾空白 → 值為 `@org/team`，註解與空白不包進值內（research R15）
- [ ] T034 [P] [US2] 撰寫 `UT/Architecture/NoScriptExecutionTests.cs`：用反射斷言 `ISkillFileSystem` 沒有任何回傳 `Stream`、`string` 內容或 `Process` 的方法；Domain、Application、Infrastructure 組件不參考 `System.Diagnostics.Process`（FR-005「格式驗證 MUST NOT 執行腳本」）
- [ ] T035 [P] [US2] 建立 `IT/Fixtures/invalid/` 錯誤範例，每一類一個資料夾：`missing-owner`、`personal-owner`、`bad-version`、`bad-name`、`unknown-target`、`three-errors`、`no-frontmatter`、`unclosed-frontmatter`、`broken-yaml`、`empty-body`、`empty-targets`、`min-cli-undeclared`、`script-outside`、`script-missing`、`script-is-directory`、`script-absolute`；編碼範例（UTF-16、Big5 位元組、UTF-8 BOM、0 byte）在測試中以程式產生，不放進 repo
- [ ] T036 [US2] 撰寫 `IT/FileSystemTests.cs`：路徑不存在、0 byte 空檔 → `SH-E101`、`（檔案）`、行號 0；UTF-16 BOM 與 Big5 位元組 → `SH-E102`、行號 1；UTF-8 BOM → 通過；資料夾內沒有 `SKILL.md` → `SH-E106`；腳本經符號連結指到 Skill 資料夾外 → `SH-E118`（沒有建立符號連結的權限時 Skip 並寫明原因）；腳本指向資料夾 → `SH-E119`；逐一驗證 T035 的每個範例，斷言錯誤碼、欄位、行號
- [ ] T037 [P] [US2] 撰寫 `UT/Cli/TextReportWriterFailTests.cs`：失敗時輸出 `FAIL  <path>`、每筆 `ERROR <code> <field> (第 N 行): <原因>` 與 `→ <建議>`，警告用 `WARN`；行號 0 時不顯示「第 0 行」

### Implementation for User Story 2

- [ ] T038 [US2] 在 `src/SkillHub.Infrastructure/FrontmatterSplitter.cs` 與 `YamlFieldTreeReader.cs` 加上 `SH-E103`、`SH-E104`（含重複鍵；此時若指令內容空白，用 Domain 的 `BodyRules` 一併回報 `SH-E105`），以及頂層 `<key>: @...` 自動加單引號的前處理（research R15：先去掉行尾空白與以空白開頭的 `#` 註解，再加引號；同一行修改、行號不變）；讓 T033 通過
- [ ] T039 [US2] 在 `src/SkillHub.Infrastructure/FileSkillDocumentReader.cs` 加上 `SH-E101`（不存在、無法讀取、0 byte，行號 0）與 `SH-E102`（UTF-16/UTF-32 BOM、`UTF8Encoding(false, throwOnInvalidBytes: true)` 解碼失敗，行號 1）；UTF-8 BOM 照常處理（research R4）
- [ ] T040 [US2] 在 `src/SkillHub.Domain/Rules/SkillFormatRules.cs` 加上必填（`SH-E110`）與型別（`SH-E120`）檢查；讓 T029 通過
- [ ] T041 [US2] 在 `src/SkillHub.Domain/Rules/SkillFormatRules.cs` 加上 `SH-E111`–`SH-E117`、`SH-W101`、`SH-W102` 的檢查與 contracts/error-codes.md 的訊息、建議；`@<帳號>` 沒有 `/` 時使用個人帳號專屬訊息；讓 T030 通過
- [ ] T042 [P] [US2] 在 `src/SkillHub.Domain/Rules/ScriptPathRules.cs` 實作路徑語法檢查（空字串、絕對路徑、`..`、`\` 正規化、重複偵測）；讓 T031 通過
- [ ] T043 [US2] 在 `src/SkillHub.Infrastructure/PhysicalSkillFileSystem.cs` 實作 `TryResolveRealPath`：`Path.GetFullPath` 後逐段用 `FileSystemInfo.ResolveLinkTarget(returnFinalTarget: true)` 解析；Windows／macOS 不分大小寫比較，Linux 分大小寫（research R5）
- [ ] T044 [US2] 在 `src/SkillHub.Domain/Rules/SkillFormatRules.cs` 串接 `ScriptPathRules` 與 `ISkillFileSystem`，產生 `SH-E118`（解析後在 Skill 資料夾外）、`SH-E119`（不存在或是資料夾）、`SH-W103`；在同一輪用 `BodyRules` 檢查指令內容空白（`SH-E105`、`（指令內容）`、結尾 `---` 的下一行），並將所有欄位規則改為「全部跑完、最後排序」；`Scripts` 去除重複後保留第一次出現的順序；讓 T032、T034 通過
- [ ] T045 [US2] 在 `src/SkillHub.Infrastructure/FileSystemSkillLocator.cs` 與 `ValidateSkillsUseCase.cs` 處理路徑不存在（`SH-E101`）和資料夾內沒有 `SKILL.md`（`SH-E106`）；讓 T036 通過
- [ ] T046 [US2] 在 `src/SkillHub.Cli/TextReportWriter.cs` 加上失敗、錯誤、警告的輸出格式；讓 T037 通過

**Checkpoint**: US1、US2 都能獨立運作；`invalid/three-errors` 一次列出 3 筆錯誤

---

## Phase 5: User Story 3 - 送審時用同一套規則自動把關 (Priority: P2)

**Goal**: 提供 CI 呼叫模式（`--ci`，JSON 輸出），結果與一般模式完全一致

**Independent Test**: 同一組範例分別以 `--format json` 與 `--ci` 驗證，兩份輸出除了 `mode` 以外完全相同（SC-003）

### Tests for User Story 3 ⚠️ 先寫、先確認失敗

- [ ] T047 [P] [US3] 撰寫 `UT/Cli/JsonReportWriterTests.cs`：輸出符合 contracts/validation-result.schema.json 的欄位（`schemaVersion: "1.0"`、`tool`、`mode`、`passed`、`summary`、`results[].path/passed/skill/errors/warnings`、issue 的 6 個欄位）；camelCase；`skill.targets` 為小寫、`skill.scripts` 用 `/`；UTF-8 無 BOM、結尾一個換行；中文不跳脫成 `\uXXXX`；省略 `min_cli` 與 `scripts` 時輸出 `"minCli": {}` 與 `"scripts": []`（不可省略或輸出 null）；重複的 `targets`、`scripts` 在 JSON 中已去除重複
- [ ] T048 [P] [US3] 撰寫 `IT/ModeConsistencyTests.cs`：對整個 `Fixtures/`（含 seed、valid、invalid）分別執行 `--format json` 與 `--ci`，斷言移除 `mode` 後逐位元組相同、結束碼相同；另外比對 text 模式每筆錯誤的「代碼、欄位、行號」與 JSON 相同（SC-003、research R8）
- [ ] T049 [US3] 在 `IT/CliProcessTests.cs` 加上 US3 案例：`--ci` 時 stdout 只有一份可解析的 JSON、沒有 ANSI 色碼；`--verbose --ci` 的日誌只出現在 stderr；有錯誤時結束碼 10；`validate`（沒有路徑）時 stderr 有 `SH-E190`、stdout 空白、結束碼 64

### Implementation for User Story 3

- [ ] T050 [US3] 實作 `src/SkillHub.Cli/JsonReportWriter.cs`（System.Text.Json、camelCase、`JavaScriptEncoder.UnsafeRelaxedJsonEscaping` 以保留中文、`tool.version` 取組件版本）；讓 T047 通過
- [ ] T051 [US3] 在 `src/SkillHub.Cli/Program.cs` 依 `--ci`／`--format` 選擇 writer，`mode` 設為 `ci` 或 `normal`；只有在 stdout 是終端機、沒有設定 `NO_COLOR`、且不是 `--ci` 時才輸出色彩；讓 T048、T049 通過

**Checkpoint**: 三個 User Story 都能獨立運作

---

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: 範例、效能、文件與最終驗證

- [ ] T052 [P] 撰寫 `IT/ExampleTests.cs`：驗證 `examples/skill-format/full-example` 通過，且 `min_cli`、`scripts` 都有讀到（FR-010）
- [ ] T053 [P] 撰寫 `IT/PerformanceTests.cs`：以子程序驗證單一 Skill，含程式啟動總耗時 < 1 秒（SC-005；先暖機一次，取 3 次中位數）
- [ ] T054 建立 `examples/skill-format/full-example/SKILL.md`（內容與 contracts/skill-format.md 第 4 節一致，含全部選填欄位）與 `examples/skill-format/full-example/scripts/check.ps1`（只放 `Write-Output` 的假內容）；讓 T052 通過
- [ ] T055 檢查 `src/SkillHub.Cli/Program.cs` 的日誌只記錄路徑、錯誤碼與耗時，不記錄 Skill 指令內容或腳本內容（research R11），並在 `UT/Cli/LoggingTests.cs` 加上斷言
- [ ] T056 執行 `dotnet test SkillHub.sln -c Release --collect:"XPlat Code Coverage"`，確認全部通過；記錄 Domain 與 Application 的行覆蓋率（目標 ≥ 90%）
- [ ] T057 依 `specs/001-skill-format/quickstart.md` 第 1–7 節逐一執行，確認結果與「預期」相符；若有出入，修正程式或回報規格問題，不直接改 spec.md

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**：沒有相依，立即開始
- **Foundational (Phase 2)**：依賴 Setup，**阻擋所有 User Story**
- **US1 (Phase 3)**：依賴 Foundational
- **US2 (Phase 4)**：依賴 Foundational；會在 US1 建立的 `SkillFormatRules.cs`、`PhysicalSkillFileSystem.cs`、`TextReportWriter.cs` 上擴充，所以實作任務排在 US1 之後
- **US3 (Phase 5)**：依賴 Foundational 與 US1 的 `ValidateSkillsUseCase`；`ModeConsistencyTests` 要有 US2 的錯誤範例才能完整比對
- **Polish (Phase 6)**：依賴所有 User Story

### User Story Dependencies

- **US1 (P1)**：Foundational 完成後即可開始，不依賴其他 Story
- **US2 (P1)**：測試任務（T029–T037）可在 Foundational 後與 US1 平行撰寫；實作任務（T038–T046）接在 T023、T024、T027 之後，因為同檔案
- **US3 (P2)**：T047 可與 US1 平行撰寫；T048–T051 接在 US1、US2 之後

### Within Each User Story

- 測試先寫，執行並確認**失敗**，再實作（Constitution III）
- 模型 → 規則 → Use Case → CLI 輸出
- 同一檔案的任務依編號順序執行（`SkillFormatRules.cs`：T023 → T040 → T041 → T044）

### Parallel Opportunities

- Setup：T002 可與 T001 平行
- Foundational：T004–T007 測試平行；T008–T010 模型與連接埠平行
- US1：T016–T020 測試與樣本平行；T022、T024、T025 平行
- US2：T029–T035、T037 測試平行；T042 可與 T040、T041 平行
- Polish：T052、T053 平行

---

## Parallel Example: User Story 1

```bash
# 同時撰寫 US1 的測試與樣本：
Task: "T016 建立 IT/Fixtures/seed/ 三份種子樣本"
Task: "T017 建立 IT/Fixtures/valid/ 合法變化樣本"
Task: "T018 撰寫 UT/Domain/SkillFormatRulesValidTests.cs"
Task: "T019 撰寫 UT/Application/ValidateSkillsUseCaseTests.cs"
Task: "T020 撰寫 UT/Cli/TextReportWriterPassTests.cs"

# 同時實作 US1 中不同檔案的元件：
Task: "T022 src/SkillHub.Domain/Rules/FieldPatterns.cs"
Task: "T024 src/SkillHub.Infrastructure/PhysicalSkillFileSystem.cs"
Task: "T025 src/SkillHub.Infrastructure/FileSystemSkillLocator.cs"
```

## Parallel Example: User Story 2

```bash
Task: "T029 UT/Domain/SkillFormatRulesRequiredAndTypeTests.cs"
Task: "T030 UT/Domain/SkillFormatRulesFieldTests.cs"
Task: "T031 UT/Domain/ScriptPathRulesTests.cs"
Task: "T033 UT/Infrastructure/DocumentErrorTests.cs"
Task: "T034 UT/Architecture/NoScriptExecutionTests.cs"
Task: "T035 IT/Fixtures/invalid/ 錯誤範例"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. 完成 Phase 1 Setup（T001–T003）
2. 完成 Phase 2 Foundational（T004–T015）
3. 完成 Phase 3 US1（T016–T028）
4. **停下來驗證**：種子樣本全部通過（SC-001），quickstart 第 2 節
5. 開小顆粒 PR 送人工逐行審查（Constitution 第 7 步閘門）

### Incremental Delivery

1. Setup + Foundational → 基礎就緒（約 1.0 人天）
2. US1 → 合法 Skill 通過並回報資訊（約 0.75 人天）→ PR
3. US2 → 全部錯誤碼與邊界規則（約 1.0 人天）→ PR
4. US3 → CI 模式與一致性（約 0.5 人天）→ PR
5. Polish → 範例、效能、quickstart 全跑（約 0.5 人天）→ PR

合計約 **3.75 人天**（1 名 Developer）。

---

## Notes

- [P] = 不同檔案、沒有未完成的相依
- [Story] 對應 spec.md 的 User Story，方便追溯
- 未實際執行過的測試，不得在任何報告寫「通過」（Constitution III）
- 每完成一個任務或一組邏輯任務就 commit
- 需求有疑問時回報 PM 修改 spec.md，不在程式中「順便」加需求（Constitution I）
