# Implementation Plan: 格式轉換器（Claude / Codex / Gemini）

**Branch**: `002-format-converter`（實作在 `developer` 分支） | **Date**: 2026-12-07 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `specs/002-format-converter/spec.md` @ `92f4d42`（Status: Clarified；QA DoR READY，`checklists/quality.md` 25/25 @ `c6f7f37`）

## Summary

在既有 `skillhub` 加一個 `convert` 指令：讀一份或一個資料夾的 Skill，先用 001 的驗證器（同一套規則），再依宣告或指定的 CLI 產生三種輸出到指定的輸出資料夾：

- **Claude Code**：`.claude/skills/<name>/SKILL.md`（來源全文，只正規化換行與 BOM）＋附帶腳本。
- **Codex CLI**：原生 Skill `.agents/skills/<name>/SKILL.md`（Agent Skills 標準欄位）＋附帶腳本；另產生 `AGENTS.md` 備援區塊 `.skillhub/agents-md/<name>.md`。**注意：官方文件的位置是 `.agents/skills`，不是 RFC 寫的 `.codex/skills`**（research R2）。
- **Gemini CLI**：自訂指令檔 `.gemini/commands/<name>.toml`；附帶腳本放 `.gemini/skillhub/<name>/`。`!{...}` 拒絕、`{{args}}` 與 `@{...}` 警告（research R4、contracts/gemini-syntax.md）。

輸出確定性（UTF-8 無 BOM、LF、排序、不含時間與路徑），單一 Skill 全有或全無寫入（暫存區在輸出資料夾內，失敗還原），輸出以快照測試鎖定。另提供不寫磁碟的 `ConvertInMemory` 給 003 打包使用。

**需 PM 決定的外部變化**：Gemini CLI 官方文件標示「2026-06-18 已由 Antigravity CLI 取代」，Antigravity 文件沒有提到 `.gemini/commands/*.toml`（research R4a）。本計畫照凍結的 spec 實作 TOML，renderer 可替換；是否改 spec 由 PM 決定。

## Technical Context

**Language/Version**: C# 12 / .NET 8 LTS（沿用 `global.json`、`Directory.Build.props`）
**Primary Dependencies**: 既有 Domain／Application／Infrastructure／Cli、YamlDotNet（只在 001 讀取）、Serilog。**產品程式碼不新增套件**；測試專案新增 `Tomlyn` 2.11.1（BSD-2-Clause）驗證 TOML 可被標準解析器解析（research R5、R12）
**Storage**: 無。輸出＝檔案
**Testing**: xUnit 單元測試（`tests/unit/SkillHub.UnitTests`，擴充 `Domain/Conversion`、`Application/Conversion`、`Infrastructure/Conversion`、`Cli`）；整合測試擴充既有 `tests/integration/SkillHub.IntegrationTests`（子程序執行 `skillhub convert`、快照、跨變體雜湊）
**Target Platform**: Windows、Linux（003 `ci.yml` 雙 OS 執行同一組測試，SC-002）
**Project Type**: CLI 功能擴充＋程式介面（給 003）
**Performance Goals**: 單一 Skill 轉三種 CLI ≤ 2 秒（SC-005；實際預期 < 100 ms）
**Constraints**: 不執行腳本、不連網、不寫輸出資料夾以外的位置（含系統暫存，FR-011）；輸出逐位元組可重現（FR-007）；單一 Skill 全有或全無（FR-008）；只用 001 的驗證規則（FR-001）
**Scale/Scope**: 一次數十到數百份 Skill；3 個 renderer、7 個錯誤碼、5 個警告碼、1 個指令

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| 條文 | 要求 | 本計畫的做法 | Phase 0 前 | Phase 1 後 |
| --- | --- | --- | --- | --- |
| I 規格驅動 | spec 完成、無 `[NEEDS CLARIFICATION]`；技術細節在 plan/contracts | spec Clarified、DoR 25/25、0 個 `NEEDS CLARIFICATION`。各 CLI 的位置、格式、Gemini 語法清單依 spec 指示寫在 research／contracts。**Gemini CLI 被取代**這個外部變化不自行改需求，列為 PM 決定事項 | ✅ | ✅ |
| II 檔案權責 | 只改 Developer 的檔案 | 本次只新增 plan/research/data-model/contracts/quickstart/tasks。FR-014 的說明文件放在 `specs/002-format-converter/guide/`（Developer 範圍，spec 指定由 Developer 決定位置），不修改已凍結的 001 文件與 `docs/` | ✅ | ✅ |
| III 測試先行 | 每個 User Story 先列測試；沒跑過不寫通過 | tasks.md 每個 Phase 先列測試；SC-006 實機（CLI 未安裝）標「未測」；Linux 由 003 CI 補測 | ✅ | ✅ |
| IV 架構與程式規範 | .NET 8；依賴向內；async I/O；`SH-Exxx`；Serilog；套件查證 | Domain 純函式（renderer、掃描、跳脫）；Application 流程與 port；Infrastructure 讀腳本與原子寫入；Cli 指令。檔案 I/O async。錯誤碼 `SH-E210`–`E216`、`SH-W210`–`W214`（research R11，避開 006 已用的 `SH-E201`–`E206`、`E299`）。測試套件 Tomlyn 已查證（research R5） | ✅ | ✅ |
| V 簡單優先 | 只做 spec 範圍；新增專案要說明 | 不新增專案；不做安裝、lock、`AGENTS.md` 合併、壓縮打包（屬 004／003）；不檢查使用者 CLI 版本 | ✅ | ✅ |
| 資安紅線 | 腳本不執行；不寫真實機密 | 腳本只讀位元組複製；不啟動任何程序（架構測試 `NoScriptExecutionTests` 涵蓋新程式碼）；Gemini `!{...}` 拒絕；不寫系統暫存；輸出資料夾不可在來源內（防止自我覆寫） | ✅ | ✅ |
| 回滾方案 | 狀態異動可逆或有補償 | 單一 Skill 寫入先備份舊單位、失敗還原（research R8）；轉換結果可隨時重產 | ✅ | ✅ |

**結果**：Phase 0 前、Phase 1 後都通過，沒有未說明的違反。

## Project Structure

### Documentation (this feature)

```text
specs/002-format-converter/
├── spec.md                         # PM（不改）
├── checklists/                     # QA（不改）
├── plan.md                         # 本檔
├── research.md                     # R1–R12（含官方文件查證）
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── cli-convert.md              # skillhub convert
│   ├── output-formats.md           # 三種 CLI 的輸出路徑、內容、受管理單位
│   ├── gemini-syntax.md            # Gemini 特殊語法：拒絕／警告清單
│   ├── error-codes.md              # SH-E210–E216、SH-W210–W214、結束碼 20
│   └── conversion-result.schema.json
├── guide/                          # FR-014（實作時產生，T046）
│   ├── cli-outputs.md              # 各 CLI 會得到什麼；連結 001 格式說明
│   └── full-example-output/        # 001 完整範例的三種輸出（由測試驗證與快照相同）
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── SkillHub.Domain/
│   ├── ErrorCodes.cs                       # + SH-E210–E216、SH-W210–W214
│   └── Conversion/
│       ├── TextNormalizer.cs
│       ├── YamlScalar.cs、TomlString.cs
│       ├── SkillSnapshot.cs、ScriptFile.cs、OutputFile.cs、ManagedUnit.cs、RenderResult.cs
│       ├── ITargetRenderer.cs、ClaudeRenderer.cs、CodexRenderer.cs、GeminiRenderer.cs
│       └── GeminiSyntaxScanner.cs、SkillHubMarkerScanner.cs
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
    ├── Fixtures/convert/                   # 002 專用樣本（Gemini 語法、標記衝突、特殊字元、同名、CRLF／BOM 變體）
    └── Snapshots/convert/                  # 核准快照（FR-012）
```

**Structure Decision**: 延續 001／006 的 Clean Architecture，不新增專案。轉換規則是純函式放 Domain（每個 CLI 一個 renderer，方便日後替換 Gemini 目標，research R4a）；流程放 Application；磁碟寫入與路徑安全放 Infrastructure；指令在既有 `skillhub`（FR-013）。

## 對既有程式的修改與回歸保護

| 修改 | 理由 | 回歸保護 |
| --- | --- | --- |
| `ErrorCodes` 新增 002 碼 | FR-010 | 既有碼不動；單元測試檢查全部碼唯一、002 碼與 contracts/error-codes.md 一致 |
| `CommandLineParser` 新增 `convert` | FR-013 | 001 `CommandLineParserTests` 不改且必須通過；`validate` 的用法、錯誤碼、結束碼不變 |
| `ExitCodes` 新增 `20` | contracts/error-codes.md | 001 結束碼 0／10／64／70 不變 |
| `CliApp` 分派 `convert` | FR-013 | 001 CLI 整合測試（`CliProcessTests`、`ModeConsistencyTests`）與 QA 驗收測試必須通過 |

001 的 `SkillValidator`、`SkillFormatRules`、`FileSystemSkillLocator`、`FileSkillDocumentReader` 不修改，只被呼叫。`ConvertParityTests` 檢查：同一份 Skill，`convert` 回報的 001 錯誤（碼、欄位、行號）與 `validate --ci` 完全相同（FR-001）。

## 與 003、004 的介面

| 對象 | 介面 | 說明 |
| --- | --- | --- |
| 003（Phase B） | `ConvertSkillsUseCase.ConvertInMemory` | 003 T091 `ConverterAdapter` 直接呼叫，不寫暫存資料夾；zip 內路徑＝contracts/output-formats.md 的相對路徑；002 警告訊息以 `<cli>：` 開頭，003 原樣轉成 SH-W304 |
| 003 | 錯誤碼區段 | 002 用 `SH-E21x`／`SH-W21x`，不碰 `3xx` |
| 004 | 輸出配置 | 輸出資料夾＝專案根目錄配置；`.skillhub/agents-md/<name>.md` 由 004 附加進 `AGENTS.md`；`.agents/skills/` 會同時被 Codex、Gemini CLI、Antigravity 讀取（research R2） |

## 待決事項（需 PM 決定）

| # | 事項 | 建議 | 影響 |
| --- | --- | --- | --- |
| 1 | **Gemini CLI 已由 Antigravity CLI 取代**（research R4a）：Antigravity 文件沒有提到 `.gemini/commands/*.toml`，舊指令要轉成 Skill | 建議 PM 與使用者確認目標使用者用的是 Gemini CLI 還是 Antigravity。**本計畫先照 spec 做 TOML**；若改為輸出 Agent Skill（`.agents/skills/`），需修改 spec FR-005／US1-AS4–AS6 並重新凍結 | SC-006 實機可能失敗；改 spec 約省 0.5 人天 |
| 2 | **Codex 位置改為 `.agents/skills/`**（RFC 寫 `.codex/skills/`） | 依官方文件，屬 spec Assumptions 授權的查證結果，不需改 spec；請 PM 知悉並同步 004 | 004 安裝路徑 |
| 3 | **錯誤碼區段**：PM 指示 `SH-E2xx`，但 006 已用 `SH-E201`–`E206`、`E299` | 002 用 `SH-E210`–`E219`、`SH-W210`–`W219`；請 PM 把區段劃分寫進共用編號表 | 避免 004 之後撞號 |
| 4 | `@{...}` 的安全性（contracts/gemini-syntax.md） | 維持 PM 裁示（警告）；請安全負責人確認是否改為拒絕 | 改為拒絕只改一列規則 |
| 5 | 工時 6.5 人天，roadmap／RFC 估 3 人天 | 見 tasks.md 估時表；差異來自 QA 第 1 輪補的需求（全有或全無與還原、同名、輸出路徑安全、Gemini 語法、標記衝突、跨 OS 雜湊、FR-014 文件） | roadmap F02 重估 |

## Complexity Tracking

| 項目 | 為什麼需要 | 較簡單的方案為何不採用 |
| --- | --- | --- |
| 自寫 YAML 雙引號／TOML 字串跳脫（不用函式庫輸出） | 輸出必須逐位元組可重現；函式庫的輸出格式會隨版本變 | YamlDotNet／Tomlyn 序列化：升版就可能改變位元組，破壞 sha256（FR-007） |
| `IOutputFileSystem` 抽象（只為了注入失敗） | SC-003「轉換途中寫入失敗」要能在本機自動驗證還原 | 只靠真實檔案系統：無法穩定製造寫到一半的失敗 |
| 測試專案新增 Tomlyn | SC-004 要求「標準 TOML 解析器」可解析 | 自寫解析器驗證自己的輸出，無法證明相容 |
