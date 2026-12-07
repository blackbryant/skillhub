---

description: "002-format-converter 任務清單"
---

# Tasks: 格式轉換器（Claude / Codex / Gemini）

**Input**: `specs/002-format-converter/` 的 spec.md（@ `92f4d42`）、plan.md、research.md、data-model.md、contracts/、quickstart.md

**Prerequisites**: plan.md、spec.md、research.md、data-model.md、contracts/

**Tests**: constitution III 要求每個 User Story 的測試任務排在實作之前（xUnit）。測試先寫、先確認失敗，再實作。

**Organization**: 依 User Story 分 Phase；US1、US2 為 P1，US3 為 P2。

## Format: `[ID] [P?] [Story] Description`

- **[P]**：可平行（不同檔案、沒有未完成的相依）
- **[Story]**：所屬 User Story（US1–US3）
- 路徑相對 repo 根目錄。`UT` ＝ `tests/unit/SkillHub.UnitTests`，`IT` ＝ `tests/integration/SkillHub.IntegrationTests`

---

## Phase 1: Setup（0.5 人天）

**Purpose**: 外部事實再確認、測試套件、樣本

- [ ] T001 再查一次 research R1–R4 的官方文件（Claude Code skills、Codex skills／AGENTS.md、Gemini CLI custom commands、Antigravity 遷移），有變化回寫 research.md 並通知 PM；`Directory.Packages.props` 加入 `Tomlyn` 2.11.1（確認支援 net8.0），只給 `UT`、`IT` 參考
- [ ] T002 [P] `IT/Fixtures/convert/` 建立 002 專用樣本：`gemini-shell`（`!{ls}` 出現在 3 行，含程式碼區塊內）、`gemini-args-file`（`{{args}}`、`@{a.txt}`）、`marker-conflict`（說明與指令內容各一處 `<!-- skillhub:x -->`／`<!-- /SkillHub:y -->`）、`special-chars`（`"""`、`'''`、`\`、`"`、tab、中文、emoji、行尾空白、沒有結尾換行）、`duplicate-names/`（2 份同名＋1 份不同名）、`mixed-batch/`（3 份，1 份缺 owner）、`deep-scripts`（`scripts\sub\x.sh` 用 `\` 宣告、重複宣告、二進位腳本、非 UTF-8 腳本）、`extra-fields`（格式以外的欄位 `tags`）
- [ ] T003 [P] `IT/Support/ConvertRunner.cs`（沿用 `CliRunner` 執行 `skillhub convert`）、`IT/Support/DirectoryHash.cs`（列出資料夾所有檔案相對路徑＋sha256，供前後比對）

---

## Phase 2: Foundational（1.0 人天）

**Purpose**: 所有 User Story 共用的型別、跳脫、參數

**⚠️ CRITICAL**: 這個 Phase 完成前不開始任何 User Story

### 測試（先寫）

- [ ] T004 [P] `UT/Domain/Conversion/TextNormalizerTests.cs`：去 BOM；`\r\n`、單獨 `\r` → `\n`；其他字元（行尾空白、tab、U+2028）不變；空字串
- [ ] T005 [P] `UT/Domain/Conversion/EscapingTests.cs`：`YamlScalar.DoubleQuoted`（`\`、`"`、控制字元 → `\uXXXX`，中文原樣）；`TomlString.Basic`、`TomlString.MultilineBasic`（`"""`、`\`、tab、`\r` 已被正規化、U+0000–U+001F 與 U+007F）；每個輸出用 Tomlyn 解析回來與輸入相同（research R5）
- [ ] T006 [P] `UT/Domain/ConversionErrorCodesTests.cs`：全部碼唯一；002 碼都在 `SH-E21x`／`SH-W21x`；與 contracts/error-codes.md 的碼清單一致（測試讀 contracts 檔案）；不使用 006 的 `SH-E201`–`E209`、`SH-E299`
- [ ] T007 [P] `UT/Cli/ConvertCommandLineTests.cs`：`convert <path> --out <dir>`；缺路徑、缺 `--out` → SH-E190；`--target` 可重複與逗號分隔、去重、排序；`--target copilot` → SH-E190；`--ci` 等同 json；001 `validate` 參數解析不變（既有 `CommandLineParserTests` 不改）

### 實作

- [ ] T008 `src/SkillHub.Domain/ErrorCodes.cs` 新增 SH-E210–E216、SH-W210–W214
- [ ] T009 [P] `src/SkillHub.Domain/Conversion/TextNormalizer.cs`、`YamlScalar.cs`、`TomlString.cs`
- [ ] T010 [P] `src/SkillHub.Domain/Conversion/`：`SkillSnapshot`、`ScriptFile`、`OutputFile`、`ManagedUnit`、`RenderResult`、`ITargetRenderer`
- [ ] T011 `src/SkillHub.Cli/CommandLineParser.cs` 新增 `convert`（`CliCommand.Convert`、`Out`、`Targets`）；`ExitCodes.ConversionFailed = 20`；用法說明加入 convert

**Checkpoint**: `dotnet build SkillHub.sln` 0 警告；T004–T007 通過；001／003／006 既有測試全部通過

---

## Phase 3: User Story 1 — 一份來源，產生三種 CLI 的輸出（P1）🎯 MVP（2.0 人天）

**Goal**: 合格的 Skill 轉成 Claude、Codex（原生＋`AGENTS.md` 區塊）、Gemini 三種輸出，與快照一致。

**Independent Test**: 001 完整範例與 3 份種子樣本轉換到各自宣告的 CLI，100% 成功且與快照逐位元組相同（SC-001、quickstart §2）。

### 測試（先寫）

- [ ] T012 [P] [US1] `UT/Domain/Conversion/ClaudeRendererTests.cs`：`SKILL.md`＝來源全文正規化（格式以外欄位、註解、引號寫法保留；沒有結尾換行就不加）；腳本位元組原樣、路徑 `/`、重複只一份；受管理單位 `.claude/skills/<name>/`（US1-AS2）
- [ ] T013 [P] [US1] `UT/Domain/Conversion/CodexRendererTests.cs`：原生 `SKILL.md` 描述資訊只有 `name`、`description`、`metadata.version`、`metadata.owner` 且順序固定，格式以外欄位與 `targets`／`min_cli`／`scripts` 不出現；指令內容原樣、補結尾換行；`AGENTS.md` 區塊首尾標記含名稱、追溯註記（名稱、版本、「由 SkillHub 產生，請勿手動修改」）、不含腳本；有腳本 → SH-W213；區塊 > 32768 位元組 → SH-W214（US1-AS3、FR-006）
- [ ] T014 [P] [US1] `UT/Domain/Conversion/SkillHubMarkerScannerTests.cs`：開始、結束標記、任何名稱、大小寫、空白變化都命中；`<!-- skill hub -->`、`skillhub:` 不在註解內不命中；說明與指令內容的行號正確（同 001 行號），多處全部列出 → SH-E213
- [ ] T015 [P] [US1] `UT/Domain/Conversion/GeminiRendererTests.cs`：第 1 行 TOML 註解含名稱、版本與產生註記；Tomlyn 解析後 `description`＝來源說明、`prompt`＝來源指令內容（＋結尾換行規則，contracts/output-formats.md §4）；`special-chars` 樣本全部一致（SC-004）；腳本放 `.gemini/skillhub/<name>/`，有腳本 → SH-W210（US1-AS4、AS5）
- [ ] T016 [P] [US1] `UT/Domain/Conversion/GeminiSyntaxScannerTests.cs`：contracts/gemini-syntax.md 每一列的命中與不命中（`! {`、`!{` 在程式碼區塊內也命中、`{{ args }}` 不算 `{{args}}`）；多行全部列出、同一行只列一次；`description` 不掃描（US1-AS6）
- [ ] T017 [P] [US1] `UT/Application/Conversion/ConvertSkillsUseCaseTests.cs`（成功路徑，port 用假物件）：未指定 CLI → 宣告的全部 CLI；指定子集只輸出子集；`minCli` 只帶本次 CLI；001 警告（SH-W101）照樣列出；結果依路徑排序；Gemini 失敗時 claude 也不寫入（同一份 Skill 全有或全無）
- [ ] T018 [P] [US1] `IT/ConvertSnapshotTests.cs`：`examples/skill-format/full-example` 與 `Fixtures/seed/*` 轉換到宣告的全部 CLI，輸出資料夾每個檔案與 `IT/Snapshots/convert/<樣本>/` 逐位元組相同、檔案清單相同（FR-012、SC-001）；快照不存在時測試失敗並把實際輸出寫到測試輸出資料夾供人工審查（不自動接受）
- [ ] T019 [P] [US1] `IT/ConvertProcessTests.cs`：子程序執行 `skillhub convert`：結束碼 0、文字輸出列出每個 CLI 的檔案清單（US1-AS1）；`--target claude` 只有 Claude；`gemini-shell` 樣本 `--target gemini` 結束碼 20 且 SH-E212 含全部行號、`--target claude` 結束碼 0

### 實作

- [ ] T020 [P] [US1] `src/SkillHub.Domain/Conversion/ClaudeRenderer.cs`
- [ ] T021 [P] [US1] `src/SkillHub.Domain/Conversion/SkillHubMarkerScanner.cs`、`CodexRenderer.cs`
- [ ] T022 [P] [US1] `src/SkillHub.Domain/Conversion/GeminiSyntaxScanner.cs`、`GeminiRenderer.cs`
- [ ] T023 [US1] `src/SkillHub.Application/Conversion/Ports/IScriptContentReader.cs`、`IConversionOutputWriter.cs`；`ConvertSkillsUseCase.cs`（成功路徑：locator → 001 `SkillValidator` → snapshot → renderers → writer）、`ConversionReport.cs`
- [ ] T024 [US1] `src/SkillHub.Infrastructure/Conversion/ScriptContentReader.cs`（async 讀位元組，符號連結讀目標內容）；暫時的簡單 writer（T034 換成原子寫入）
- [ ] T025 [US1] `src/SkillHub.Cli/ConvertTextWriter.cs`；`CliApp` 接上 `convert`（文字輸出、結束碼 0／20）
- [ ] T026 [US1] 產生並人工審查 `IT/Snapshots/convert/`（full-example、pr-check、log-redact、gherkin-to-tests），逐檔對照 contracts/output-formats.md 後 commit（快照變更都要在 PR 中審查，FR-012）

**Checkpoint**: T012–T019 通過；quickstart §2 手動演練結果與表格一致。US1 可單獨示範

---

## Phase 4: User Story 2 — 不合格或不支援時拒絕轉換，且不留下半成品（P1）（1.5 人天）

**Goal**: 001 失敗、未宣告 CLI、同名、輸出路徑不安全、寫入途中失敗，全部拒絕且輸出資料夾不變。

**Independent Test**: quickstart §3 每個情境在「空輸出資料夾」與「有舊輸出」兩種狀態下，執行前後資料夾雜湊相同（SC-003）。

### 測試（先寫）

- [ ] T027 [P] [US2] `UT/Application/Conversion/ConvertFailureTests.cs`：001 失敗 → 001 錯誤清單、不呼叫 writer（US2-AS1）；未宣告 CLI → SH-E210 列出支援的 CLI（US2-AS2）；批次一份失敗其他照常、整體失敗（US2-AS4）；同名 → 全部同名 SH-E211、不呼叫 writer、不同名照常（US2-AS5）；同名只在通過 001 的 Skill 之間比較；讀腳本失敗 → SH-E216
- [ ] T028 [P] [US2] `UT/Infrastructure/Conversion/AtomicOutputWriterTests.cs`（`IOutputFileSystem` 假物件，在第 N 次建立／寫入／移動時丟例外，N 涵蓋每一步）：無舊輸出 → 失敗後沒有任何檔案；有舊輸出 → 失敗後位元組完全相同；成功 → 舊單位中這次沒有的檔案消失、其他 CLI 與其他 Skill 的檔案不動；任何情況都沒有 `.skillhub-staging` 殘留；啟動時清除上次殘留的 `.skillhub-staging/<id>`；暫存只在輸出資料夾內（不碰 `Path.GetTempPath()`）（FR-008、FR-011、US2-AS3）
- [ ] T029 [P] [US2] `UT/Infrastructure/Conversion/OutputPathGuardTests.cs`：輸出是既有檔案、等於來源、在來源之下、經 `..` 指到來源內 → SH-E214；在來源的上層、名稱相近（`skills2` 對 `skills`）→ 通過；不存在的輸出資料夾以最近存在的上層解析；Windows 不分大小寫比較（Edge Cases）
- [ ] T030 [P] [US2] `IT/ConvertAtomicityTests.cs`：quickstart §3 每一列，兩種初始狀態，以 `DirectoryHash` 比對前後（SC-003）；`--out` 經符號連結指到來源內（`SymlinkFact`）
- [ ] T031 [P] [US2] `IT/ConvertParityTests.cs`：`Fixtures/invalid/*` 每一份，`convert --ci` 的錯誤（碼、欄位、行號）與 `validate --ci` 完全相同（FR-001）；資料夾掃描找到的 Skill 清單與 `validate` 相同（FR-009）

### 實作

- [ ] T032 [US2] `ConvertSkillsUseCase`：目標檢查、同名檢查、腳本讀取錯誤、輸出路徑檢查（呼叫 `IOutputPathGuard`）
- [ ] T033 [P] [US2] `src/SkillHub.Infrastructure/Conversion/OutputPathGuard.cs`（用 001 `PhysicalSkillFileSystem.TryResolveRealPath`）
- [ ] T034 [P] [US2] `src/SkillHub.Infrastructure/Conversion/IOutputFileSystem.cs`、`PhysicalOutputFileSystem.cs`、`AtomicOutputWriter.cs`（research R8 步驟 1–5）；取代 T024 的簡單 writer
- [ ] T035 [US2] `CliApp`：輸出資料夾不存在時建立（檢查通過後）；SH-E214 時只輸出一筆結果

**Checkpoint**: T027–T031 通過；quickstart §3 手動演練與表格一致

---

## Phase 5: User Story 3 — 同樣輸入永遠得到同樣輸出，CI 可直接呼叫（P2）（1.0 人天）

**Goal**: 跨 OS、跨換行／BOM 變體輸出逐位元組相同；`--ci` 機器可讀；提供 `ConvertInMemory` 給 003。

**Independent Test**: quickstart §4、§5。

### 測試（先寫）

- [ ] T036 [P] [US3] `IT/ConvertDeterminismTests.cs`：每個成功樣本產生 LF、CRLF、BOM＋CRLF 三種變體（測試中即時產生，不 commit CRLF 檔），各轉兩次，所有輸出 sha256 相同且等於快照（US3-AS1、AS2、SC-002；Linux 由 003 CI 執行同一測試）
- [ ] T037 [P] [US3] `UT/Cli/ConvertJsonWriterTests.cs`：屬性名稱與必要欄位符合 `contracts/conversion-result.schema.json`（測試讀 schema 比對）；UTF-8 無 BOM、結尾換行；`--ci` 與 `--format json` 只差 `mode`；路徑 `/`、排序固定；失敗時 `files` 為空陣列、`name`／`version` 為 null（US3-AS3）
- [ ] T038 [P] [US3] `UT/Application/Conversion/ConvertInMemoryTests.cs`：回傳與寫入磁碟版本相同的檔案清單與位元組；不呼叫 writer；警告訊息以 `<cli>：` 開頭（給 003 的 SH-W304）

### 實作

- [ ] T039 [US3] `src/SkillHub.Cli/ConvertJsonWriter.cs`；`CliApp` 支援 `--format json`、`--ci`
- [ ] T040 [US3] `ConvertSkillsUseCase.ConvertInMemory`（data-model §3）

**Checkpoint**: T036–T038 通過；所有 User Story 可獨立運作

---

## Phase 6: Polish & Cross-Cutting Concerns（1.0 人天）

- [ ] T041 [P] `UT/Architecture/ConversionArchitectureTests.cs`：`SkillHub.Domain.Conversion` 不參考 System.IO 檔案 API；既有 `NoScriptExecutionTests`、`LayerDependencyTests` 涵蓋新程式碼並通過；Conversion 相關原始碼沒有 `HttpClient`、`Process`、`Path.GetTempPath`（FR-011）
- [ ] T042 [P] `IT/ConvertPerformanceTests.cs`：單一 Skill 轉三種 CLI（子程序）≤ 2 秒（SC-005）
- [ ] T043 [P] `IT/ConvertLoggingTests.cs`：`--verbose` 的 stderr 不含指令內容與腳本內容；stdout 只有結果
- [ ] T044 [P] `README.md` 新增 `skillhub convert` 用法（連到 quickstart）
- [ ] T045 依 quickstart §1–§6 從頭演練一次，結果寫進開發回報；§7 實機標示「未測」或記錄實測結果（含 Antigravity）
- [ ] T046 FR-014：`specs/002-format-converter/guide/cli-outputs.md`（各 CLI 會得到什麼、Gemini 腳本限制、Codex `AGENTS.md` 備援、Gemini 特殊語法、輸出配置）＋`guide/full-example-output/`（001 完整範例三種輸出）；連結 001 `contracts/skill-format.md`（單向，不改 001）；`IT/GuideExampleTests.cs` 檢查 `full-example-output/` 與快照相同，避免文件過期
- [ ] T047 回寫 `research.md`：實際查證日期與結果、Tomlyn 版本、與 plan 不同的取捨

---

## Dependencies & Execution Order

```text
Phase 1 Setup ─▶ Phase 2 Foundational ─▶ Phase 3 US1 ─┬─▶ Phase 4 US2 ─┐
                                                      └─▶ Phase 5 US3 ─┴─▶ Phase 6 Polish
```

- US2 依賴 US1 的 use case 與 renderer（失敗路徑要有成功路徑可比較）；US3 依賴 US1 的輸出。US2 與 US3 可平行。
- 003 Phase B 的 T084、T091 依賴本功能 T040（`ConvertInMemory`）與 T026（快照）。

### 每個 Phase 內

- 測試 → Domain → Application → Infrastructure → CLI。
- 每個測試任務先確認失敗（紅燈）再實作。

### 平行機會

- Phase 1：T002、T003。
- Phase 2：T004–T007 測試；T009、T010。
- Phase 3：T012–T019 測試全部平行；T020–T022 三個 renderer 平行。
- Phase 4：T027–T031；T033、T034。
- Phase 5：T036–T038。

## Parallel Example: User Story 1

```text
Task: "ClaudeRendererTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/ClaudeRendererTests.cs"
Task: "CodexRendererTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/CodexRendererTests.cs"
Task: "GeminiRendererTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/GeminiRendererTests.cs"
Task: "GeminiSyntaxScannerTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/GeminiSyntaxScannerTests.cs"
```

## Implementation Strategy

### MVP（US1）

1. Phase 1 → Phase 2 → Phase 3。
2. **停下驗證**：quickstart §2 樣本 100% 與快照一致。
3. 此時 003 Phase B 可以開始接 `ConvertInMemory`（T040 在 Phase 5；若 003 需要提早，T040 可提前到 US1 之後，約 0.25 人天）。

### 增量交付

1. US1 → 示範。
2. US2 → 失敗與原子寫入。
3. US3 → CI 與 003 介面。
4. Polish → FR-014 文件 → QA #8。

### 估時

| Phase | 任務 | 數量 | 人天 |
| --- | --- | --- | --- |
| 1 Setup | T001–T003 | 3 | 0.5 |
| 2 Foundational | T004–T011 | 8 | 1.0 |
| 3 US1 | T012–T026 | 15 | 2.0 |
| 4 US2 | T027–T035 | 9 | 1.5 |
| 5 US3 | T036–T040 | 5 | 0.5 |
| 6 Polish | T041–T047 | 7 | 1.0 |
| **合計** | | **47** | **6.5** |

- 測試任務 23 項（T004–T007、T012–T019、T027–T031、T036–T038、T041–T043），實作、樣本與文件 24 項。
- RFC-001 §8 與 roadmap F02 原估 3 人天。差異來自 QA 第 1 輪補上的需求：單一 Skill 全有或全無與還原（約 1.0）、輸出路徑安全與同名檢查（0.5）、Gemini 語法與 Codex 標記掃描（0.5）、跨 OS／CRLF／BOM 雜湊（0.5）、FR-014 文件與範例（0.5）、外部格式重新查證（0.5）。
- 若 PM 決定 Gemini 改輸出 Agent Skill（plan 待決事項 1），T015、T016、T022 改為較簡單的 Skill renderer，約減 0.5 人天，但需先修改 spec。

## Notes

- [P]＝不同檔案、沒有相依；[Story]＝對應 spec User Story。
- 快照只在人工審查後更新；測試不會自動接受新輸出。
- 沒有實際執行過的測試，在任何回報中都不寫「通過」；SC-006 實機在 CLI 未安裝時一律「未測」。
