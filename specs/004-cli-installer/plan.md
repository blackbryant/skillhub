# Implementation Plan: CLI 安裝器（install / update / uninstall / list / search）

**Branch**: `004-cli-installer`（實作在 `developer` 分支） | **Date**: 2026-12-09 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `specs/004-cli-installer/spec.md` @ `25e20d8`（Status: Clarified；QA DoR READY，`checklists/quality.md` 27/27 @ `37c0cc6`，`qa/1208-004-recheck.md`）

## Summary

在既有的 `skillhub`（`src/SkillHub.Cli`）加入 `install`、`update`、`uninstall`、`list`、`search` 五個指令，並把它改成 .NET global tool（research R1）。安裝器只讀 003 發佈的 index.json 與套件，把 002 轉換好的檔案寫進目前 Git repo 根目錄（project 範圍），以 `skillhub.lock.json` 記錄。

技術做法：

- **來源與完整性（F06）**：允許清單只能在組織／使用者層級設定，專案只能選名稱（R4）；HTTP 自行跟隨轉址並逐次檢查主機與 `https`（R5）；官方 Registry 的下載主機已實測鎖定為 `release-assets.githubusercontent.com`（R3）；sha256＋大小＋zip 內容規則（R7）全部通過才寫入。
- **全有或全無**：在 `.git/skillhub/tx-<id>/` 準備與備份，日誌記錄每一步，失敗反向復原；程序中斷後下一個寫入指令自動復原（R8）。寫入鎖用作業系統獨占開檔（R9）。
- **lock 檔**：確定性輸出（固定順序、LF、無絕對路徑），「由 SkillHub 建立」的資料夾與 `AGENTS.md` 記在 lock 檔層級，確保最後一個 Skill 移除後完整清理（R10，QA recheck 提醒 1）。
- **`AGENTS.md` 備援**：只動該 Skill 的標記區塊，保留原檔的換行與 BOM（R11）。
- **版本選擇**：純函式決策表（data-model §4），codex（原生）與 antigravity 以同一組候選版本選擇，保證同版本（R12）。
- **錯誤碼**：`SH-E001`–`SH-E019`、`SH-W001`–`SH-W014`、結束碼 1–9，只定義在 004 自己的 [contracts/error-codes.md](./contracts/error-codes.md)，**不改 003 已凍結的共用編號表**（R14）。

## Technical Context

**Language/Version**: C# 12 / .NET 8 LTS（沿用 `global.json`、`Directory.Build.props`）
**Primary Dependencies**: 既有 Domain／Application／Infrastructure（001 名稱規則、003 `SemVersion`）、Serilog（沿用）；BCL 的 `HttpClient`／`SocketsHttpHandler`、`System.Text.Json`、`System.IO.Compression`、`SHA256`、`TimeProvider`。**不新增 NuGet 套件**（research R2）。外部程序：只在私人 Registry 取憑證時執行 `git credential fill`（R6）
**Storage**: 無資料庫。專案：`skillhub.lock.json`、安裝的檔案、`AGENTS.md`；`.git/skillhub/`（交易與寫入鎖）。使用者層級 `~/.skillhub/`：`config.json`、`cache/`、`audit/`（R13）
**Testing**: xUnit。單元測試擴充 `tests/unit/SkillHub.UnitTests`（`Domain/Installer`、`Application/Installer`、`Infrastructure/Installer`）；新整合測試專案 `tests/integration/SkillHub.Installer.IntegrationTests`（暫存 Git repo、行程內呼叫 `CliApp.RunAsync`、假 `HttpMessageHandler` 扮演 Registry，research R15）；既有 001／002／003／006 測試與 QA `tests/acceptance` 作回歸
**Target Platform**: Windows、Linux、macOS（.NET global tool）；CI 為 003 的 `ubuntu-latest`＋`windows-latest`
**Project Type**: CLI 工具（擴充既有 `skillhub`）
**Performance Goals**: 單一 Skill 安裝到一個 CLI，本機測試 Registry ≤ 5 秒（SC-005，不含 .NET 工具首次啟動）
**Constraints**: 只接受 https 與允許清單；不執行腳本；任何輸出不含 Token（FR-009）；全有或全無（FR-010）；lock 檔跨 OS 逐位元相同（SC-006）；同一專案同時只有一個寫入（FR-012）
**Scale/Scope**: 每個專案數份到數十份 Skill；5 個指令；19 個錯誤碼、14 個警告碼

### 與 002、003 的相依

| 相依 | 用途 | 狀態（2026-12-09） | 影響 |
| --- | --- | --- | --- |
| 002 output-formats（`.claude/skills/<n>/`、`.agents/skills/<n>/`、`.skillhub/agents-md/<n>.md`） | 套件內容範圍、`AGENTS.md` 區塊 | 實作完成於 `developer`（`bb5acf2`），尚未合回 `002-format-converter`／`main` | 004 實作在 `developer` 分支，可直接使用 002 快照當測試資料 |
| 003 index.json 結構（`index.md`、`index.schema.json`） | 讀 index | 契約已凍結 | 004 自寫讀取端（research R16），不等 003 程式 |
| 003 套件格式（registry-files §5） | 讀 zip | 契約已凍結 | 測試以輔助程式依相同規則打包 |
| 003 Phase B（publish、index 實作） | SC-001、SC-007 端到端 | **未開始**（003 T063–T093） | 只有 quickstart §7、§8 與對應任務要等；其餘不受影響 |

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| 條文 | 要求 | 本計畫的做法 | Phase 0 前 | Phase 1 後 |
| --- | --- | --- | --- | --- |
| I 規格驅動 | spec 完成、無 `[NEEDS CLARIFICATION]`；技術細節寫在 plan/contracts | spec 為 Clarified，QA DoR READY 27/27；spec.md 中 0 個 `NEEDS CLARIFICATION`。spec 指定由 Developer 寫在 contracts 的項目（允許清單設定方式、下載主機、重試參數、解壓上限、錯誤碼與結束碼）都已寫入 [config-and-network.md](./contracts/config-and-network.md) 與 [error-codes.md](./contracts/error-codes.md) | ✅ | ✅ |
| II 檔案權責 | 只改 Developer 的檔案 | 本次只新增 plan/research/data-model/contracts/quickstart/tasks；**不改** spec.md、checklists、003 契約。實作只碰 `src/`、`tests/unit/`、`tests/integration/`、`SkillHub.sln`、`README.md` 的安裝器一節 | ✅ | ✅ |
| III 測試先行 | 每個 User Story 的測試排在實作前；沒跑過不寫通過 | tasks.md 每個 Phase 先列測試再列實作。本次只做計畫，不宣稱任何測試通過 | ✅ | ✅ |
| IV 架構與程式規範 | .NET 8；依賴向內；async I/O；`SH-Exxx`；Serilog；套件查證 | `Cli → Application → Domain`，Infrastructure 實作 `IRegistryClient`、`IProjectFileSystem`、`IUserStore` 等 port。HTTP、檔案 I/O 全部 async；時間用 `DateTimeOffset`＋`TimeProvider`。錯誤碼見 contracts。不新增套件（R2）。唯一的外部程序 `git credential fill` 放在組合根 `src/SkillHub.Cli/Adapters/`（`GitCredentialSource.cs`），以架構測試限制位置（R6） | ✅ | ✅ |
| V 簡單優先 | 只做 spec 範圍；新專案要說明 | 不做 user 範圍、doctor、簽章、相依、快取清除、互動式確認、平行下載。新增 1 個整合測試專案，見 Complexity Tracking | ✅ | ✅ |
| 資安紅線 | 驗證 SHA-256 與來源 allowlist；腳本不自動執行；不寫真實機密 | 允許清單不能由專案擴增（R4）；每次轉址都檢查（R5）；sha256、大小、zip 內容、寫入位置都在寫入前檢查（R7）；安裝器沒有任何執行腳本的程式碼路徑（沿用 `NoScriptExecutionTests` 擴充到 Installer）；Token 只在記憶體、只送給設定的認證主機；測試 Token 用不像真 Token 的假值 | ✅ | ✅ |
| 回滾方案 | 狀態異動可逆或有補償 | 交易日誌＋備份，失敗反向復原；中斷後下次自動復原（R8）；`uninstall` 讓專案回到安裝前狀態（SC-003） | ✅ | ✅ |

**結果**：Phase 0 前、Phase 1 後都通過，沒有未說明的違反。

## Project Structure

### Documentation (this feature)

```text
specs/004-cli-installer/
├── spec.md                          # PM（不改）
├── checklists/                      # QA（不改）
├── plan.md                          # 本檔
├── research.md                      # R1–R17
├── data-model.md                    # 實體、版本選擇決策表、狀態、交易
├── quickstart.md                    # §1–§6 本機自動化；§7 等 003 Phase B；§8 實機
├── contracts/
│   ├── cli-installer.md             # 5 個指令的語法、處理順序、輸出
│   ├── error-codes.md               # SH-E001–E019、SH-W001–W014、結束碼 1–9 與多錯誤規則
│   ├── lock-file.md                 # skillhub.lock.json
│   ├── lock-file.schema.json
│   ├── config-and-network.md        # 設定層級、允許清單、官方主機、重試、上限、快取、稽核
│   └── installer-result.schema.json # --format json 的結構
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── SkillHub.Domain/                         # 擴充
│   ├── ErrorCodes.cs                        # + SH-E001–E019、SH-W001–W014
│   └── Installer/
│       ├── CliTarget 相關：InstallMode.cs、ManagedScope.cs（每個 CLI 的允許範圍）
│       ├── Catalog/ (RegistryCatalog、RegistryIndexReader)        # R16
│       ├── VersionSelector.cs                                     # data-model §4
│       ├── PackageEntryRules.cs                                   # R7
│       ├── Lock/ (LockFile、LockFileReader、LockFileWriter)       # contracts/lock-file.md
│       ├── AgentsMdDocument.cs                                    # R11
│       ├── InstallationState.cs                                   # data-model §5
│       └── RegistrySourceRules.cs、AllowlistResolver.cs           # R4
├── SkillHub.Application/                    # 擴充
│   └── Installer/
│       ├── Ports/ (IRegistryClient、IPackageCache、IIndexCache、IProjectFileSystem、IAuditLog、IConfigSource、IWriteLock、IGitHubTokenSource)
│       ├── InstallPlanner.cs                # 算出每個單位的 FileChange
│       ├── TransactionRunner.cs             # 套用、日誌、復原（R8）
│       ├── InstallUseCase.cs、UpdateUseCase.cs、UninstallUseCase.cs
│       ├── ListUseCase.cs、SearchUseCase.cs
│       └── InstallerReport.cs
├── SkillHub.Infrastructure/                 # 擴充
│   └── Installer/
│       ├── RegistryHttpClient.cs            # 逐次轉址檢查、重試（R5）
│       ├── GitHubAssetResolver.cs           # 私人 Registry（R6）；Token 經 IGitHubTokenSource 取得
│       ├── EnvironmentTokenSource.cs        # GH_TOKEN → GITHUB_TOKEN（不啟動程序）
│       ├── RepoLocator.cs                   # 找 repo 根目錄與 git-dir（含 worktree）
│       ├── PhysicalProjectFileSystem.cs、FileWriteLock.cs
│       ├── UserStore.cs（cache、audit）、ConfigFileSource.cs
│       └── ZipPackageReader.cs              # 邊讀邊計數（R7）
└── SkillHub.Cli/                            # 擴充
    ├── SkillHub.Cli.csproj                  # + PackAsTool、ToolCommandName=skillhub
    ├── CommandLineParser.cs                 # + 5 個指令
    ├── ExitCodes.cs                         # + 1–9
    ├── InstallerWriters.cs                  # 文字與 JSON 輸出
    └── Adapters/GitCredentialSource.cs      # `git credential fill`（R6）；整個方案中 skillhub 唯一啟動程序的檔案（QA F1）

tests/
├── unit/SkillHub.UnitTests/                 # 擴充：Domain/Installer、Application/Installer、Infrastructure/Installer、Architecture
└── integration/SkillHub.Installer.IntegrationTests/   # 新增
    ├── Support/ (TempGitRepo、FakeRegistry（HttpMessageHandler）、PackageBuilder（003 確定性 zip 規則）、RepoSnapshot（前後雜湊）、FixedTimeProvider)
    ├── Fixtures/ (index 樣本、損毀樣本、越界套件樣本)
    └── InstallScenarioTests.cs、RejectionScenarioTests.cs、UpdateScenarioTests.cs、UninstallScenarioTests.cs、
        QueryScenarioTests.cs、OfflineAndAuditTests.cs、ConcurrencyTests.cs、InstallPerformanceTests.cs
```

**Structure Decision**: 延續 001／002／003 的 Clean Architecture：規則（純函式）放 Domain，流程與交易放 Application，HTTP、檔案系統、使用者層級儲存放 Infrastructure，`skillhub` 是組合根。安裝器與 002 `convert` 共用 `CliTarget`、名稱規則與輸出慣例，但不共用 002 的 `AtomicOutputWriter`（它整個資料夾替換，會刪掉使用者在 Skill 資料夾中的檔案，research R8）。

## 對既有程式的修改與回歸保護

| 修改 | 理由 | 回歸保護 |
| --- | --- | --- |
| `SkillHub.Cli.csproj` 加 `PackAsTool` | FR-001 global tool | `dotnet pack` 後以 `dotnet tool install --tool-path` 安裝並執行 `skillhub --version`（quickstart §1 的 CI 步驟） |
| `CommandLineParser` 加 5 個指令、`ExitCodes` 加 1–9 | FR-001、FR-018 | 001 `validate`、002 `convert` 的參數與輸出測試不改且必須通過 |
| `ErrorCodes` 加 004 碼 | FR-018 | 既有單元測試「所有碼唯一」擴充到 004 |
| 架構測試（`LayerDependencyTests`、`NoScriptExecutionTests`、`RegistryArchitectureTests`）擴充 | 依賴方向；`src/SkillHub.Cli` 中只有 `Adapters/GitCredentialSource.cs` 能啟動程序，且只能啟動 `git`（`FileName = "git"`、`UseShellExecute = false`）。比照 003 `skillhub-registry` 的 `Adapters/GitCli.cs`：Domain、Application、Infrastructure（`SkillHub.Web` 也參考它）仍完全不參考 `System.Diagnostics.Process`（QA F1） | 既有斷言全部保留、不放寬 |
| `SkillHub.sln` 加入 `SkillHub.Installer.IntegrationTests` | CI 以 `dotnet test SkillHub.sln` 執行 | 003 `WorkflowContractTests` 檢查 sln 包含全部測試專案（需更新期望清單） |

## QA 非阻塞提醒的處理（`qa/1208-004-recheck.md`）

| # | 提醒 | 處理 |
| --- | --- | --- |
| 1 | 多 Skill 共用 `AGENTS.md`／上層資料夾的「由 SkillHub 建立」資訊 | lock 檔層級 `createdDirectories`、`agentsMd.createdBySkillHub`（research R10、[lock-file.md](./contracts/lock-file.md)）；quickstart §4 有「A、B 共用、先移除 A」往返測試 |
| 2 | 專案層級只能選 Registry，不能擴增允許清單 | 專案設定只認 `registry`，其他鍵 SH-W007 忽略；選擇不在允許清單的名稱 → SH-E004（research R4、[config-and-network.md](./contracts/config-and-network.md) §1）；對應 US2-AS7 測試 |
| 3 | `uninstall` 指定未安裝的 Skill 或 CLI | SH-E012（結束碼 7），整個指令不改動任何檔案（[cli-installer.md](./contracts/cli-installer.md) uninstall 步驟 6） |
| 4 | codex＋antigravity 同裝，新版只支援 antigravity | 同時更新兩者時沒有共同支援的版本 → SH-E009；只更新其中一個 → SH-E009（data-model §4 規則 15） |

## QA analyze 修正（`qa/1209-004-analyze.md`，2026-12-09）

| # | 問題 | 處理 |
| --- | --- | --- |
| F1 | `GitCredentialSource` 放在 Infrastructure 會打壞既有架構測試 | 移到 `src/SkillHub.Cli/Adapters/GitCredentialSource.cs`，實作 Application 的 `IGitHubTokenSource`；環境變數來源留在 Infrastructure（不啟動程序）。research R6、T019、T048 |
| F2 | `VersionSelector` 對所有 CLI 取交集，與 FR-010 矛盾 | 以「選版單位」呼叫：獨立單位只看自己的 CLI；只有共用檔案的 codex（原生）＋antigravity 成對取交集，並與已安裝的另一半同版本。data-model §4、research R12、T014 |
| F3 | lock 檔 schema 全層 `additionalProperties: false` 與 `1.x` 向前相容衝突 | schema 只描述 `1.0`（`lockVersion` 固定 `"1.0"`）；`1.x`（x > 0）以「寬鬆讀取」只讀：已知欄位照規則檢查、未知欄位忽略，寫入指令 SH-E015。lock-file.md、T013 |
| F4 | quickstart §7 的 `log-redact` 不支援 codex | 改用 `gherkin-to-tests` 示範備援方式 |
| F5 | `search` 被要求在 Git repo 內且讀 lock 檔 | `search` 不需要 Git repo、不讀 lock 檔；在 repo 內才讀專案設定。cli-installer.md §2 |
| F6 | `--registry` 適用指令自相矛盾 | 只適用 `install`、`search`；其他指令 → SH-E190 |
| F7 | 頂層錯誤、設定無效的行為、稽核 `repo` 可空 | error-codes.md §2、installer-result.schema.json、config-and-network.md §1／§6 補齊 |
| F8 | JSON `mode` 與 001／002 不一致 | 改為 `normal`／`ci` |
| F9 | `objects.githubusercontent.com` | 已決：保留（見待決事項 4） |
| F10 | 4 處細節 | lock 檔範例資料夾、quickstart §1 pack 步驟、T007 `skillhub-allow-gemini` 標記、`install --force` 時 SH-E008 優先於 SH-E010 |

## 待決事項

| # | 事項 | 建議 | 需要誰 |
| --- | --- | --- | --- |
| 1 | **估時**：roadmap F04＋F06 原估 5＋1＝6 人天 | **已決**：使用者 2026-12-09 核准 **11 人天**，roadmap 已更新（`1e2f282`） | — |
| 2 | **003 Phase B 尚未實作** | 004 先完成全部單元與整合測試（不依賴 003 程式），SC-001 端到端與 SC-007 實機排在 003 Phase B 之後 | PM 排序 |
| 3 | **私人 Registry 實機**（research R6） | 與 003 待決事項 3 相同，沒有真實私人 repo 前標示「未測」 | 使用者提供 |
| 4 | **GitHub 下載主機變更**（QA F9） | **已決**：使用者 2026-12-09 決定官方允許清單**保留** `objects.githubusercontent.com`（與實測主機 `release-assets.githubusercontent.com` 並列，research R3、[config-and-network.md](./contracts/config-and-network.md) §2） | — |
| 5 | **002 合回** | 004 實作需要 002 的程式；實作在 `developer` 進行（已含 002）；合回 `main` 的順序 002 → 003 Phase B → 004 | PM |

## Complexity Tracking

| 項目 | 為什麼需要 | 較簡單的方案為何不採用 |
| --- | --- | --- |
| 新增測試專案 `SkillHub.Installer.IntegrationTests` | 需要暫存 Git repo、假 Registry、前後雜湊比對、使用者層級目錄隔離；與 001／002 的檔案轉換整合測試的 fixture 不相干 | 放進 `SkillHub.IntegrationTests`：002 的快照測試與 004 的網路情境混在一起，失敗時難以定位 |
| 交易日誌與中斷復原（R8） | FR-010 要求任一步驟失敗都回到操作前；程序被終止也是一種失敗，否則會留下半套檔案 | 只在例外時復原：Ctrl+C 或斷電會留下半套 |
| 自行跟隨轉址（R5） | FR-007a 要求每一次轉址都檢查 | `AllowAutoRedirect=true`：無法逐次檢查主機 |
| 三層設定（R4） | FR-007：允許清單只能在使用者或組織層級；專案可以選 | 只有使用者層級：組織無法統一管理；讓專案定義：違反資安紅線 |
| 讀取端自寫 index 解析（R16） | 004 不必等 003 Phase B，且讀取端需要「不信任輸入」與向前相容 | 共用 003 寫入端模型：要等 003 T075，且相容規則不同 |
