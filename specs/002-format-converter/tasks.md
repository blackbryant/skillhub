---

description: "002-format-converter 任務清單"
---

# Tasks: 格式轉換器（Claude / Codex / Antigravity）

**Input**: `specs/002-format-converter/` 的 spec.md（@ `b88cd18`（Spec Freeze 2026-12-08；內容同 `bdf2289`），2026-12-08 Gemini 改為 Antigravity）、plan.md、research.md、data-model.md、contracts/、quickstart.md

**Prerequisites**: plan.md、spec.md、research.md、data-model.md、contracts/

**Tests**: constitution III 要求每個 User Story 的測試任務排在實作之前（xUnit／Vitest）。測試先寫、先確認失敗，再實作。

**Organization**: 依 User Story 分 Phase；US1、US2 為 P1，US3 為 P2。Phase 2b 是 001 規格變更（`gemini` → `antigravity`）帶來的跨功能更新，必須在 renderer 之前完成。

**與 12-07 版的差異**：任務編號全部重排。取消 Gemini TOML 相關任務（TOML 跳脫、Tomlyn、Gemini renderer、Gemini 語法掃描、Gemini 腳本警告）；新增 Phase 2b（001／006／003 改名）、Claude 語法檢查（contracts/cli-syntax.md）、codex／antigravity 共用 Agent Skill 輸出。

## Format: `[ID] [P?] [Story] Description`

- **[P]**：可平行（不同檔案、沒有未完成的相依）
- **[Story]**：所屬 User Story（US1–US3）
- 路徑相對 repo 根目錄。`UT` ＝ `tests/unit/SkillHub.UnitTests`，`IT` ＝ `tests/integration/SkillHub.IntegrationTests`，`WIT` ＝ `tests/integration/SkillHub.Web.IntegrationTests`，`WC` ＝ `src/SkillHub.Web.Client`

---

## Phase 1: Setup（0.5 人天）

**Purpose**: 外部事實再確認、樣本

- [x] T001 再查一次 research R1–R5 的官方文件（Claude Code skills 與 settings、Codex skills／AGENTS.md、Antigravity skills／customization-discovery），特別是：Claude Code 會執行指令與替換的語法有沒有變、Antigravity 是否說明 `metadata` 與不認識的欄位、Antigravity CLI 的版本號格式（決定 001 範例 `min_cli.antigravity` 的值，research R13）。有變化回寫 research.md 與 contracts/cli-syntax.md 並通知 PM
- [x] T002 [P] `IT/Fixtures/convert/` 建立 002 專用樣本：`claude-shell`（`` !`ls` `` 出現在 3 行，其中 1 行在行中、1 行在程式碼區塊內；另有 ```` ```! ```` 區塊）、`claude-hooks`（描述資訊有 `hooks`）、`claude-placeholders`（`$ARGUMENTS`、`$1`、`\$1.00`、`${CLAUDE_SKILL_DIR}`、`arguments: [issue]`＋`$issue`、`allowed-tools`）、`marker-conflict`（說明與指令內容各一處 `<!-- skillhub:x -->`／`<!-- /SkillHub:y -->`）、`special-chars`（`"`、`\`、tab、中文、emoji、行尾空白、沒有結尾換行、說明開頭是 `-` 或 `:`）、`large-body`（`SKILL.md` > 24000 位元組，測試中產生不 commit）、`duplicate-names/`（2 份同名＋1 份不同名）、`mixed-batch/`（3 份，1 份缺 owner）、`deep-scripts`（`scripts\sub\x.sh` 用 `\` 宣告、重複宣告、二進位腳本、非 UTF-8 腳本）、`extra-fields`（格式以外的欄位 `tags`）。所有樣本 `targets` 用 claude、codex、antigravity
- [x] T003 [P] `IT/Support/ConvertRunner.cs`（沿用 `CliRunner` 執行 `skillhub convert`）、`IT/Support/DirectoryHash.cs`（列出資料夾所有檔案相對路徑＋sha256，供前後比對）

---

## Phase 2a: Foundational — 共用型別與參數（0.75 人天）

**Purpose**: 所有 User Story 共用的型別、跳脫、參數

**⚠️ CRITICAL**: Phase 2a、2b 完成前不開始任何 User Story

### 測試（先寫）

- [x] T004 [P] `UT/Domain/Conversion/TextNormalizerTests.cs`：去 BOM；`\r\n`、單獨 `\r` → `\n`；其他字元（行尾空白、tab、U+2028）不變；空字串
- [x] T005 [P] `UT/Domain/Conversion/YamlScalarTests.cs`：`YamlScalar.DoubleQuoted`（`\`、`"`、控制字元 → `\uXXXX`，中文與 emoji 原樣）；每個輸出用 YamlDotNet 解析回來與輸入相同
- [x] T006 [P] `UT/Domain/ConversionErrorCodesTests.cs`：全部碼唯一；002 碼都在 `SH-E21x`／`SH-W21x`；與 contracts/error-codes.md 的碼清單一致（測試讀 contracts 檔案）；`SH-W212` 沒有被使用；不使用 006 的 `SH-E201`–`E209`、`SH-E299`
- [x] T007 [P] `UT/Cli/ConvertCommandLineTests.cs`：`convert <path> --out <dir>`；缺路徑、缺 `--out` → SH-E190；`--target` 可重複與逗號分隔、去重、依 claude、codex、antigravity 排序；`--target copilot`、`--target gemini` → SH-E190；`--ci` 等同 json；001 `validate` 參數解析不變（既有 `CommandLineParserTests` 不改）

### 實作

- [x] T008 `src/SkillHub.Domain/ErrorCodes.cs` 新增 SH-E210–E216、SH-W210、SH-W211、SH-W213–W215
- [x] T009 [P] `src/SkillHub.Domain/Conversion/TextNormalizer.cs`、`YamlScalar.cs`
- [x] T010 [P] `src/SkillHub.Domain/Conversion/`：`SkillSnapshot`、`ScriptFile`、`OutputFile`、`ManagedUnit`、`RenderResult`、`ITargetRenderer`
- [x] T011 `src/SkillHub.Cli/CommandLineParser.cs` 新增 `convert`（`CliCommand.Convert`、`Out`、`Targets`）；`ExitCodes.ConversionFailed = 20`；用法說明加入 convert

**Checkpoint**: `dotnet build SkillHub.sln` 0 警告；T004–T007 通過；001／003／006 既有測試全部通過

---

## Phase 2b: Foundational — `gemini` → `antigravity`（001 規格變更，0.75 人天）

**Purpose**: 001 的支援 CLI 改為 claude、codex、antigravity（不保留 `gemini`），001 契約、範例、樣本與 006 網頁一起更新（research R13）。完成後 `antigravity` 才能通過 001 驗證，US1 才能開始。

### 測試（先寫）

- [x] T012 [P] `UT`：001 單元測試的 `gemini` 改為 `antigravity`（`Domain/SkillFormatRules*Tests.cs`、`Domain/SkillDisplayReaderTests.cs`、`Cli/JsonReportWriterTests.cs`、`Cli/TextReportWriterPassTests.cs`、`TestSupport/TestDocs.cs`）；新增：`targets: [gemini]` → SH-E115，建議列出 `claude、codex、antigravity`；`min_cli: { gemini: "0.10" }` → 001 既有的「鍵不在 targets」錯誤
- [x] T013 [P] `IT`：001 樣本的 `targets`／`min_cli` 改名（`Fixtures/invalid/*`、`Fixtures/seed/*`、`Fixtures/valid/claude-gemini-only` 改名為 `claude-antigravity-only`）；`CliProcessTests`、`ExampleTests` 的預期值
- [x] T014 [P] `WC` 測試（Vitest）：`catalog/CatalogPage.test.tsx`、`CatalogPage.perf.test.tsx`、`catalog/filterSkills.test.ts`、`detail/DetailPage.test.tsx`、`test-data.ts`——篩選按鈕「Antigravity」、標籤顯示、`cli=antigravity` 篩選；`WIT/CatalogApiTests.cs`、`WIT/Support/TempSkillsRoot.cs`
- [x] T015 [P] `UT/Repository/NoGeminiTargetTests.cs`：`src/`、`examples/`、`tests/unit`、`tests/integration`、`specs/001-skill-format/contracts/`、`specs/006-web-ui/contracts/`、`specs/003-registry-ci-gate/contracts/` 中不分大小寫找不到 `gemini`（防止漏改；不掃描 research／tasks／qa-report 等歷史紀錄，也不掃描 `GEMINI.md` 等開發工具設定）。只掃描 git 追蹤的文字檔（`git ls-files`，不掃 `bin`／`obj`／`node_modules`／建置產物）。**負向測試例外**：含 `skillhub-allow-gemini` 標記的那一行不算（同一行註解，例如 `// skillhub-allow-gemini: 測試拒絕舊名`），用於 T007、T012、T039 等驗證 `gemini` 被拒絕的斷言；`NoGeminiTargetTests.cs` 本身整檔排除。測試另檢查：標記只出現在 `tests/` 之下（`src/`、`examples/`、`specs/` 不得使用）

### 實作

- [x] T016 `src/SkillHub.Domain/Model/CliTarget.cs`（`Gemini` → `Antigravity`，YAML 值 `antigravity`）、`src/SkillHub.Domain/Rules/SkillFormatRules.cs`（可用值與 SH-E115 建議文字）
- [x] T017 [P] 001 文件：`specs/001-skill-format/contracts/skill-format.md`、`error-codes.md`（SH-E115、SH-E120 範例）、`cli-validate.md`、`validation-result.schema.json`（列舉）、`data-model.md`；`examples/skill-format/full-example/SKILL.md`（`targets`、`min_cli.antigravity`，值依 T001）；`specs/001-skill-format/research.md` 末尾加一行變更註記（指向 002 research R13，不改寫原有內容）
- [x] T018 [P] 006：`WC/src/api/types.ts`（`CliTarget`）、`components/TargetTags.tsx`（顯示名稱 `Antigravity`）、`catalog/CatalogPage.tsx`（篩選按鈕）、`detail/DetailPage.tsx`、`docs/FormatDocPage.tsx`、`validate/templates.json`；`specs/006-web-ui/contracts/web-api.md`、`ui-pages.md`、`data-model.md`、`quickstart.md`；`specs/006-web-ui/research.md` 末尾變更註記
- [x] T019 [P] 003：`specs/003-registry-ci-gate/contracts/index.md`、`index.schema.json`（`cli` 列舉、`minCli` 的鍵）；`registry-files.md`（套件檔名範例改為 `pr-check-1.3.0-antigravity.zip`、`targets` 範例、SH-W304 範例改為 002 現行警告如 `codex：…`（SH-W213）或 `antigravity：…`（SH-W215））；`error-codes.md`（SH-E326 範例檔名、SH-W304 說明「例如 Gemini 腳本限制」改為「例如 codex AGENTS.md 不提供腳本、antigravity 超過預先載入上限」）。003 Phase B 尚未實作，只改文件
- [x] T020 交接（不改他人檔案）：`git grep -i gemini` 列出剩下的位置，依負責人整理清單給 PM 轉交——QA：`tests/acceptance/`（`AcceptanceScenariosTests.cs`、`ContractsAndNonFunctionalTests.cs`、`EdgeCasesAndErrorCodesTests.cs`、`WebUiAcceptanceTests.cs`）、001／006 `qa-report.md`（歷史紀錄，由 QA 決定是否註記）；UI/UX：`specs/006-web-ui/ui-spec.md`；PM：`docs/`（RFC-001、roadmap、product、`docs/design/006-redesign/*.html`）、006 `spec.md`

**Checkpoint**: `dotnet test SkillHub.sln` 中 Developer 的測試專案全部通過、`npm test` 全部通過、T015 通過。`SkillHub.AcceptanceTests` 中有 `gemini` 斷言的測試在 QA 更新前會失敗——**Phase 2b 的 PR 必須等 QA 的 `tests/acceptance/` 更新一起合併**，main 不得出現失敗的測試

---

## Phase 3: User Story 1 — 一份來源，產生三種 CLI 的輸出（P1）🎯 MVP（1.75 人天）

**Goal**: 合格的 Skill 轉成 Claude、Codex（原生＋`AGENTS.md` 區塊）、Antigravity 三種輸出；codex 與 antigravity 的 Agent Skill 逐位元相同；目標 CLI 會自動執行指令的語法被拒絕；輸出與快照一致。

**Independent Test**: 001 完整範例與 3 份種子樣本轉換到各自宣告的 CLI，100% 成功且與快照逐位元組相同（SC-001、quickstart §2）。

### 測試（先寫）

- [x] T021 [P] [US1] `UT/Domain/Conversion/ClaudeRendererTests.cs`：`SKILL.md`＝來源全文正規化（格式以外欄位、註解、引號寫法保留；沒有結尾換行就不加）；腳本位元組原樣、路徑 `/`、重複只一份；受管理單位 `.claude/skills/<name>/`（US1-AS2）
- [x] T022 [P] [US1] `UT/Domain/Conversion/AgentSkillRendererTests.cs`：描述資訊只有 `name`、`description`、`metadata.version`、`metadata.owner` 且順序固定，格式以外欄位與 `targets`／`min_cli`／`scripts` 不出現；YamlDotNet 解析回來的值與來源相同（`special-chars`）；指令內容原樣、補結尾換行；腳本放 `.agents/skills/<name>/`；`SKILL.md` > 24000 位元組且目標含 antigravity → SH-W215，只有 codex 時沒有（US1-AS4、FR-005、FR-006）
- [x] T023 [P] [US1] `UT/Domain/Conversion/AgentsMdBlockRendererTests.cs`：首尾標記含名稱、追溯註記（名稱、版本、「由 SkillHub 產生，請勿手動修改」）、不含腳本；有腳本 → SH-W213；區塊 > 32768 位元組 → SH-W214（US1-AS3、FR-006）
- [x] T024 [P] [US1] `UT/Domain/Conversion/SkillHubMarkerScannerTests.cs`：開始、結束標記、任何名稱、大小寫、空白變化都命中；`<!-- skill hub -->`、`skillhub:` 不在註解內不命中；說明與指令內容的行號正確（同 001 行號），多處全部列出 → SH-E213
- [x] T025 [P] [US1] `UT/Domain/Conversion/CliSyntaxScannerTests.cs`：contracts/cli-syntax.md 每一列（C1–C8）的命中與不命中——`` !` `` 在行首、行中、程式碼區塊內都命中；```` ```! ````、`~~~ !`、縮排的 ```` ```! ```` 命中，```` ```bash ```` 不命中；`hooks`、`allowed-tools` 以描述資訊鍵的行號回報；`$ARGUMENTS`、`$ARGUMENTS[0]`、`$1`、`${CLAUDE_SKILL_DIR}` 命中，`\$1.00`、`$x`（未宣告 `arguments`）不命中，宣告 `arguments: [issue]` 後 `$issue` 命中、`$issues` 不命中；同一規則多行合併一則、同一行只列一次；codex、antigravity 對同一樣本沒有任何命中（US1-AS6）
- [x] T026 [P] [US1] `UT/Application/Conversion/ConvertSkillsUseCaseTests.cs`（成功路徑，port 用假物件）：未指定 CLI → 宣告的全部 CLI；指定子集只輸出子集；codex＋antigravity → `.agents/skills/<name>/` 只產生一次、兩個 CLI 的檔案位元組相同、writer 收到的單位不重複（US1-AS5）；只轉 antigravity → 沒有 `AGENTS.md` 區塊；`claude-shell` 轉全部 CLI → 整份失敗、codex／antigravity 也不寫入（FR-008），只轉 codex,antigravity → 成功；`minCli` 只帶本次 CLI；001 警告（SH-W101）照樣列出；結果依路徑排序
- [x] T027 [P] [US1] `IT/ConvertSnapshotTests.cs`：`examples/skill-format/full-example` 與 `Fixtures/seed/*` 轉換到宣告的全部 CLI，輸出資料夾每個檔案與 `IT/Snapshots/convert/<樣本>/` 逐位元組相同、檔案清單相同（FR-012、SC-001）；快照不存在時測試失敗並把實際輸出寫到測試輸出資料夾供人工審查（不自動接受）
- [x] T028 [P] [US1] `IT/ConvertProcessTests.cs`：子程序執行 `skillhub convert`：結束碼 0、文字輸出列出每個 CLI 的檔案清單（US1-AS1）；`--target claude` 只有 Claude；`--target codex` 與 `--target antigravity` 兩次輸出的 `.agents/skills/<name>/` sha256 相同（SC-004）；`claude-shell` 樣本 `--target claude` 結束碼 20 且 SH-E212 含全部行號、`--target codex,antigravity` 結束碼 0

### 實作

- [x] T029 [P] [US1] `src/SkillHub.Domain/Conversion/ClaudeRenderer.cs`
- [x] T030 [P] [US1] `src/SkillHub.Domain/Conversion/AgentSkillRenderer.cs`、`AgentsMdBlockRenderer.cs`、`SkillHubMarkerScanner.cs`
- [x] T031 [P] [US1] `src/SkillHub.Domain/Conversion/CliSyntaxRules.cs`（contracts/cli-syntax.md 的資料表）、`CliSyntaxScanner.cs`
- [x] T032 [US1] `src/SkillHub.Application/Conversion/Ports/IScriptContentReader.cs`、`IConversionOutputWriter.cs`；`ConvertSkillsUseCase.cs`（成功路徑：locator → 001 `SkillValidator` → snapshot → 依目標語法檢查 → renderers〔Agent Skill 只執行一次〕→ 合併去重單位 → writer）、`ConversionReport.cs`
- [x] T033 [US1] `src/SkillHub.Infrastructure/Conversion/ScriptContentReader.cs`（async 讀位元組，符號連結讀目標內容）；暫時的簡單 writer（T042 換成原子寫入）
- [x] T034 [US1] `src/SkillHub.Cli/ConvertTextWriter.cs`；`CliApp` 接上 `convert`（文字輸出、結束碼 0／20）
- [x] T035 [US1] 產生並人工審查 `IT/Snapshots/convert/`（full-example、pr-check、log-redact、gherkin-to-tests），逐檔對照 contracts/output-formats.md 後 commit（快照變更都要在 PR 中審查，FR-012）

**Checkpoint**: T021–T028 通過；quickstart §2 手動演練結果與表格一致。US1 可單獨示範

---

## Phase 4: User Story 2 — 不合格或不支援時拒絕轉換，且不留下半成品（P1）（1.5 人天）

**Goal**: 001 失敗、未宣告 CLI、同名、目標 CLI 會執行指令的語法、輸出路徑不安全、寫入途中失敗，全部拒絕且輸出資料夾不變。

**Independent Test**: quickstart §3 每個情境在「空輸出資料夾」與「有舊輸出」兩種狀態下，執行前後資料夾雜湊相同（SC-003）。

### 測試（先寫）

- [x] T036 [P] [US2] `UT/Application/Conversion/ConvertFailureTests.cs`：001 失敗 → 001 錯誤清單、不呼叫 writer（US2-AS1）；未宣告 CLI → SH-E210 列出支援的 CLI（US2-AS2）；批次一份失敗其他照常、整體失敗（US2-AS4）；同名 → 全部同名 SH-E211、不呼叫 writer、不同名照常（US2-AS5）；同名在**所有通過 001 的 Skill** 之間比較，不受目標檢查與 `--target` 影響（A `[claude]`、B `[codex]` 同名，`--target claude` → A SH-E211、B SH-E210＋SH-E211，都不呼叫 writer；contracts/cli-convert.md 步驟 5）；讀腳本失敗 → SH-E216；SH-E212 → 不呼叫 writer
- [x] T037 [P] [US2] `UT/Infrastructure/Conversion/AtomicOutputWriterTests.cs`（`IOutputFileSystem` 假物件，在第 N 次建立／寫入／移動時丟例外，N 涵蓋每一步）：無舊輸出 → 失敗後沒有任何檔案；有舊輸出 → 失敗後位元組完全相同；成功 → 舊單位中這次沒有的檔案消失、其他 CLI 與其他 Skill 的檔案不動；只轉 antigravity 時 `.skillhub/agents-md/<name>.md`（codex 的單位）不動；任何情況都沒有 `.skillhub-staging` 殘留；輸出資料夾不存在時由第一次 `WriteAsync` 建立；寫入時清除最後修改時間超過 1 小時的 `.skillhub-staging/<id>`，未過期的（模擬另一程序執行中）不刪（假 `TimeProvider`）；暫存只在輸出資料夾內（不碰 `Path.GetTempPath()`）（FR-008、FR-011、US2-AS3）
- [x] T038 [P] [US2] `UT/Infrastructure/Conversion/OutputPathGuardTests.cs`：輸出是既有檔案、等於來源、在來源之下、經 `..` 指到來源內 → SH-E214；在來源的上層、名稱相近（`skills2` 對 `skills`）→ 通過；不存在的輸出資料夾以最近存在的上層解析；Windows 不分大小寫比較（Edge Cases）
- [x] T039 [P] [US2] `IT/ConvertAtomicityTests.cs`：quickstart §3 每一列（含 `claude-shell`、`claude-hooks` 轉 claude），兩種初始狀態，以 `DirectoryHash` 比對前後（SC-003）；`--out` 不存在且全部 Skill 失敗 → `--out` 不會被建立（FR-001）；`--out` 經符號連結指到來源內（`SymlinkFact`）
- [x] T040 [P] [US2] `IT/ConvertParityTests.cs`：`Fixtures/invalid/*` 每一份，`convert --ci` 的錯誤（碼、欄位、行號）與 `validate --ci` 完全相同（FR-001）；資料夾掃描找到的 Skill 清單與 `validate` 相同（FR-009）

### 實作

- [x] T041 [US2] `ConvertSkillsUseCase`：目標檢查、同名檢查、腳本讀取錯誤、輸出路徑檢查（呼叫 `IOutputPathGuard`）
- [x] T042 [P] [US2] `src/SkillHub.Infrastructure/Conversion/IOutputFileSystem.cs`、`PhysicalOutputFileSystem.cs`、`AtomicOutputWriter.cs`（research R8 步驟 1–5）；取代 T033 的簡單 writer
- [x] T043 [P] [US2] `src/SkillHub.Infrastructure/Conversion/OutputPathGuard.cs`（用 001 `PhysicalSkillFileSystem.TryResolveRealPath`）
- [x] T044 [US2] `CliApp`：不預先建立輸出資料夾（由 `AtomicOutputWriter.WriteAsync` 在第一份 Skill 寫入時建立，research R8 步驟 2）；SH-E214 時只輸出一筆結果

**Checkpoint**: T036–T040 通過；quickstart §3 手動演練與表格一致

---

## Phase 5: User Story 3 — 同樣輸入永遠得到同樣輸出，CI 可直接呼叫（P2）（0.5 人天）

**Goal**: 跨 OS、跨換行／BOM 變體輸出逐位元組相同；`--ci` 機器可讀；提供 `ConvertInMemory` 給 003。

**Independent Test**: quickstart §4、§5。

### 測試（先寫）

- [x] T045 [P] [US3] `IT/ConvertDeterminismTests.cs`：每個成功樣本產生 LF、CRLF、BOM＋CRLF 三種變體（測試中即時產生，不 commit CRLF 檔），各轉兩次，所有輸出 sha256 相同且等於快照（US3-AS1、AS2、SC-002；Linux 由 003 CI 執行同一測試）
- [x] T046 [P] [US3] `UT/Cli/ConvertJsonWriterTests.cs`：屬性名稱與必要欄位符合 `contracts/conversion-result.schema.json`（測試讀 schema 比對）；`cli` 只有 claude、codex、antigravity；UTF-8 無 BOM、結尾換行；`--ci` 與 `--format json` 只差 `mode`；路徑 `/`、排序固定；失敗時：未通過目標檢查（001 失敗、SH-E214、SH-E210）→ `targets` 為 `[]`；通過目標檢查後失敗（SH-E211–E213、SH-E215、SH-E216）→ `targets` 列出本次 CLI（含 `minCli`）且各自 `files` 為 `[]`；001 驗證失敗讀不到時 `name`／`version` 為 null（US3-AS3）
- [x] T047 [P] [US3] `UT/Application/Conversion/ConvertInMemoryTests.cs`：回傳與寫入磁碟版本相同的檔案清單與位元組；codex 與 antigravity 的 `.agents/skills/<name>/…` 位元組相同；不呼叫 writer；警告訊息以 `<cli>：` 開頭（給 003 的 SH-W304）

### 實作

- [x] T048 [US3] `src/SkillHub.Cli/ConvertJsonWriter.cs`；`CliApp` 支援 `--format json`、`--ci`
- [x] T049 [US3] `ConvertSkillsUseCase.ConvertInMemory`（data-model §3）

**Checkpoint**: T045–T047 通過；所有 User Story 可獨立運作

---

## Phase 6: Polish & Cross-Cutting Concerns（1.0 人天）

- [ ] T050 [P] `UT/Architecture/ConversionArchitectureTests.cs`：`SkillHub.Domain.Conversion` 不參考 System.IO 檔案 API；既有 `NoScriptExecutionTests`、`LayerDependencyTests` 涵蓋新程式碼並通過；Conversion 相關原始碼沒有 `HttpClient`、`Process`、`Path.GetTempPath`（FR-011）
- [ ] T051 [P] `IT/ConvertPerformanceTests.cs`：單一 Skill 轉三種 CLI（子程序）≤ 2 秒（SC-005）
- [ ] T052 [P] `IT/ConvertLoggingTests.cs`：`--verbose` 的 stderr 不含指令內容與腳本內容；stdout 只有結果
- [ ] T053 [P] `README.md` 新增 `skillhub convert` 用法（連到 quickstart）
- [ ] T054 依 quickstart §1–§6 從頭演練一次，結果寫進開發回報；§7 實機標示「未測」或記錄實測結果（Claude Code、Codex CLI、Antigravity CLI；含 Antigravity 是否接受 `metadata`）
- [ ] T055 FR-014：`specs/002-format-converter/guide/cli-outputs.md`（各 CLI 會得到什麼、**Codex 與 Antigravity 共用同一份輸出**、Codex `AGENTS.md` 備援、Claude 會執行指令與替換的語法及轉換時的處理、輸出配置）＋`guide/full-example-output/`（001 完整範例三種輸出）；連結 001 `contracts/skill-format.md`（單向，不改 001 的格式說明本文）；`IT/GuideExampleTests.cs` 檢查 `full-example-output/` 與快照相同，避免文件過期
- [ ] T056 回寫 `research.md`：實際查證日期與結果、與 plan 不同的取捨

---

## Dependencies & Execution Order

```text
Phase 1 Setup ─▶ Phase 2a ─▶ Phase 2b ─▶ Phase 3 US1 ─┬─▶ Phase 4 US2 ─┐
                                                      └─▶ Phase 5 US3 ─┴─▶ Phase 6 Polish
```

- Phase 2b 依賴 2a 只因為兩者都改 `ErrorCodes`／`CliApp` 附近的檔案；若由兩個人做，2a 與 2b 可平行（不同檔案）。
- Phase 2b 的合併需要 QA 同時更新 `tests/acceptance/`（T020 交接）。
- US2 依賴 US1 的 use case 與 renderer（失敗路徑要有成功路徑可比較）；US3 依賴 US1 的輸出。US2 與 US3 可平行。
- 003 Phase B 的 T084、T091 依賴本功能 T049（`ConvertInMemory`）與 T035（快照）。

### 每個 Phase 內

- 測試 → Domain → Application → Infrastructure → CLI。
- 每個測試任務先確認失敗（紅燈）再實作。

### 平行機會

- Phase 1：T002、T003。
- Phase 2a：T004–T007 測試；T009、T010。
- Phase 2b：T012–T015 測試；T017–T019 文件與前端。
- Phase 3：T021–T028 測試全部平行；T029–T031 renderer 與掃描器平行。
- Phase 4：T036–T040；T042、T043。
- Phase 5：T045–T047。

## Parallel Example: User Story 1

```text
Task: "ClaudeRendererTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/ClaudeRendererTests.cs"
Task: "AgentSkillRendererTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/AgentSkillRendererTests.cs"
Task: "AgentsMdBlockRendererTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/AgentsMdBlockRendererTests.cs"
Task: "CliSyntaxScannerTests in tests/unit/SkillHub.UnitTests/Domain/Conversion/CliSyntaxScannerTests.cs"
```

## Implementation Strategy

### MVP（US1）

1. Phase 1 → Phase 2a → Phase 2b → Phase 3。
2. **停下驗證**：quickstart §2 樣本 100% 與快照一致。
3. 此時 003 Phase B 可以開始接 `ConvertInMemory`（T049 在 Phase 5；若 003 需要提早，T049 可提前到 US1 之後，約 0.25 人天）。

### 增量交付

1. Phase 2b → 001／006 改名先合併（與 QA 驗收測試一起），其他功能不必等 002 完成就能使用 `antigravity`。
2. US1 → 示範。
3. US2 → 失敗與原子寫入。
4. US3 → CI 與 003 介面。
5. Polish → FR-014 文件 → QA #8。

### 估時

| Phase | 任務 | 數量 | 人天 | 12-07 版 |
| --- | --- | --- | --- | --- |
| 1 Setup | T001–T003 | 3 | 0.5 | 0.5 |
| 2a Foundational | T004–T011 | 8 | 0.75 | 1.0 |
| 2b gemini → antigravity | T012–T020 | 9 | 0.75 | — |
| 3 US1 | T021–T035 | 15 | 1.75 | 2.0 |
| 4 US2 | T036–T044 | 9 | 1.5 | 1.5 |
| 5 US3 | T045–T049 | 5 | 0.5 | 0.5 |
| 6 Polish | T050–T056 | 7 | 1.0 | 1.0 |
| **合計** | | **56** | **6.75** | **6.5** |

- 測試任務 27 項（T004–T007、T012–T015、T021–T028、T036–T040、T045–T047、T050–T052），實作、樣本、文件與交接 29 項。
- 與 12-07 版相比：
  - 減少約 0.75：不再輸出 TOML（TOML 跳脫與 Tomlyn 驗證 0.25、Gemini renderer 0.25、Gemini 語法掃描與腳本警告 0.25）。
  - 增加約 1.0：001／006／003 的 `gemini` → `antigravity`（0.75：程式改動小，但牽涉約 53 個檔案，含前端與測試樣本）；Claude 語法檢查（取代 Gemini 掃描，規則較多，約 +0.1）與 codex／antigravity 共用輸出（約 +0.15）。
- 不含 QA（`tests/acceptance/` 更新、SC-006 實機）、UI/UX（`ui-spec.md`）、PM（`docs/`）的工時。
- RFC-001 §8 與 roadmap F02 原估 3 人天，差異原因見 12-07 版（QA 第 1 輪補的需求）加上本次跨功能改名。

## Notes

- [P]＝不同檔案、沒有相依；[Story]＝對應 spec User Story。
- 快照只在人工審查後更新；測試不會自動接受新輸出。
- 沒有實際執行過的測試，在任何回報中都不寫「通過」；SC-006 實機在 CLI 未安裝時一律「未測」。
