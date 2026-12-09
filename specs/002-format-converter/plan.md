# Implementation Plan: 格式轉換器（Claude / Codex / Antigravity）

**Branch**: `002-format-converter`（實作在 `developer` 分支） | **Date**: 2026-12-08（12-07 版改為 Antigravity） | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `specs/002-format-converter/spec.md` @ `b88cd18`（Spec Freeze 2026-12-08；內容同 `bdf2289`）（Status: Frozen；2026-12-08 使用者決定 Gemini CLI 改為 Antigravity CLI，同時修改 001 spec 的支援 CLI 清單。原版 @ `92f4d42`，QA DoR READY 25/25 @ `c6f7f37`）

## Summary

在既有 `skillhub` 加一個 `convert` 指令：讀一份或一個資料夾的 Skill，先用 001 的驗證器（同一套規則），再依宣告或指定的 CLI 產生三種輸出到指定的輸出資料夾：

- **Claude Code**：`.claude/skills/<name>/SKILL.md`（來源全文，只正規化換行與 BOM）＋附帶腳本。
- **Codex CLI**：原生 Skill `.agents/skills/<name>/SKILL.md`（Agent Skills 標準欄位）＋附帶腳本；另產生 `AGENTS.md` 備援區塊 `.skillhub/agents-md/<name>.md`。**注意：官方文件的位置是 `.agents/skills`，不是 RFC 寫的 `.codex/skills`**（research R2）。
- **Antigravity CLI**：讀取同一個位置、同一個標準格式（research R4），所以輸出**就是 Codex 原生 Skill 那一份檔案**，由同一個 renderer 產生，逐位元相同（spec FR-005）。
- **語法檢查**（spec Clarifications 2026-12-08 通用規則，research R5、contracts/cli-syntax.md）：查證後只有 **Claude Code** 有會自動執行指令的語法——`SKILL.md` 中的 `` !`cmd` ``、```` ```! ```` 會在 Skill 載入時執行（預設開啟、不詢問），描述資訊 `hooks` 也會執行。轉換到 claude 時拒絕；`$ARGUMENTS` 等佔位符與 `allowed-tools` 警告。Codex、Antigravity 文件沒有這類語法。

輸出確定性（UTF-8 無 BOM、LF、排序、不含時間與路徑），單一 Skill 全有或全無寫入（暫存區在輸出資料夾內，失敗還原），輸出以快照測試鎖定。另提供不寫磁碟的 `ConvertInMemory` 給 003 打包使用。

**跨功能更新**（001 spec 規格變更 2026-12-08，research R13）：001 的支援 CLI 由 `gemini` 改為 `antigravity`（不保留舊名），001 的程式、契約、範例、測試樣本與 006 網頁的 CLI 清單在 002 的 Phase 2 一起更新，renderer 開始前完成。

**與 12-07 版相比**：取消 Gemini TOML（含 TOML 跳脫、Tomlyn 測試套件、Gemini 語法掃描與腳本警告）；新增 Claude 語法檢查、codex／antigravity 共用輸出、001／006 的改名。

## Technical Context

**Language/Version**: C# 12 / .NET 8 LTS（沿用 `global.json`、`Directory.Build.props`）
**Primary Dependencies**: 既有 Domain／Application／Infrastructure／Cli、YamlDotNet（只在 001 讀取；測試用它解析輸出的描述資訊）、Serilog。**不新增任何套件**（research R12；12-07 版的 Tomlyn 取消）
**Storage**: 無。輸出＝檔案
**Testing**: xUnit 單元測試（`tests/unit/SkillHub.UnitTests`，擴充 `Domain/Conversion`、`Application/Conversion`、`Infrastructure/Conversion`、`Cli`）；整合測試擴充既有 `tests/integration/SkillHub.IntegrationTests`（子程序執行 `skillhub convert`、快照、跨變體雜湊）
**Target Platform**: Windows、Linux（003 `ci.yml` 雙 OS 執行同一組測試，SC-002）
**Project Type**: CLI 功能擴充＋程式介面（給 003）
**Performance Goals**: 單一 Skill 轉三種 CLI ≤ 2 秒（SC-005；實際預期 < 100 ms）
**Constraints**: 不執行腳本、不連網、不寫輸出資料夾以外的位置（含系統暫存，FR-011）；輸出逐位元組可重現（FR-007）；單一 Skill 全有或全無（FR-008）；只用 001 的驗證規則（FR-001）
**Scale/Scope**: 一次數十到數百份 Skill；3 個 renderer（Claude、Agent Skill〔codex＋antigravity〕、Codex `AGENTS.md` 區塊）、7 個錯誤碼、5 個警告碼、1 個指令；001／006 的 CLI 改名

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| 條文 | 要求 | 本計畫的做法 | Phase 0 前 | Phase 1 後 |
| --- | --- | --- | --- | --- |
| I 規格驅動 | spec 完成、無 `[NEEDS CLARIFICATION]`；技術細節在 plan/contracts | spec Clarified（12-08 改版 `f8159e3`）、0 個 `NEEDS CLARIFICATION`。各 CLI 的位置、格式、語法清單依 spec 指示查證後寫在 research R1–R5／contracts。12-07 版列為 PM 決定事項的「Gemini 被取代」已由使用者決定、PM 修改 spec | ✅ | ✅ |
| II 檔案權責 | 只改 Developer 的檔案 | 本次只改 002 的 plan/research/data-model/contracts/quickstart/tasks。實作時會改 001／006 的 Developer 檔案（契約、程式、範例、測試，001 spec 規格變更授權）；QA（`tests/acceptance/`、qa-report）、UI/UX（`ui-spec.md`）、PM（`docs/`）的檔案只列出、不改（research R13）。FR-014 的說明文件放在 `specs/002-format-converter/guide/` | ✅ | ✅ |
| III 測試先行 | 每個 User Story 先列測試；沒跑過不寫通過 | tasks.md 每個 Phase 先列測試；SC-006 實機（CLI 未安裝）標「未測」；Linux 由 003 CI 補測 | ✅ | ✅ |
| IV 架構與程式規範 | .NET 8；依賴向內；async I/O；`SH-Exxx`；Serilog；套件查證 | Domain 純函式（renderer、掃描、跳脫）；Application 流程與 port；Infrastructure 讀腳本與原子寫入；Cli 指令。檔案 I/O async。錯誤碼 `SH-E210`–`E216`、`SH-W210`、`W211`、`W213`–`W215`（`W212` 保留未用；research R11，已登記共用編號表）。不新增套件 | ✅ | ✅ |
| V 簡單優先 | 只做 spec 範圍；新增專案要說明 | 不新增專案；不做安裝、lock、`AGENTS.md` 合併、壓縮打包（屬 004／003）；不檢查使用者 CLI 版本 | ✅ | ✅ |
| 資安紅線 | 腳本不執行；不寫真實機密 | 腳本只讀位元組複製；不啟動任何程序（架構測試 `NoScriptExecutionTests` 涵蓋新程式碼）；**目標 CLI 會自動執行指令的語法一律拒絕**（目前 Claude `` !` ``、```` ```! ````、`hooks`）；不寫系統暫存；輸出資料夾不可在來源內（防止自我覆寫） | ✅ | ✅ |
| 回滾方案 | 狀態異動可逆或有補償 | 單一 Skill 寫入先備份舊單位、失敗還原（research R8）；轉換結果可隨時重產 | ✅ | ✅ |

**結果**：Phase 0 前、Phase 1 後都通過，沒有未說明的違反。

## Project Structure

### Documentation (this feature)

```text
specs/002-format-converter/
├── spec.md                         # PM（不改）
├── checklists/                     # QA（不改）
├── plan.md                         # 本檔
├── research.md                     # R1–R13（含官方文件查證）
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── cli-convert.md              # skillhub convert
│   ├── output-formats.md           # 三種 CLI 的輸出路徑、內容、受管理單位（codex／antigravity 共用）
│   ├── cli-syntax.md               # 各 CLI 會自動執行指令／替換參數的語法：拒絕／警告清單
│   ├── error-codes.md              # SH-E210–E216、SH-W210–W215、結束碼 20
│   └── conversion-result.schema.json
├── guide/                          # FR-014（實作時產生，T055）
│   ├── cli-outputs.md              # 各 CLI 會得到什麼；連結 001 格式說明
│   └── full-example-output/        # 001 完整範例的三種輸出（由測試驗證與快照相同）
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── SkillHub.Domain/
│   ├── ErrorCodes.cs                       # + SH-E210–E216、SH-W210、W211、W213–W215
│   ├── Model/CliTarget.cs、Rules/SkillFormatRules.cs   # 001：Gemini → Antigravity（research R13）
│   └── Conversion/
│       ├── TextNormalizer.cs
│       ├── YamlScalar.cs
│       ├── SkillSnapshot.cs、ScriptFile.cs、OutputFile.cs、ManagedUnit.cs、RenderResult.cs
│       ├── ITargetRenderer.cs、ClaudeRenderer.cs、AgentSkillRenderer.cs（codex＋antigravity）、AgentsMdBlockRenderer.cs（codex）
│       └── CliSyntaxRules.cs、CliSyntaxScanner.cs、SkillHubMarkerScanner.cs
├── SkillHub.Application/
│   └── Conversion/
│       ├── Ports/ (IScriptContentReader、IConversionOutputWriter、IOutputPathGuard)
│       ├── ConvertSkillsUseCase.cs          # 含 ConvertInMemory（給 003）
│       └── ConversionReport.cs
├── SkillHub.Infrastructure/
│   └── Conversion/
│       ├── ScriptContentReader.cs
│       ├── AtomicOutputWriter.cs、IOutputFileSystem.cs、PhysicalOutputFileSystem.cs
│       └── OutputPathGuard.cs
└── SkillHub.Cli/
    ├── CommandLineParser.cs                # + convert
    ├── ExitCodes.cs                        # + ConversionFailed = 20
    ├── ConvertTextWriter.cs、ConvertJsonWriter.cs
    └── CliApp.cs                           # + convert 分派

tests/
├── unit/SkillHub.UnitTests/                # + Domain/Conversion、Application/Conversion、Infrastructure/Conversion、Cli/Convert*
└── integration/SkillHub.IntegrationTests/  # + ConvertProcessTests、ConvertSnapshotTests、ConvertDeterminismTests、ConvertAtomicityTests
    ├── Fixtures/convert/                   # 002 專用樣本（Claude 執行語法與佔位符、標記衝突、特殊字元、同名、CRLF／BOM 變體）
    └── Snapshots/convert/                  # 核准快照（FR-012）
```

**Structure Decision**: 延續 001／006 的 Clean Architecture，不新增專案。轉換規則是純函式放 Domain（renderer 依「輸出格式」切分：codex 與 antigravity 共用 `AgentSkillRenderer`，保證逐位元相同；語法規則是資料表，新增或改規則不改程式結構）；流程放 Application；磁碟寫入與路徑安全放 Infrastructure；指令在既有 `skillhub`（FR-013）。

## 對既有程式的修改與回歸保護

| 修改 | 理由 | 回歸保護 |
| --- | --- | --- |
| `ErrorCodes` 新增 002 碼 | FR-010 | 既有碼不動；單元測試檢查全部碼唯一、002 碼與 contracts/error-codes.md 一致 |
| `CommandLineParser` 新增 `convert` | FR-013 | 001 `CommandLineParserTests` 不改且必須通過；`validate` 的用法、錯誤碼、結束碼不變 |
| `ExitCodes` 新增 `20` | contracts/error-codes.md | 001 結束碼 0／10／64／70 不變 |
| `CliTarget`／`SkillFormatRules`：`Gemini` → `Antigravity` | 001 spec 規格變更 2026-12-08 | 001 既有測試的斷言與樣本同一個 commit 更新（`gemini` → `antigravity`），另加「`gemini` 得到 SH-E115、訊息列出 claude、codex、antigravity」的測試；006 前端與 API 測試同步；QA 的 `tests/acceptance/` 由 QA 更新（交接） |
| `CliApp` 分派 `convert` | FR-013 | 001 CLI 整合測試（`CliProcessTests`、`ModeConsistencyTests`）與 QA 驗收測試必須通過 |

除 T016 依 001 規格變更將 `CliTarget`／`SkillFormatRules` 的 `gemini` 改為 `antigravity` 外，001 的驗證邏輯（`SkillValidator`、`SkillFormatRules` 的其餘規則）與 `FileSystemSkillLocator`、`FileSkillDocumentReader` 不修改，只被呼叫。`ConvertParityTests` 檢查：同一份 Skill，`convert` 回報的 001 錯誤（碼、欄位、行號）與 `validate --ci` 完全相同（FR-001）。

## 與 003、004 的介面

| 對象 | 介面 | 說明 |
| --- | --- | --- |
| 003（Phase B） | `ConvertSkillsUseCase.ConvertInMemory` | 003 T091 `ConverterAdapter` 直接呼叫，不寫暫存資料夾；zip 內路徑＝contracts/output-formats.md 的相對路徑；002 警告訊息以 `<cli>：` 開頭，003 原樣轉成 SH-W304 |
| 003 | 錯誤碼區段 | 002 用 `SH-E21x`／`SH-W21x`，不碰 `3xx` |
| 004 | 輸出配置 | 輸出資料夾＝專案根目錄配置；`.skillhub/agents-md/<name>.md` 由 004 附加進 `AGENTS.md`；`.agents/skills/<name>/` 是 codex 與 antigravity 共用的同一份檔案（004 FR-005a：同時安裝不算衝突、移除一個時保留另一個在用的檔案） |
| 003 | 支援的 CLI | 003 `contracts/index.md`、`index.schema.json` 的 CLI 列舉改為 antigravity（文件，Phase B 尚未實作）；003 gate 目前不做 CLI 語法檢查，建議 Phase B 打包時沿用 002 的掃描器（不在 002 範圍） |

## 待決事項

12-07 版的待決事項：#1 Gemini→Antigravity 已由使用者決定（本版）；#2 `.agents/skills/` 與 #3 錯誤碼區段 PM 已同意；#4 `@{...}` 隨 Gemini 取消；#5 工時見下。

| # | 事項 | 建議 | 影響 |
| --- | --- | --- | --- |
| 1 | **Claude 輸出新增語法拒絕**（research R5a）：Claude Code 會在 Skill 載入時執行 `` !`cmd` ``／```` ```! ````，且預設開啟、不詢問。依新的通用規則，含這些語法的 Skill 轉換到 claude 會失敗，描述資訊有 `hooks` 也會失敗 | **PM 已決定（2026-12-08）**：`hooks` 與 `` !` `` 同等處理，轉換到 claude 時拒絕（資安紅線） | 原本 Claude 輸出是「來源原樣」，現在多了失敗情況；001 `validate` 不擋，只有 `convert --target claude` 擋 |
| 2 | **Antigravity 是否接受 `metadata` 欄位**：Antigravity 文件只列 `name`、`description`，說採用 Agent Skills 標準，但沒寫不認識的欄位怎麼處理 | **PM 已決定（2026-12-08）**：照標準輸出 `metadata`；SC-006 實機若被拒再議 | 若實機失敗，output-formats §3a 與快照要改 |
| 3 | **跨角色的 gemini→antigravity 更新**：QA `tests/acceptance/`（4 檔）、UI/UX `specs/006-web-ui/ui-spec.md`、PM `docs/`（RFC、roadmap、product、006 設計稿） | **PM 已決定（2026-12-08）**：PM 更新 `docs/` 與 006 `spec.md`；QA、UI/UX 的部分由 PM 轉交。Phase 2b 的 PR 與 QA 的 `tests/acceptance/` 更新一起合併 | 驗收測試與 Developer 測試需同一天合併 |
| 4 | 工時 6.5 → **6.75 人天**（見 tasks.md 估時表） | 取消 Gemini TOML 省約 0.75；新增 001／006／003 改名約 0.75（約 53 個檔案）、Claude 語法檢查與共用輸出約 0.25 | roadmap F02 重估 |

## Complexity Tracking

| 項目 | 為什麼需要 | 較簡單的方案為何不採用 |
| --- | --- | --- |
| 自寫 YAML 雙引號字串跳脫（不用函式庫輸出） | 輸出必須逐位元組可重現；函式庫的輸出格式會隨版本變 | YamlDotNet 序列化：升版就可能改變位元組，破壞 sha256（FR-007） |
| `IOutputFileSystem` 抽象（只為了注入失敗） | SC-003「轉換途中寫入失敗」要能在本機自動驗證還原 | 只靠真實檔案系統：無法穩定製造寫到一半的失敗 |
