# Implementation Plan: 統一 Skill 格式與格式驗證

**Branch**: `001-skill-format`（實際在 `developer` 分支作業） | **Date**: 2026-12-03 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/001-skill-format/spec.md`

## Summary

F01 定義唯一的 Skill 來源格式（`SKILL.md` = YAML 描述資訊 + Markdown 指令內容），並提供本機與 CI 共用的格式驗證指令 `skillhub validate`。

技術方案：.NET 8 主控台程式，依 Clean Architecture 分成 Domain／Application／Infrastructure／Cli 四個專案。格式規則只寫在 Domain 的 `SkillFormatRules`，是本機與 CI 唯一的規則來源。YamlDotNet 負責解析並保留行號。驗證一次跑完所有規則，回報每筆錯誤的錯誤碼（`SH-E1xx`）、欄位、行號、原因、建議。輸出分成人看的文字和 JSON（`--ci`），通過、失敗、參數錯誤各有不同的結束碼。研究與決策見 [research.md](./research.md)。

## Technical Context

**Language/Version**: C# 12 / .NET 8 LTS（`global.json` 鎖定 SDK 8.0.400，`rollForward: latestFeature`）

**Primary Dependencies**: YamlDotNet（YAML 解析、保留行號）；Serilog（只在 Cli，以自訂 `StderrSink` 輸出到 stderr）；System.Text.Json（內建）。版本與授權見 research R12。

**Storage**: N/A（只讀取檔案，不寫入任何檔案）

**Testing**: xUnit 2.9 + 內建 `Assert`；coverlet.collector 收集覆蓋率。`tests/unit`（純邏輯）、`tests/integration`（真實檔案系統與 CLI 程序）。

**Target Platform**: Windows 11 開發機、GitHub Actions `ubuntu-latest`（003 接入），跨平台主控台程式

**Project Type**: CLI（單一 `validate` 子指令）+ 可重用的類別庫（F02、F04 之後會共用 Domain）

**Performance Goals**: 單一 Skill 驗證含程式啟動 < 1 秒（SC-005）

**Constraints**: 不執行任何腳本（FR-005）；stdout 只放結果，日誌走 stderr；日誌不得輸出 Skill 指令內容；只讀檔案，不寫檔；不需要網路。

**Scale/Scope**: 單一 repo 內數十到數百份 Skill；每份 `SKILL.md` 一般小於 50 KB。

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| 條文 | 要求 | 本計畫的做法 | Phase 0 前 | Phase 1 後 |
| --- | --- | --- | --- | --- |
| I 規格驅動 | spec.md 完成、無 `[NEEDS CLARIFICATION]`；技術細節寫在 plan/data-model/contracts | spec 狀態 Clarified、QA DoR PASS（26/26）；spec.md 中沒有 `[NEEDS CLARIFICATION]`。技術選型、錯誤碼、CLI 參數、JSON 格式都放在本目錄的 plan/research/data-model/contracts | ✅ | ✅ |
| II 檔案權責 | 只改 Developer 的檔案 | 本次只新增 `plan.md`、`research.md`、`data-model.md`、`contracts/`、`quickstart.md`、`tasks.md`。實作時只碰 `src/`、`tests/unit/`、`tests/integration/`，以及根目錄建置檔與 `examples/`（CODEOWNERS 預設 `@team-dev`）。格式說明是否放進 `docs/` 交由 PM（見下方「需他人處理」） | ✅ | ✅ |
| III 測試先行 | tasks.md 每個 User Story 的測試任務排在實作任務之前（xUnit）；未執行過的測試不得寫通過 | tasks.md 每個 Phase 都先列測試任務、再列實作任務；本次不實作，不宣稱任何測試通過 | ✅ | ✅ |
| IV 架構與程式規範 | .NET 8 LTS；Clean Architecture 依賴向內；I/O 用 async/await；DateTimeOffset；`SH-Exxx` 錯誤碼定義於 contracts；Serilog；新套件確認存在、維護、授權 | Cli → Application → Domain，Infrastructure 實作 Application 介面（見下方結構，並有架構測試鎖定相依方向）。讀檔用 `File.ReadAllBytesAsync`，資料夾掃描包在 async 介面中，禁止 `.Result`／`.Wait()`。F01 不處理時間，不需要 DateTimeOffset。錯誤碼見 [contracts/error-codes.md](./contracts/error-codes.md)。Serilog 只在 Cli，走 stderr。套件已查證（research R12），不用商業授權的 FluentAssertions | ✅ | ✅ |
| V 簡單優先 | 只做 spec 範圍；超出 MVP 的抽象或專案數要在 Complexity Tracking 說明 | 只有一個子指令；不引入 System.CommandLine、不產出 JSON Schema 規則檔、不做 NativeAOT、不做套件發佈。4 個 src 專案已在 Complexity Tracking 說明 | ✅ | ✅ |
| 資安紅線 | 不寫入真實機密；腳本不自動執行 | 範例與測試資料只用假值（`@example-org/...`）；驗證器只讀中繼資料，不讀腳本內容、不啟動程序（有單元測試鎖定）。機密與危險指令掃描屬於 F05 | ✅ | ✅ |
| 品質閘門 #7 | 本地建置 + 單元測試通過 | 由 implement 階段執行，quickstart 第 1 節 | N/A | N/A |

**結果**：Phase 0 前、Phase 1 後都通過，沒有未說明的違反。

## Project Structure

### Documentation (this feature)

```text
specs/001-skill-format/
├── spec.md                 # PM
├── checklists/             # QA
├── plan.md                 # 本文件
├── research.md             # Phase 0
├── data-model.md           # Phase 1
├── quickstart.md           # Phase 1
├── contracts/              # Phase 1
│   ├── skill-format.md                # 作者用格式說明（FR-010）
│   ├── cli-validate.md                # CLI 參數、路徑規則、文字與 JSON 輸出
│   ├── error-codes.md                 # SH-E1xx / SH-W1xx 與結束碼
│   └── validation-result.schema.json  # JSON 輸出的結構
└── tasks.md                # Phase 2（speckit-tasks）
```

### Source Code (repository root)

```text
global.json                      # 鎖定 .NET SDK 8.0.4xx
Directory.Build.props            # net8.0、Nullable、TreatWarningsAsErrors、ImplicitUsings
Directory.Packages.props         # 集中管理 NuGet 版本
SkillHub.sln

src/
├── SkillHub.Domain/             # 無外部相依
│   ├── Model/                   # SkillDocument、FieldNode、SkillMetadata、CliTarget、
│   │                            # ValidationIssue、SkillValidationResult、Severity
│   ├── Rules/
│   │   ├── SkillFormatRules.cs  # ★ 唯一的格式規則（FR-008）
│   │   ├── FieldPatterns.cs     # name / semver / owner / min_cli 的 Regex
│   │   ├── ScriptPathRules.cs   # 腳本路徑的語法檢查（絕對、..、空字串）
│   │   └── BodyRules.cs         # 指令內容是否空白（SH-E105），讀檔與欄位規則兩階段共用
│   ├── Abstractions/
│   │   └── ISkillFileSystem.cs  # 存在、是否資料夾、解析真實路徑（實作時從 Application 移到 Domain：SkillFormatRules 需要它，而 Domain 不能參考 Application）
│   └── ErrorCodes.cs            # SH-E1xx / SH-W1xx 常數與預設訊息
├── SkillHub.Application/        # → Domain
│   ├── Ports/
│   │   ├── ISkillDocumentReader.cs  # 讀檔 + 切割 + 解析 → SkillDocument 或檔案層級錯誤
│   │   └── ISkillLocator.cs         # 檔案／資料夾 → SkillSource 清單
│   ├── ValidateSkillsUseCase.cs     # 一般模式與 CI 模式共用的唯一入口
│   └── ValidationReport.cs
├── SkillHub.Infrastructure/     # → Application、Domain；YamlDotNet
│   ├── FileSkillDocumentReader.cs   # 編碼判定（R4）
│   ├── FrontmatterSplitter.cs       # R3
│   ├── YamlFieldTreeReader.cs       # YamlDotNet → FieldNode（含 R15 前處理）
│   ├── PhysicalSkillFileSystem.cs   # 符號連結解析（R5）
│   └── FileSystemSkillLocator.cs    # 資料夾掃描規則
└── SkillHub.Cli/                # → Application、Infrastructure；Serilog；AssemblyName=skillhub
    ├── Program.cs               # 組裝相依、對應結束碼
    ├── CommandLineParser.cs     # validate / --format / --ci / --verbose（R7）
    ├── TextReportWriter.cs
    ├── JsonReportWriter.cs
    └── ExitCodes.cs

tests/
├── unit/SkillHub.UnitTests/     # Domain 規則、Application 流程（假的 ports）、CLI 解析與輸出、架構相依測試
└── integration/SkillHub.IntegrationTests/
    ├── Fixtures/
    │   ├── seed/                # pr-check、gherkin-to-tests、log-redact 格式樣本（SC-001）
    │   ├── valid/               # US1 情境 2、3 等合法變化
    │   └── invalid/             # 每一類 Edge Case 一個資料夾（Developer 自測用）
    ├── CliProcessTests.cs       # 真實啟動 skillhub，驗證結束碼與 stdout/stderr
    ├── FileSystemTests.cs       # 編碼、符號連結、資料夾掃描
    ├── ModeConsistencyTests.cs  # SC-003
    └── PerformanceTests.cs      # SC-005

examples/skill-format/full-example/   # FR-010 完整範例（含 min_cli、scripts）
├── SKILL.md
└── scripts/check.ps1
```

**Structure Decision**: 依 Constitution IV 採四層 Clean Architecture。測試只有兩個專案，對應 Constitution II 中 Developer 負責的 `tests/unit/` 與 `tests/integration/`。QA 的錯誤範例集放在 `tests/acceptance/`（QA 負責），會呼叫同一支 CLI。Developer 的 `Fixtures/invalid/` 只用於自測，不取代 QA 的範例集（Constitution III）。

## 設計重點

1. **規則只有一份**：`ValidateSkillsUseCase` 是唯一入口，`--ci` 只影響最後由哪個 writer 輸出。SC-003 由 `ModeConsistencyTests` 自動比對。
2. **一次列出所有錯誤**：只有 `SH-E101`–`SH-E104` 會中止流程（YAML 無法讀取時，若指令內容也空白，一併回報 `SH-E105`）。YAML 合法時一律進入 `SkillFormatRules`，跑完全部欄位規則，並在同一輪檢查 `SH-E105`（data-model「狀態轉換」）。
3. **行號**：YAML 節點行號加上 frontmatter 起始行；缺少必填欄位時指向開頭 `---`；指令內容空白時指向結尾 `---` 的下一行。
4. **腳本不執行**：`ISkillFileSystem` 只有中繼資料方法，連讀內容的方法都沒有，從介面上就杜絕執行或讀取腳本。
5. **結束碼**：0 通過、10 驗證失敗、64 參數錯誤、70 內部錯誤；1–6 保留給 F04（RFC §4.6）。

## 需他人處理（Constitution II：不直接修改）

| 對象 | 事項 |
| --- | --- |
| PM | FR-010 的格式說明目前在 `contracts/skill-format.md`，範例在 `examples/skill-format/`。如果要讓作者從 `docs/` 或 README 找到，請由 PM 加連結。 |
| PM | RFC §4.2 提到 `schema/skill.schema.json`。依 FR-008（規則只維護一處），F01 不產出這個檔案（research R1）。若 RFC 要同步更新，請 PM 處理。 |
| QA | 錯誤碼與觸發條件見 `contracts/error-codes.md`；`description` 長度以 Unicode code point 計算（research R6）；`owner: @alice` 沒加引號會回報 SH-E114 而不是語法錯誤（research R15）。可依此建立 `tests/acceptance/` 的錯誤範例集（SC-002）。 |
| 003 | CI 呼叫方式與結束碼見 `contracts/cli-validate.md` 最後一節。 |

## 預估工時

| 項目 | 人天 |
| --- | --- |
| Setup + Foundational（解決方案、Domain 模型、讀檔與解析） | 1.0 |
| US1（合法格式通過、回報讀到的資訊） | 0.75 |
| US2（全部錯誤碼、邊界規則、符號連結） | 1.0 |
| US3（CI 模式、一致性測試） | 0.5 |
| Polish（範例、效能、quickstart 走一遍、覆蓋率） | 0.5 |
| **合計** | **3.75 人天**（RFC WBS 估 2 人天；差額來自 spec 澄清後增加的邊界規則、符號連結、編碼與 CI 一致性測試） |

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
| --- | --- | --- |
| 4 個 src 專案（Domain、Application、Infrastructure、Cli） | Constitution IV 明定 Clean Architecture 與向內相依；F02 轉換器、F04 安裝器之後會重用 Domain 的 `SkillMetadata` 與規則 | 單一專案分資料夾無法在編譯期擋住反向相依（例如 Domain 直接用 YamlDotNet），也會讓 F02／F04 只能整包引用 CLI |
