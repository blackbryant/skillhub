# QA 驗收報告：002-format-converter（格式轉換器：Claude / Codex / Antigravity）

| 項目 | 內容 |
| --- | --- |
| 功能目錄 | `specs/002-format-converter/` |
| 受測版本 | `origin/developer` @ `137a22d`（含 `bb5acf2` 002 polish 與 `10515a0` 文件同步，已合併至 `qa` 分支） |
| 測試日期 | 2026-12-09 |
| 測試環境 | Windows 11 x64（未啟用開發人員模式；Git `core.autocrlf=true`）、.NET SDK `8.0.428`（`%LOCALAPPDATA%\Microsoft\dotnet8`）、`dotnet test SkillHub.sln -c Release` |
| 結論 | **Conditional Go**（0 項 Critical／High；產品程式碼 0 缺陷；US1–US3 14/14 驗收情境全數通過；附帶 1 項 Developer 整合測試缺陷 `BUG-002-01` 須於合併 `main` 前修正以免阻塞 `windows-latest` CI） |

---

## 1. 驗收條件追溯（spec.md → 測試）

> 證據紀律：僅將本次實際執行通過的項目記為「通過」；未於本機執行或受環境限制略過者，一律誠實標記為「未測」並註明原因與補測環境。

| 來源 | 情境 / 需求 | 測試（檔案::測試名稱） | 狀態 | 證據 |
| --- | --- | --- | --- | --- |
| US1-AS1 | 宣告支援 claude/codex/antigravity 之 Skill 轉換至全部 CLI，輸出 3 種結果與檔案清單、結束碼 0 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US1_AS1_SC001_FullExampleAndSeeds_ConvertAllDeclaredTargetsAndMatchSnapshots` | 通過 | 4 組樣本（`full-example`＋3 份種子）全數通過，與 `Snapshots/convert/*` 逐位元組相符 |
| US1-AS2 | 只指定轉換到 Claude，保留指令內容、描述資訊（含額外欄位）與附帶腳本 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US1_AS2_ClaudeTargetOnly_PreservesBodyExtraFieldsAndScriptsNormalized` | 通過 | 僅產出 `.claude/skills/...`，額外欄位與註解保留、腳本逐位元組相同 |
| US1-AS3 | 轉換到 Codex 產出原生 Skill 與 `AGENTS.md` 標記區塊，有腳本時顯示 `SH-W213` | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US1_AS3_CodexTarget_OutputsNativeSkillAndAgentsMdBlockWithScriptWarning` | 通過 | `.agents/skills/` 與 `.skillhub/agents-md/` 皆產出，首尾標記含名稱，有腳本報 `SH-W213`、無腳本不報 |
| US1-AS4 | 轉換到 Antigravity 產出 project 範圍 Skill 與附帶腳本，不產出 `AGENTS.md` 區塊 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US1_AS4_AntigravityTarget_OutputsProjectSkillAndScriptsWithoutAgentsMd` | 通過 | 僅產出 `.agents/skills/pr-check/{SKILL.md,scripts/check.ps1}`，不發 `SH-W213` |
| US1-AS5 | 同時宣告 codex 與 antigravity 時共用 `.agents/skills/<name>/` 逐位元相同 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US1_AS5_SC004_CodexAndAntigravity_SharedAgentSkillOutputIsByteIdentical` | 通過 | `--target codex`、`--target antigravity`、`--target codex,antigravity` 三者 `.agents/skills/pr-check/` 逐位元組相同 |
| US1-AS6 | 含目標 CLI 會自動執行指令之語法或欄位時，對該 CLI 失敗並指出來源行號，其他 CLI 不受影響 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US1_AS6_SC004_ClaudeAutoExecSyntaxAndHooks_RejectedForClaudeOnlyWithAllLineNumbers` | 通過 | `claude-shell`（行 10/12/15/18）與 `claude-hooks`（`hooks` 行 7）轉 `claude` 報 `SH-E212`、exit 20；轉 `codex,antigravity` exit 0 |
| US2-AS1 | 格式驗證失敗之 Skill 拒絕轉換，顯示與 001 相同錯誤清單且不產生輸出 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US2_AS1_SC003_AllInvalid001Fixtures_MatchValidateErrorsAndLeaveOutputUntouched` | 通過 | `Fixtures/invalid/*` 全數 16 案例 exit 20，`(code,field,line)` 與 `validate --ci` 100% 一致，空輸出不建夾、舊輸出不變 |
| US2-AS2 | 指定未宣告支援之 CLI 失敗，列出該 Skill 支援的 CLI | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US2_AS2_SC003_UndeclaredTarget_FailsWithSH_E210AndListsSupportedCli` | 通過 | `log-redact --target codex` 報 `SH-E210`（列 `claude`、`antigravity`）；批次下其他 2 份照常輸出 |
| US2-AS3 | 轉換途中失敗時全有或全無：無舊輸出不留檔、有舊輸出維持原狀且不留暫存 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US2_AS3_SC003_AllOrNothing_PreservesExistingOnFailureAndReplacesOnlyTargetedUnitOnSuccess` | 通過 | 實測語法失敗與 Windows 鎖檔觸發 `SH-E215`：舊輸出 SHA-256 100% 不變、無 `.skillhub-staging` 殘留 |
| US2-AS4 | 資料夾 3 份中 1 份格式錯誤：另 2 份照常輸出、整體失敗 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US2_AS4_SC003_MixedBatch_ValidSkillsOutputWhileInvalidFailsExit20` | 通過 | `mixed-batch` 2 成功 1 失敗（`SH-E110`），整體 exit 20 |
| US2-AS5 | 資料夾 2 份同名＋1 份不同名：2 份同名皆失敗不輸出、不同名照常輸出 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US2_AS5_SC003_DuplicateSkillNames_BothFailNoOutputUniqueSucceedsAndCombinedWithE210` | 通過 | `duplicate-names` 兩份 `same-name` 報 `SH-E211`、`unique-name` 輸出；另驗證 `SH-E210+SH-E211` 併報 |
| US3-AS1 | 同一份 Skill 連續轉換兩次，檔案清單與內容完全相同 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US3_AS1_SC002_RepeatedConversionsAreByteIdenticalWithNoVolatileMetadata` | 通過 | 兩次輸出所有檔案逐位元組相同，且無絕對路徑／主機名稱 |
| US3-AS2 | LF、CRLF、UTF-8 BOM＋CRLF 來源轉換輸出完全相同 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US3_AS2_SC002_LfCrlfBomVariantsAndDeepBinaryScripts_ProduceIdenticalOutputs` | 通過 | 3 種變體輸出逐位元組相同（UTF-8 無 BOM、LF）；`deep-scripts` 二進位／Big5 腳本原樣複製 |
| US3-AS3 | CI 機器可讀模式回傳來源路徑、名稱、版本、各 CLI 檔案清單、警告與錯誤，成功／失敗不同結束碼 | `tests/acceptance/SkillHub.AcceptanceTests/FormatConverterAcceptanceTests.cs::Conv_US3_AS3_CiAndJsonModes_ConformToSchemaAndOnlyDifferByMode` | 通過 | `--ci` 與 `--format json` 僅差 `mode`，符合 `conversion-result.schema.json`，成功 exit 0、失敗 exit 20 |
| FR-001 | 只接受通過 001 驗證的 Skill，錯誤清單同源 | 同 `Conv_US2_AS1_SC003_AllInvalid001Fixtures_MatchValidateErrorsAndLeaveOutputUntouched` | 通過 | `Fixtures/invalid/*` 與 `validate --ci` 100% 同源 |
| FR-002 | 支援 claude/codex/antigravity、多目標、預設全目標、未宣告報 `SH-E210`、未知 CLI 報 `SH-E190` | `Conv_US1_AS1`、`Conv_US2_AS2`、`Conv_EdgeCase_CliArguments_InvalidOrRemovedTarget_FailsSH_E190Exit64` | 通過 | 包含驗證已移除舊名於 `--target` 報 `SH-E190`（exit 64）與 frontmatter 報 `SH-E115`/`SH-E116` |
| FR-003 | Claude 輸出格式、額外欄位保留、文字正規化、命中 FR-005a 拒絕 | `Conv_US1_AS2`、`Conv_US1_AS6`、`Conv_FR005a_SC004_ClaudePlaceholdersAndAllowedTools_PreservedWithWarningsForClaudeOnly` | 通過 | 完整驗證 |
| FR-004 | Codex 原生 Skill（標準欄位固定順序）＋`AGENTS.md` 標記區塊＋腳本警告＋標記衝突拒絕 | `Conv_US1_AS3`、`Conv_EdgeCase_CodexMarkerConflict_SH_E213ListsAllLinesAndOnlyAffectsCodex` | 通過 | 完整驗證 |
| FR-005 | Antigravity 輸出格式與 Codex 原生 Skill 逐位元相同 | `Conv_US1_AS4`、`Conv_US1_AS5` | 通過 | 完整驗證 |
| FR-005a | 自動執行語法拒絕（`SH-E212`）與參數／自動放行工具保留＋警告（`SH-W210`/`SH-W211`），僅檢查目標 CLI | `Conv_US1_AS6`、`Conv_FR005a_SC004_ClaudePlaceholdersAndAllowedTools_PreservedWithWarningsForClaudeOnly` | 通過 | 註：Developer 整合測試 `ConvertProcessTests.Claude_placeholders_are_kept_with_warnings` 有 CRLF 比對缺陷（`BUG-002-01`），但產品行為本身通過 QA 驗收 |
| FR-006 | 輸出可追溯來源（Codex 區塊註明名稱、版本與勿手動修改；Skill frontmatter 含名稱版本） | `Conv_US1_AS1`、`Conv_US1_AS3` | 通過 | 完整驗證 |
| FR-007 | 跨時跨機可重現、UTF-8 無 BOM、LF、無變動資訊、附帶腳本原樣複製 | `Conv_US3_AS1`、`Conv_US3_AS2` | 通過 | Windows 本機實測通過（Linux 端於 CI 補測，見 SC-002） |
| FR-008 | 單一 Skill 全有或全無、保留舊輸出、結束時清除所有暫存 | `Conv_US2_AS3` | 通過 | 含 Windows 鎖檔實測 `SH-E215` 回滾 |
| FR-009 | 單一與資料夾掃描與 001 一致、同名全失敗、單份失敗不影響他份 | `Conv_US2_AS4`、`Conv_US2_AS5`、`Conv_EdgeCase_DirectoryScanParityWith001_ExcludedDirsEmptyAndMissing` | 通過 | 略過 `.git`/`bin`/`obj`/`node_modules`，空夾 `SH-E106`，不存在 `SH-E101` |
| FR-010 | 文字與 JSON 輸出含必要欄位、固定排序、`/ `路徑、帶出 001 警告與 `minCli`、不同結束碼 | `Conv_US1_AS1`、`Conv_US3_AS3` | 通過 | 文字與 JSON `(code,field,line)` 100% 一致 |
| FR-011 | 不執行腳本、不連網、不寫輸出資料夾外、拒絕 `--out` 在來源內或既有檔案 | `Conv_EdgeCase_OutputPathGuards_InsideSourceOrExistingFile_FailsSH_E214`、`Conv_FR011_Security_NeverExecutesScriptsAndVerboseNeverLeaksBody` | 通過 | canary 腳本未執行、verbose 不外洩內文、`SH-E214` 攔截 4 種路徑 |
| FR-012 | 每種 CLI 輸出以快照鎖定 | `Conv_US1_AS1`、`SkillHub.IntegrationTests::ConvertSnapshotTests` | 通過 | 4 份快照逐位元組比對通過 |
| FR-013 | 本機與 CI 共用 `skillhub convert` 指令 | `Conv_US3_AS3` | 通過 | 完整驗證 |
| FR-014 | 002 輸出說明與完整範例三種輸出，與 001 格式說明雙向連結 | `Conv_FR014_AuthorGuideAndExampleOutputsExistAndMatchConversion` | 通過 | `guide/cli-outputs.md` 與 `001/contracts/skill-format.md` 互相連結，範例輸出逐位元組一致 |
| SC-001 | 完整範例＋3 份種子 100% 成功且逐位元組符合快照 | `Conv_US1_AS1_SC001_FullExampleAndSeeds_ConvertAllDeclaredTargetsAndMatchSnapshots` | 通過 | 4/4 通過 |
| SC-002 | Windows 與 Linux 各轉換兩次（含 CRLF/BOM）雜湊 100% 相同 | `Conv_US3_AS1`、`Conv_US3_AS2` | 未測（部分） | **Windows 通過**；**Linux 未測**（本機為 Windows 11，須由 `ci.yml` `ubuntu-latest` 補測） |
| SC-003 | 所有指定失敗案例 100% 失敗且不變動輸出資料夾 | `Conv_US2_AS1`～`AS5`、`Conv_US1_AS6`、`Conv_EdgeCase_CodexMarkerConflict`、`Conv_EdgeCase_OutputPathGuards` | 通過 | 含空輸出與預放舊輸出兩種初始狀態 |
| SC-004 | codex/antigravity 共用輸出逐位元相同；自動執行語法 100% 拒絕；佔位符 100% 保留＋警告 | `Conv_US1_AS5`、`Conv_US1_AS6`、`Conv_FR005a` | 通過 | 全部驗證通過 |
| SC-005 | 單一 Skill 轉三種 CLI ≤ 2 秒 | `Conv_SC005_SingleSkillThreeTargetsPerformance_MedianUnderTwoSeconds` | 通過 | 實測 3 次：244 / 266 / 244 ms，中位數 **244 ms**（< 2000 ms） |
| SC-006 | 實機 Claude Code / Codex CLI / Antigravity CLI 載入與呼叫 | — | 未測 | 依 PM 2026-12-09 指示暫不執行實機測試（spec 明定不阻擋 Go） |

---

## 2. 契約測試（contracts/）

| 契約 | 項目 | 狀態 | 備註 |
| --- | --- | --- | --- |
| `cli-convert.md` | 語法、預設全目標、`--target` 重複與逗號分隔、處理順序（含 `SH-E210`+`SH-E211` 併報）、文字與 JSON 一致 | 通過 | 由 `FormatConverterAcceptanceTests` 黑箱實測 |
| `output-formats.md` | 受管理單位整份替換、三種 CLI 輸出格式、YAML 鍵順序與跳脫、`AGENTS.md` 標記與追溯、`minCli` 不寫入輸出檔 | 通過 | 含 `extra-fields`、`special-chars`、`deep-scripts`、`full-example` |
| `cli-syntax.md` | C1（`` !` ``）、C2（```` ```! ````）、C3（`hooks`）拒絕 `SH-E212`；C4–C7（參數與變數）警告 `SH-W210`；C8（`allowed-tools`）警告 `SH-W211`；codex/antigravity 無規則 | 通過 | 確認 `\$1.00` 與 `$issues` 不誤報 |
| `error-codes.md` | `SH-E210`～`SH-E215`、`SH-W210`/`W211`/`W213`/`W214`/`W215`、`SH-E190`（exit 64）、結束碼 `0`/`20`/`64` | 通過 | `SH-E216`（驗證後讀檔瞬間失敗）與 `SH-E199`（exit 70 非預期內部錯誤）屬競態／防衛路徑，黑箱 CLI 未觸發（標記「未測」，`SH-E216` 已由單元測試涵蓋） |
| `conversion-result.schema.json` | JSON 頂層與巢狀必填欄位、型別、`mode` 差異、UTF-8 無 BOM、結尾 LF、無 ANSI 色碼 | 通過 | 由 `Conv_US3_AS3` 實測 |

---

## 3. 邊界與負面測試

| 情境（來自 spec.md Edge Cases 或 QA 補充） | 狀態 | 備註 |
| --- | --- | --- |
| Codex 標記衝突（description 行 4 與 body 行 11，含大小寫變化） | 通過 | 僅 `--target codex` 報 `SH-E213`，`claude,antigravity` 成功 |
| `--out` 等於來源、在來源子目錄、經 `..` 解析回來源內、既有一般檔案 | 通過 | 全數報 `SH-E214`（欄位 `（檔案）`、行 0），不轉任何 Skill |
| `--out` 經符號連結指向來源內 | 未測 | Windows 未開開發人員模式略過（`ConvertAtomicityTests` SKIP，須於 Linux CI 驗證） |
| 附帶腳本為指向 Skill 內部之合法符號連結（應複製目標內容為一般檔案） | 未測 | Windows 未開開發人員模式略過（`Conv_EdgeCase_SymlinkScriptInsideSkill_CopiesTargetContentAsRegularFile` SKIP，須於 Linux CI 驗證） |
| 附帶腳本為二進位（`tool.bin`）、非 UTF-8（`big5.ps1`）、深層目錄與 `\`/`/` 重複宣告 | 通過 | 位元組原樣保留、去重＋`SH-W103`、輸出路徑統一 `/` |
| Antigravity > 24,000B（`SH-W215`）與 Codex `AGENTS.md` > 32,768B（`SH-W214`） | 通過 | 各自僅對對應 CLI 發出警告 |
| 移除舊 CLI 名稱於 `--target` 與 `SKILL.md` frontmatter | 通過 | `--target` 報 `SH-E190`（exit 64）；`targets`/`min_cli` 報 `SH-E115`/`SH-E116`（建議列 `antigravity`） |
| 既有 001／006 驗收測試 11 筆（26 處）更新為 `antigravity` | 通過 | 原本 11 筆失敗全數轉為通過（59 通過 / 0 失敗 / 1 略過） |

---

## 4. 非功能驗證

| 類別 | 要求（spec SC / 非功能需求） | 量測結果 | 狀態 |
| --- | --- | --- | --- |
| 效能 | `SC-005`：單一 Skill 轉換三種 CLI ≤ 2 秒 | 244 / 266 / 244 ms，中位數 **244 ms** | 通過 |
| 資安 | `FR-011`：不執行附帶腳本、`--verbose` 不外洩指令內文 | canary `.ps1`/`.cmd` 未建立目標檔；哨兵字串未出現於 `stdout`/`stderr` | 通過 |
| 相容／跨功能回歸 | `dotnet test SkillHub.sln -c Release` 全專案 | Unit 807/0/0、Integration 128/**1**/4、Web.Integration 134/0/1、Registry.Integration 42/0/0、Acceptance 86/0/2 | **1 失敗（`BUG-002-01`）** |

---

## 5. 缺陷

| ID | 標題 | 嚴重度 | 重現步驟 | 預期 | 實際 | 狀態 |
| --- | --- | --- | --- | --- | --- | --- |
| `BUG-002-01` | Windows `core.autocrlf=true` 檢出下，`ConvertProcessTests.Claude_placeholders_are_kept_with_warnings` 比對原始 CRLF 與轉換後 LF 導致失敗 | Medium（阻塞 `windows-latest` CI 合併閘門） | 1. 於 Windows（Git 預設 `core.autocrlf=true`）乾淨檢出或合併 `origin/developer` @ `137a22d`（`Fixtures/convert/claude-placeholders/SKILL.md` 不在 `.gitattributes` `-text` 清單，檢出為 CRLF）。<br>2. 執行 `dotnet test SkillHub.sln -c Release`。 | 依 FR-007 轉換器輸出為 LF；測試應比對正規化（LF）後的預期內容，測試通過（exit 0）。 | `SkillHub.IntegrationTests.ConvertProcessTests.Claude_placeholders_are_kept_with_warnings`（`ConvertProcessTests.cs:92-94`）失敗：`Assert.Equal` 位置 3 預期 `[..., 45, 45, 13, 10, ...]`（CRLF），實際 `[..., 45, 45, 10, ...]`（LF）。 | Open（交 Developer 修正） |

> 另註（工作樹環境提醒，非產品缺陷）：本機既有 Windows worktree 在合併 002 新增的 `.gitattributes`（`*.ps1 -text`、`*.sh -text`）後，先前已檢出且未變更的 4 個腳本檔（含 `examples/skill-format/full-example/scripts/check.ps1`、`Fixtures/seed/pr-check/scripts/check.ps1`）會保留舊的 CRLF 檢出狀態，導致快照比對差 2 bytes；重新由 git index 檢出後即恢復與 repo blob 一致的 LF。乾淨 clone / CI 不受此影響。

---

## 6. 放行判斷

- **驗收情境**：US1–US3 通過 **14 / 14**，失敗 **0**，未測 **0**。
- **未解決 Critical / High**：**0**。
- **未解決 Medium**：**1**（`BUG-002-01`，屬 Developer 整合測試跨平台換行假設瑕疵，非產品功能缺陷，但會導致 GitHub Actions `build-test (windows-latest)` 失敗）。
- **已知未測項目與緩解**：
  1. `SC-002` Linux 端雜湊一致與 7 項符號連結測試（本機 Windows 未啟用開發人員模式略過）：於 `ci.yml` 的 `ubuntu-latest` 與 `windows-latest`（0 skipped 閘門）補測確認。
  2. `SC-006` 實機三種 AI CLI 載入與呼叫（含 Antigravity `metadata` 確認）：依 PM 指示暫不執行，留待實機環境補測。
  3. `SH-E216`（驗證後瞬間讀檔失敗）與 `SH-E199`（exit 70 內部例外）：黑箱 CLI 未觸發；`SH-E216` 已由單元測試驗證。
- **放行建議**：**Conditional Go** — 產品實作與 QA 86 項黑箱驗收測試（001＋006＋002）全數通過；請 Developer 修正 `BUG-002-01`（`ConvertProcessTests.cs:92-94` 正規化預期來源為 LF）並與 QA 的 `tests/acceptance/` 更新一起併入 `002-format-converter` / `main`，通過 GitHub Actions 雙 OS CI 後即正式放行。
