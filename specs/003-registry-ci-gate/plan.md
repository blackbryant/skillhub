# Implementation Plan: Skill Registry 與 CI 品質閘門

**Branch**: `003-registry-ci-gate`（實作在 `developer` 分支） | **Date**: 2026-12-04 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `specs/003-registry-ci-gate/spec.md` @ `efddac8`（Status: Clarified；QA DoR READY，`checklists/quality.md` 26/26 @ `a00e049`）

## Summary

新增一個 CI 專用的主控台工具 `skillhub-registry`（`src/SkillHub.Registry.Cli`），規則放在既有的 Domain／Application，HTTP 介接放在 Infrastructure（research R1）。工具提供四個指令：

- `gate`：PR 品質閘門。對 PR 中每個受影響的 Skill 做編碼、格式（直接呼叫 001 `ValidateSkillsUseCase`）、核准團隊、名稱唯一、危險指令＋例外清單、套件授權、機密（讀 gitleaks 報告）、刪除已發佈來源等檢查，輸出 JSON、Markdown 摘要與 PR 行內標註。
- `coverage`：合併 Cobertura 與 TRX，檢查 Domain／Application 行覆蓋率 ≥ 80%、略過數 0。
- `publish`：tag 觸發發佈。draft Release 當暫存區，全部上傳並驗證 sha256 後才公開並更新 index.json；失敗就清除或補償（research R4）。
- `index`：從公開 Release 的 `release-record.json` 與 `registry/deprecations.json` 整份重新產生 index.json（stale、下架）。

GitHub Actions 提供四個 workflow（`ci`、`registry-gate`、`registry-publish`、`registry-index`），分支與 tag 保護以 Ruleset JSON 保存（[contracts/ci-workflows.md](./contracts/ci-workflows.md)）。

**分兩階段交付**（spec Assumptions）：

- **Phase A**＝US1（PR 閘門）＋US4（程式碼 CI）。只依賴 001，現在就可以做。
- **Phase B**＝US2（發佈）＋US3（index.json）。套件內容來自 002 轉換器；002 實作完成前，可以先用假轉換器完成並測試其餘部分，只有「接上 002」的任務等 002（research R15）。

## Technical Context

**Language/Version**: C# 12 / .NET 8 LTS（沿用 `global.json`、`Directory.Build.props`）；GitHub Actions YAML
**Primary Dependencies**: 既有 Domain／Application／Infrastructure、YamlDotNet、Serilog（沿用）；BCL 的 `HttpClient`、`System.Text.Json`、`System.IO.Compression`、`TimeProvider`。**不新增 NuGet／npm 套件**（research R17）。外部工具：gitleaks 8.30.1 執行檔（MIT，由 workflow 下載並驗證 checksums，research R5）
**Storage**: 無資料庫。Registry 資料＝repo 檔案（`skills/`、`registry/`）＋GitHub Release（套件、`release-record.json`、`registry-index` 的 `index.json`）
**Testing**: xUnit 單元測試（`tests/unit/SkillHub.UnitTests`，擴充）；新整合測試專案 `tests/integration/SkillHub.Registry.IntegrationTests`（暫存 git repo、假 HTTP handler、`FileReleaseStore`／`FileIndexStore`、子程序執行 `skillhub-registry`）；既有 F01／006 測試與 QA `tests/acceptance` 作回歸。5 個 .NET 測試專案全部在 `SkillHub.sln` 中，CI 以 `dotnet test SkillHub.sln` 一次執行
**Target Platform**: GitHub Actions `ubuntu-latest`、`windows-latest`；本機 Windows／Linux 演練
**Project Type**: CLI 工具（CI 專用）＋ CI 設定
**Performance Goals**: 10 個 Skill 以內的 PR，CI 檢查 ≤ 10 分鐘（SC-002，實機）；tag 到 index.json 可讀 ≤ 15 分鐘（SC-003，實機）。本機 `gate` 對 10 個 Skill（不含網路查詢）≤ 5 秒
**Constraints**: 不執行 Skill 腳本；結果與日誌不得出現機密原文；外部服務失敗不可預設通過（FR-010）；套件位元組跨 OS 完全相同（FR-013）；index.json 同日重產逐位元組相同（FR-017）；寫入 index.json 依序執行（FR-020）
**Scale/Scope**: Registry 數十到數百個 Skill；4 個指令、4 個 workflow、2 份 Ruleset、約 30 個錯誤／警告碼

### FR-022 覆蓋率的量測方式（spec 要求寫在 plan）

- 工具：coverlet.collector（已在 `Directory.Packages.props`）＋ `skillhub-registry coverage`（research R13）。
- 範圍：`SkillHub.Domain` 與 `SkillHub.Application` 兩個組件，各自計算**行覆蓋率**，各自 ≥ 80%。
- 合併：所有 .NET 測試專案（單元、F01 整合、Web 整合、Registry 整合、QA 驗收）的 Cobertura 以「組件＋原始檔＋行號」取聯集。
- 兩個 OS 各自計算、各自要求達標。
- 排除：無（不使用 `[ExcludeFromCodeCoverage]` 規避門檻；確有需要時須在 PR 中說明並經 Code Review）。

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| 條文 | 要求 | 本計畫的做法 | Phase 0 前 | Phase 1 後 |
| --- | --- | --- | --- | --- |
| I 規格驅動 | spec 完成、無 `[NEEDS CLARIFICATION]`；技術細節寫在 plan/contracts | spec 為 Clarified，QA DoR READY 26/26；spec.md 中 0 個 `NEEDS CLARIFICATION`。危險指令清單、核准授權清單、錯誤碼、index 結構都依 spec 指示寫在 contracts | ✅ | ✅ |
| II 檔案權責 | 只改 Developer 的檔案 | 本次只新增 plan/research/data-model/contracts/quickstart/tasks。實作碰 `src/`、`tests/unit/`、`tests/integration/`、`SkillHub.sln`、`.github/`、`registry/`、`.gitleaks.toml`。**例外**：`CODEOWNERS` 是三方共同治理檔、`docs/` 屬 PM——FR-024 發佈指南與 CODEOWNERS 修改在 tasks 中標為「需 PM（與三方）核准」，見 Complexity Tracking | ✅ | ✅ |
| III 測試先行 | 每個 User Story 的測試任務排在實作之前；沒跑過的不寫通過 | tasks.md 每個 Phase 先列測試再列實作。GitHub 實機項目在任何報告中標示「未測」直到實際執行。本次不實作，不宣稱任何測試通過 | ✅ | ✅ |
| IV 架構與程式規範 | .NET 8；依賴向內；async I/O；`SH-Exxx`；Serilog；套件查證 | `Registry.Cli → Application → Domain`，Infrastructure 實作 port。啟動外部程序（git）只在 Registry.Cli，架構測試新增限制（research R2）。HTTP、檔案 I/O 全部 async。錯誤碼 `SH-E3xx`／`SH-W3xx` 見 [contracts/error-codes.md](./contracts/error-codes.md)。時間用 `DateTimeOffset`＋`TimeProvider`。不新增套件；外部工具 gitleaks 已查證（research R5） | ✅ | ✅ |
| V 簡單優先 | 只做 spec 範圍；新增專案要說明 | 不做網頁顯示 index、安裝、簽章、統計、PR 留言機器人。不引入 Octokit、JSON Schema 函式庫、ReportGenerator。新增 1 個主控台專案＋1 個整合測試專案，見 Complexity Tracking | ✅ | ✅ |
| 資安紅線 | 不寫真實機密；腳本不執行；CI 含 gitleaks 與危險指令掃描 | `ci.yml` 的 `secrets` job 對所有 PR／push 執行 gitleaks 並列為必要檢查；`registry-gate`、`registry-publish` 另以 gitleaks 掃描 `skills/` 併入檢查結果；危險指令掃描在 `gate`（research R5）。測試樣本的機密一律假值（`.gitleaks.toml` 以路徑 allowlist 只放行 `tests/**/Fixtures/secrets/`，需安全負責人核准）；gitleaks 報告只取位置與規則；Token 只從環境變數讀、不輸出；workflow 不用 `pull_request_target`、不把不可信文字放進 `${{ }}`；action 以 SHA 釘選 | ✅ | ✅ |
| 品質閘門（合併至 main MUST 通過 CI） | 建置、單元測試、覆蓋率、安全掃描、回歸 | 本功能就是這道閘門的實作（US4），必要檢查名稱見 contracts/ci-workflows.md §5 | ✅ | ✅ |
| 回滾方案 | 發版須可回滾、狀態異動可逆或有補償 | 發佈失敗刪除 draft；公開後 index 失敗改回 draft（補償）；index.json 一律由來源資料重建，可隨時以 `index` 指令重產；下架不刪套件 | ✅ | ✅ |

**結果**：Phase 0 前、Phase 1 後都通過，沒有未說明的違反。

## Project Structure

### Documentation (this feature)

```text
specs/003-registry-ci-gate/
├── spec.md                       # PM（不改）
├── checklists/                   # QA（不改）
├── plan.md                       # 本檔
├── research.md                   # R1–R19
├── data-model.md
├── quickstart.md                 # §1–§8 本機；§9 GitHub 實機
├── contracts/
│   ├── registry-cli.md           # gate / publish / index / coverage
│   ├── error-codes.md            # SH-E301–E314、SH-W301–W305、SH-E320–E329、結束碼
│   ├── gate-report.schema.json
│   ├── dangerous-commands.md     # 初始清單與比對規則
│   ├── registry-files.md         # 例外清單、核准清單、套件格式、下架紀錄、release-record
│   ├── index.md                  # index.json 欄位與取值（含只有預發布版的情況）
│   ├── index.schema.json
│   └── ci-workflows.md           # 4 個 workflow、Ruleset、CODEOWNERS
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── SkillHub.Domain/                         # 擴充
│   ├── ErrorCodes.cs                        # + SH-E3xx / SH-W3xx
│   ├── Rules/FieldPatterns.cs               # + TryParseSemVer（共用同一個 regex）
│   └── Registry/
│       ├── SemVersion.cs、SkillTag.cs
│       ├── GateIssue.cs、GateCheck.cs
│       ├── TextEncodingRules.cs             # FR-008
│       ├── DangerousCommandPolicy.cs、DangerousCommandScanner.cs
│       ├── ExceptionList.cs、ExceptionMatcher.cs
│       ├── Dependencies/ (NpmManifestParser、NpmLockParser、NuGetProjectParser、PackagesConfigParser、NuGetLockParser、ExactVersionRules)
│       ├── LicenseExpression.cs             # SPDX AND/OR/WITH
│       ├── OwnerTeamRules.cs、NameUniquenessRules.cs
│       ├── ReleaseRecord.cs、DeterministicZip.cs              # Phase B
│       ├── Deprecation.cs、DeprecationLedger.cs               # Phase B
│       └── Index/ (RegistryIndex、IndexBuilder、IndexInvariants、IndexSerializer)   # Phase B
├── SkillHub.Application/                    # 擴充
│   └── Registry/
│       ├── Ports/ (IGitRepository、IPackageRegistry、IRepoFiles、IReleaseStore、IIndexStore、ISkillConverter)
│       ├── RegistryPolicyLoader.cs
│       ├── ChangedSkillResolver.cs
│       ├── GateUseCase.cs、GateReport.cs、Checks/*.cs（每個檢查一個類別）
│       ├── Coverage/ (CoverageAggregator、CoverageVerdict)
│       ├── PublishUseCase.cs                # Phase B
│       └── IndexUpdateUseCase.cs            # Phase B
├── SkillHub.Infrastructure/                 # 擴充
│   └── Registry/
│       ├── NpmRegistryClient.cs、NuGetRegistryClient.cs、RetryingHttp.cs
│       ├── GitleaksReportReader.cs
│       ├── PhysicalRepoFiles.cs
│       ├── CoberturaReader.cs、TrxReader.cs
│       ├── GitHubReleaseStore.cs、GitHubIndexStore.cs        # Phase B
│       ├── FileReleaseStore.cs、FileIndexStore.cs            # Phase B（演練／測試）
│       └── ConverterAdapter.cs                               # Phase B，接 002
└── SkillHub.Registry.Cli/                   # 新增（組件 skillhub-registry）
    ├── Program.cs、RegistryCliApp.cs、RegistryCommandLine.cs、RegistryExitCodes.cs
    ├── Output/ (GateTextWriter、GateJsonWriter、GateMarkdownWriter、GitHubAnnotationWriter)
    └── Adapters/GitCli.cs                   # 唯一啟動外部程序的地方（只啟動 git）

tests/
├── unit/SkillHub.UnitTests/                 # 擴充：Domain/Registry、Application/Registry、Infrastructure/Registry、Architecture、Workflows
└── integration/SkillHub.Registry.IntegrationTests/   # 新增
    ├── Support/ (TempGitRepo、FakePackageRegistryHandler、RegistryCliRunner、FixedTimeProvider)
    ├── Fixtures/ (gate 樣本：SC-001 每類一份；secrets/ 假值樣本)
    ├── GateSampleSetTests.cs、GateFormatParityTests.cs、GateOutputTests.cs
    ├── CoverageCommandTests.cs
    ├── PublishScenarioTests.cs、DeterministicPackageTests.cs   # Phase B
    └── IndexScenarioTests.cs、ConcurrentIndexWriteTests.cs     # Phase B

.github/
├── workflows/ci.yml、registry-gate.yml                     # Phase A
├── workflows/registry-publish.yml、registry-index.yml      # Phase B
└── rulesets/main.json、skill-tags.json
registry/policy/dangerous-commands.json、approved-licenses.json、approved-teams.txt
.gitleaks.toml
docs/registry/publishing-guide.md            # FR-024（docs/ 屬 PM：Developer 起草、PM 核准）
CODEOWNERS                                   # 修改（三方共同治理）
```

**Structure Decision**: 延續 F01／006 的 Clean Architecture。規則（純函式）放 Domain，流程放 Application，外部介接放 Infrastructure，`skillhub-registry` 與 `skillhub`、`SkillHub.Web` 一樣是最外層組合根。Phase B 的類別先列在結構中，讓 Phase A 的設計不必在 Phase B 重構（例如 `GateUseCase` 一開始就支援 publish 的「整份檢查」模式）。

## 對既有程式的修改與回歸保護

| 修改 | 理由 | 回歸保護 |
| --- | --- | --- |
| `ErrorCodes` 新增 003 碼 | FR-009 | 既有碼不動；單元測試檢查所有碼唯一 |
| `FieldPatterns` 新增 `TryParseSemVer`（共用既有 regex） | 版本排序與 tag 解析不另寫規則 | F01 版本相關單元測試、QA 驗收測試不改且必須通過 |
| `LayerDependencyTests`、`NoScriptExecutionTests` 擴充 | Registry.Cli 也是外層；只有它能啟動 `git` | 既有斷言保留 |
| `CODEOWNERS` 改 GitHub 語法並新增安全負責人 | FR-001、FR-005a | 三方核准（共同治理） |
| `SkillHub.sln` 加入 3 個專案：`SkillHub.Registry.Cli`、`SkillHub.Registry.IntegrationTests`，以及**既有但未在 sln 中的** QA `tests/acceptance/SkillHub.AcceptanceTests` | `ci.yml` 用 `dotnet test SkillHub.sln` 執行全部測試；驗收專案不在 sln 中就會被靜默漏跑（FR-022、FR-023、QA analyze F1）。只改 sln 的專案清單，不改驗收專案內容（QA 權責） | `dotnet build SkillHub.sln` 0 警告；`WorkflowContractTests` 檢查 sln 包含全部 5 個測試專案 |

001 的 `ValidateSkillsUseCase` 與 `skillhub validate` 輸出完全不變；`GateFormatParityTests` 檢查 gate 的 `format` 結果與 `skillhub validate --ci` 的 (code, field, line) 完全相同（FR-002）。

## QA 非阻塞提醒的處理（`.herdr-line/qa/1204-003-recheck.md`）

| # | 提醒 | 處理 |
| --- | --- | --- |
| 1 | FR-012 重跑檢查要包含 FR-007a | [registry-cli.md](./contracts/registry-cli.md) `publish` 步驟 5 明列「檢查 1–7（FR-002～FR-008，含 FR-007a）」；`PublishUseCase` 直接重用 `GateUseCase` 的整份檢查模式，不另列清單；quickstart §5 有「owner 不在核准團隊 → SH-E325＋SH-E309」情境，tasks Phase B 有對應測試任務 |
| 2 | 只有預發布版時 Skill 層級欄位取值 | [index.md](./contracts/index.md)「代表版本」：最高未下架正式版 → 最高未下架預發布版 → 最高版本；`IndexBuilderTests` 有「只有 `0.1.0-beta.1`」案例 |
| 3 | FR-020 並發寫入本機驗證 | research R6 三層保護；`ConcurrentIndexWriteTests` 涵蓋雙 tag、發佈＋stale、發佈＋下架、10 個並行、排隊逾時、樂觀鎖衝突（quickstart §7） |

## 待決事項與決議

2026-12-04 PM 回覆（第 1–4 項）：

| # | 事項 | 狀態 |
| --- | --- | --- |
| 1 | **Immutable releases**（research R3） | **已決議：不啟用。** 照本計畫以工具檢查（SH-E324）＋`skill-tags` Ruleset 防止覆蓋；index.json 維持放在固定的 `registry-index` Release |
| 2 | **核准授權清單**是否加入 ISC、0BSD（research R9） | **已決議：2026-12-07 使用者核准**，ISC、0BSD 正式列入 `approved-licenses.json`（PM 記錄於 `docs/roadmap.md` @ `267a055`；不涉及 FR-006 變更） |
| 3 | **真實 GitHub repo 與團隊帳號** | **待使用者提供。** 在那之前用 `@example-org/...` 佔位，GitHub 實機驗收標示「未測」 |
| 4 | **FR-024 發佈指南**與 **CODEOWNERS** | **已決議：** 發佈指南由 Developer 起草於 `docs/registry/`、PM 審核；CODEOWNERS 修改走三方核准（T054、T094） |
| 5 | **concurrency `queue: max`**（research R6） | 開發時處理（T080）：以官方文件確認語法；若不可用，改為「新排隊者取消舊排隊者」＋工具內樂觀鎖，被取消的動作視為失敗、可重新執行（仍符合 FR-020） |

## Complexity Tracking

| 項目 | 為什麼需要 | 較簡單的方案為何不採用 |
| --- | --- | --- |
| 新增專案 `SkillHub.Registry.Cli` | 發佈需要 GitHub Token 與寫入權限、啟動 git；這些不該出現在發給一般使用者的 `skillhub` | 併入 `skillhub`：一般使用者的工具多出發佈能力與相依（research R1） |
| 新增測試專案 `SkillHub.Registry.IntegrationTests` | 需要暫存 git repo、子程序與假 HTTP，與 F01 整合測試的 fixture 互不相干 | 放進 F01 整合測試專案：F01 的回歸範圍會被 003 的測試稀釋，fixture 目錄混雜 |
| 自寫 Cobertura 合併（`coverage` 指令） | 門檻要跨多個測試專案合併計算 | coverlet.msbuild 門檻只看單一專案；ReportGenerator 多一個要追版本的工具（research R13） |
| `IIndexStore`、`IReleaseStore` 有檔案版與 GitHub 版 | FR-020 與 SC-005 要能在本機自動驗證 | 只寫 GitHub 版：並發與全有全無只能在實機驗證，不符合「本機 100% 通過才能 Go」 |
| 修改 `docs/`（PM）與 `CODEOWNERS`（共同治理） | FR-024、FR-005a 明確要求 | 無替代；tasks 中標示需 PM／三方核准 |
