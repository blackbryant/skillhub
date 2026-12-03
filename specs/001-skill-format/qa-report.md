# QA 驗收報告：統一 Skill 格式與格式驗證（001-skill-format）

| 項目 | 內容 |
| --- | --- |
| 功能目錄 | `specs/001-skill-format/` |
| 受測版本 | `main` @ `ff118b5`（已合併至 `qa` 分支執行驗收） |
| 測試日期 | 2026-12-03 |
| 測試環境 | Windows 11 (win-x64) / .NET SDK `8.0.427`（由 `global.json` 鎖定）/ .NET Runtime `8.0.33` / Gemini CLI (agy) |
| 結論 | **Conditional Go（放行，對應 `VERIFY: GO`；附 1 項已知環境未測風險待 003 Linux CI 補跑）** |

> 驗收原則：所有驗收測試（`tests/acceptance/SkillHub.AcceptanceTests/`）皆依據 `spec.md` 與 `contracts/` 獨立撰寫，以黑箱子程序呼叫建置後的 `src/SkillHub.Cli/bin/Release/net8.0/skillhub.dll` 執行；**未修改 `src/` 或任何 Developer 權責檔案**。凡未實際執行者（含因 Windows 未開開發人員模式而略過之實體符號連結測試、`SH-E199` 內部例外、試用期指標 `SC-004`/`SC-006`）均如實標記「未測」，絕不寫「通過」。

---

## 0. 實測指令與執行摘要

| 項目 | 實測指令 | 結果 |
| --- | --- | --- |
| SDK 鎖定 | `dotnet --version`（於 repo 根目錄） | `8.0.427`（符合 `global.json` 與 Constitution §IV） |
| 建置（Release） | `dotnet build SkillHub.sln -c Release` | 成功，**0 警告、0 錯誤**（6.20 秒） |
| 單元測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.UnitTests`） | **168 通過、0 失敗、0 略過**（156 ms） |
| 整合測試 | `dotnet test SkillHub.sln -c Release --no-build`（`SkillHub.IntegrationTests`） | **35 通過、0 失敗、3 略過**（3 項為 Windows 符號連結權限限制） |
| **QA 黑箱驗收測試** | `dotnet test tests/acceptance/SkillHub.AcceptanceTests/SkillHub.AcceptanceTests.csproj -c Release` | **50 通過、0 失敗、1 略過**（25 秒；1 項為 Windows 符號連結權限限制） |
| `quickstart.md` §2 | `dotnet .../skillhub.dll validate .../Fixtures/seed` | 3/3 `PASS`，`exit=0` |
| `quickstart.md` §3 | `dotnet .../skillhub.dll validate examples/skill-format/full-example` | 1/1 `PASS`，`exit=0` |
| `quickstart.md` §4 | `dotnet .../skillhub.dll validate .../Fixtures/invalid/three-errors` | `FAIL`，一次列出 `SH-E111`、`SH-E112`、`SH-E114`，`exit=10` |
| `quickstart.md` §5 | `validate .../Fixtures --format json` vs `--ci` | 兩者皆 `exit=10`，去除 `mode` 後逐位元組 `IDENTICAL=True` |
| `quickstart.md` §6 | `dotnet .../skillhub.dll validate`（缺路徑） | stderr 輸出 `SH-E190` 與用法，`exit=64` |
| `quickstart.md` §7 | `Measure-Command { dotnet .../skillhub.dll validate examples/skill-format/full-example }` | **433.6 ms**（< 1,000 ms） |

---

## 1. 驗收條件追溯（spec.md → 測試）

每一條 Acceptance Scenario、FR 與 SC 均列於下表。

| 來源 | 情境 / 需求 | 測試（檔案::測試名稱） | 狀態 | 證據 |
| --- | --- | --- | --- | --- |
| US1-AS1 | 齊全必填資訊與非空白指令內容 → 通過並列出名稱、版本、負責人、支援 CLI | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US1_AS1_ValidRequiredFieldsAndNonBlankBody_PassesAndListsMetadata` | 通過 | `exit=0`，文字與 JSON 均列出完整中繼資料 |
| US1-AS2 | 僅宣告支援 Claude 和 Gemini → 通過且清單僅此兩項 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US1_AS2_ClaudeAndGeminiOnly_PassesWithExactTwoTargets` | 通過 | `exit=0`，`targets=["claude","gemini"]` |
| US1-AS3 | 附帶腳本均位於 Skill 資料夾內 → 通過並列出腳本清單 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US1_AS3_AttachedScriptsInsideSkillFolder_PassesAndListsScripts` | 通過 | `exit=0`，文字與 JSON 均列出 `scripts/check.ps1`、`scripts/sub/lint.sh` |
| US2-AS1 | 負責人填個人帳號 `@alice` → 失敗並指出必須是 GitHub 團隊 `@<組織>/<團隊>` | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US2_AS1_PersonalAccountOwner_FailsWithTeamRequirement` | 通過 | `exit=10`，`SH-E114`、`owner`、第 5 行，含團隊格式建議 |
| US2-AS2 | 缺少「負責人」→ 失敗並指出缺少欄位與描述資訊區塊行號 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US2_AS2_MissingOwner_FailsWithOwnerFieldAndFrontmatterLine` | 通過 | `exit=10`，`SH-E110`、`owner`、第 1 行，訊息含「負責人」 |
| US2-AS3 | 版本寫成 `1.2` → 失敗並指出版本欄位、行號與「主版號.次版號.修訂號」 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US2_AS3_ShortVersion1Point2_FailsWithSemverFormatHint` | 通過 | `exit=10`，`SH-E112`、`version`、第 3 行 |
| US2-AS4 | 同時有 3+ 個錯誤 → 一次全部列出，不中斷於第一個 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US2_AS4_ThreeSimultaneousErrors_ListsAllErrorsAtOnceIncludingEmptyBody` | 通過 | `exit=10`，一次列出 `SH-E111`、`SH-E112`、`SH-E114`、`SH-E105` 並依序排序；`QS4` 同步確認 |
| US2-AS5 | 宣告支援 `copilot` → 失敗並列出可用值 claude、codex、gemini | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US2_AS5_UnknownTargetCopilot_FailsListingSupportedCliValues` | 通過 | `exit=10`，`SH-E115`、`targets[1]`、第 6 行，建議含三種 CLI |
| US2-AS6 | 腳本路徑越界或檔案不存在 → 失敗並指出是哪一個腳本 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US2_AS6_ScriptOutsideOrMissing_FailsIdentifyingOffendingScripts` | 通過 | `exit=10`，`SH-E118`（`../outside.ps1`）與 `SH-E119`（`scripts/not-found.ps1`） |
| US3-AS1 | 同一份 Skill 以一般模式與 CI 呼叫模式驗證 → 結果與錯誤清單一致 | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US3_AS1_NormalAndCiModesProduceIdenticalResultsAndErrors` | 通過 | `--format json` 與 `--ci` 除 `mode` 外逐位元組相同；文字 `(code,field,line)` 與 JSON 一致；`QS5` 確認 `IDENTICAL=True` |
| US3-AS2 | 單一規則來源（單檔與批次共用同一套規則） | `tests/acceptance/SkillHub.AcceptanceTests/AcceptanceScenariosTests.cs::US3_AS2_SingleFileAndDirectoryBatchUseSameRules` | 通過 | 單檔與批次錯誤清單完全一致，且架構僅 `SkillFormatRules` 一處規則 |
| FR-001 | 唯一來源格式（描述資訊區塊 + 指令內容） | `AcceptanceScenariosTests::US1_AS1`、`EdgeCasesAndErrorCodesTests::EC01`–`EC04` | 通過 | 合法通過，缺區塊／未結尾／空內文皆正確阻擋 |
| FR-002 | 5 項必填欄位與邊界規則（名稱、SemVer 2.0.0、Unicode 說明、負責人、支援 CLI） | `EdgeCasesAndErrorCodesTests::EC10`–`EC13`、`AcceptanceScenariosTests::US2_AS1`–`US2_AS5` | 通過 | 全部正向／負向／極值邊界（1/64/65 字元名稱、200 emoji / 201 中文說明等）通過 |
| FR-003 | 選填欄位（`min_cli` 與 `scripts`） | `EdgeCasesAndErrorCodesTests::EC14`、`EC16`、`ContractsAndNonFunctionalTests::FR010_AuthorFormatDocAndFullExample_ExistAndPassValidation` | 通過 | 鍵值子集檢查、版本格式、空清單通過與完整範例驗證皆通過 |
| FR-004 | 負責人限定 GitHub 團隊 `@<組織>/<團隊>` | `AcceptanceScenariosTests::US2_AS1`、`EdgeCasesAndErrorCodesTests::EC20` | 通過 | 個人帳號拒收 `SH-E114`；未加引號 `@org/team # comment` 正確讀取 |
| FR-005 | 腳本相對路徑、實際位置在 Skill 資料夾內（含符號連結）、檔案存在、不執行腳本 | `EdgeCasesAndErrorCodesTests::EC14`、`EC15`（SKIP）、`ContractsAndNonFunctionalTests::FR005_Security_ValidationNeverExecutesAttachedScripts` | 部分通過／實體符號連結未測 | 相對路徑、越界、不存在、目錄拒絕與 canary 腳本不執行皆**通過**；實體 OS 符號連結解析因 Windows 權限限制 `[SKIP]`（單元測試模擬邏輯通過） |
| FR-006 | 驗證結果分通過／失敗，失敗一次列出全部錯誤（欄位、行號、原因、建議） | `AcceptanceScenariosTests::US2_AS4`、`EdgeCasesAndErrorCodesTests::EC01`–`EC17` | 通過 | 全部錯誤皆含四項非空資訊並一次列出 |
| FR-007 | 未知欄位、重複支援值、重複腳本以警告回報且不影響結果；檔案層級標示依 Edge Cases | `EdgeCasesAndErrorCodesTests::EC01`–`EC09`、`EC13`、`EC14` | 通過 | `SH-W101`–`W103` 均回傳 `exit=0` 且具四欄位；全形 `（檔案）`/`（描述資訊）`/`（指令內容）` 與 `spec.md` 一致 |
| FR-008 | 本機與 CI 共用同一份規則與驗證功能，F01 提供 CI 模式 | `AcceptanceScenariosTests::US3_AS1`、`US3_AS2`、`QS5` | 通過 | 一般模式與 `--ci` 結果 100% 一致 |
| FR-009 | F01 本機支援單檔與資料夾批次驗證，分別列出各 Skill 結果 | `AcceptanceScenariosTests::US3_AS2`、`ContractsAndNonFunctionalTests::Contract_DirectoryScan_IgnoresExcludedDirsAndSupportsDraftSingleFile` | 通過 | 支援單一草稿檔與遞迴資料夾驗證，並略過 `.git`/`bin`/`obj`/`node_modules` |
| FR-010 | 提供格式說明文件與含選填欄位之完整範例 | `ContractsAndNonFunctionalTests::FR010_AuthorFormatDocAndFullExample_ExistAndPassValidation`、`QS3` | 通過 | `contracts/skill-format.md` 與 `examples/skill-format/full-example`（含 `min_cli`、`scripts`）存在且通過驗證 |
| FR-011 | 同時提供文字與機器可讀格式、結束狀態區分、`SH-Exxx` 錯誤碼 | `ContractsAndNonFunctionalTests::Contract_CliArguments_HelpVersionAndErrorsSH_E190Exit64`、`Contract_CiOverridesFormatText_AndJsonConformsToSchema` | 通過 | 結束碼 `0`/`10`/`64` 實測正確；JSON 符合 Schema |
| SC-001 | 3 份種子 Skill 格式測試樣本 100% 通過 | `ContractsAndNonFunctionalTests::SC001_ThreeIndependentSeedSkillSamples_AllPassValidation`、`QS2` | 通過 | QA 獨立 3 份樣本與 Developer 3 份 `Fixtures/seed` 皆 3/3 通過 |
| SC-002 | 錯誤範例集（涵蓋所有 Edge Cases）100% 檢出且含欄位與行號 | `EdgeCasesAndErrorCodesTests::EC01`–`EC20` | 通過（實體符號連結未測） | 可執行之 17/18 類 Edge Cases 100% 檢出且欄位／行號正確；實體符號連結見 §3 備註 |
| SC-003 | 一般模式與 CI 呼叫模式結果一致率 100% | `AcceptanceScenariosTests::US3_AS1`、`QS5` | 通過 | 去除 `mode` 後逐位元組相同 |
| SC-004 | 3 位作者 15 分鐘內寫出合法 Skill（試用期指標，不列入 F01 Go/No-Go） | — | 未測 | 規格明定為試用期指標，不列入 F01 Go/No-Go |
| SC-005 | 單一 Skill 驗證含啟動 < 1 秒 | `ContractsAndNonFunctionalTests::SC005_SingleSkillValidationPerformance_MedianUnderOneSecond`、`QS7` | 通過 | 驗收測試中位數 < 1,000 ms，`QS7` 實測 **433.6 ms** |
| SC-006 | 試行一 Sprint 後格式退件率 ≤ 10%（試行期指標，不列入 F01 Go/No-Go） | — | 未測 | 規格明定為試行期指標，不列入 F01 Go/No-Go |

---

## 2. 契約測試（contracts/）

| 契約 | 項目 | 狀態 | 備註 |
| --- | --- | --- | --- |
| `cli-validate.md` | `validate <path>`、`--format text\|json`、`--ci`（覆蓋 `--format text`）、`--verbose`、`--help`、`--version` | 通過 | `Contract_CliArguments_*`、`Contract_CiOverridesFormatText_*` |
| `cli-validate.md` | 路徑規則（單檔草稿、遞迴找大寫 `SKILL.md`、略過 `.git`/`bin`/`obj`/`node_modules`、結果依 `path` 序數排序） | 通過 | `Contract_DirectoryScan_*`、`EC08` |
| `cli-validate.md` | stderr 隔離（`--verbose` 僅寫 stderr，不外洩 Skill 指令內文，不污染 JSON stdout） | 通過 | `Contract_StderrIsolation_*` |
| `validation-result.schema.json` | JSON 結構、UTF-8 無 BOM、結尾換行、無 ANSI 色碼、中文不跳脫、省略選填欄位輸出 `minCli: {}` / `scripts: []` | 通過 | `Contract_CiOverridesFormatText_AndJsonConformsToSchema` |
| `error-codes.md` | `SH-E101`～`SH-E106`（檔案／編碼／frontmatter／YAML／空白內文／無 SKILL.md）與全形標示 | 通過 | `EC01`–`EC08` 全數實測通過 |
| `error-codes.md` | `SH-E110`～`SH-E120`（必填／各欄位規則／巢狀型別錯誤）與 `SH-W101`～`SH-W103` | 通過 | `US2_AS1`–`AS6`、`EC09`–`EC17` 全數實測通過 |
| `error-codes.md` | `SH-E190`（參數錯誤，exit 64）與結束碼 `0`/`10`/`64` | 通過 | `Contract_CliArguments_*`、`QS6` 實測通過 |
| `error-codes.md` | `SH-E199`（非預期內部例外，exit 70） | 未測 | 防衛性例外路徑，黑箱 CLI 未能以合法操作觸發 |
| `skill-format.md` | 作者用格式說明與 `examples/skill-format/full-example/` 完整範例 | 通過 | `FR010_AuthorFormatDocAndFullExample_*`、`QS3` |

---

## 3. 邊界與負面測試

| 情境（來自 spec.md Edge Cases 或 QA 補充） | 狀態 | 備註 |
| --- | --- | --- |
| 檔頭無 `---`／未閉合 `---` → `SH-E103`、`（檔案）`、第 1 行 | 通過 | `EC01`、`EC02` |
| YAML 語法損毀、重複鍵；語法損毀＋空白內文並報 `SH-E104`+`SH-E105` | 通過 | `EC03` |
| 空白／僅空白字元指令內容 → `SH-E105`、`（指令內容）`、結尾行 +1；YAML 合法時不截斷欄位錯誤 | 通過 | `EC04`、`US2_AS4`（確認 Analyze F2 已修復） |
| UTF-8 含 BOM 通過；UTF-16LE BOM 與無效 Big5 位元組 → `SH-E102`、`（檔案）`、第 1 行 | 通過 | `EC05`、`EC06` |
| 路徑不存在／0-byte 空檔 → `SH-E101`、`（檔案）`、行號 0、`exit=10` | 通過 | `EC07` |
| 空資料夾／僅含小寫 `skill.md` → `SH-E106`、`（檔案）`、行號 0 | 通過 | `EC08` |
| 未知欄位 `tags` → `SH-W101`（四欄位齊全）且通過 | 通過 | `EC09` |
| 名稱大寫／空白／底線／頭尾連字號／連續連字號／65 字元失敗；1 字元／64 字元通過 | 通過 | `EC10`（9 個 Theory 案例全通過） |
| 版本 `1.3.0-beta.1`、`1.2.0+build.1` 通過；`v1.2.0`、`01.2.0`、`1.02.0` 失敗 | 通過 | `EC11`（5 個 Theory 案例全通過） |
| 說明 200 個單一 code point emoji（`😀`）通過；201 中文字／純空白／多行失敗 | 通過 | `EC12` |
| `targets` 空清單與大寫 `Claude` 失敗；重複值警告 `SH-W102` 並去重 | 通過 | `EC13` |
| `scripts` 空清單通過；`/` 與 `\` 重複警告 `SH-W103` 並去重正規化；空字串／絕對路徑／目錄失敗 | 通過 | `EC14` |
| 腳本經實體符號連結逃逸至 Skill 資料夾外 → `SH-E118` | **未測** | `EC15`（及整合測試 3 項）因 Windows 本機無符號連結建立權限 `[SKIP]`；須於 003 Linux CI 補跑 |
| `min_cli` 合法值、未宣告 CLI（`SH-E116`）、無效格式／空值（`SH-E117`） | 通過 | `EC16` |
| 頂層與巢狀元素型別錯誤 → `SH-E120`（`targets[1]`、`min_cli.claude`） | 通過 | `EC17`（確認 Analyze F4 已修復） |
| 內文含 `Password=...` 假值樣式 → F01 不阻擋（由 F05 負責） | 通過 | `EC18` |
| LF 與 CRLF 換行行號完全一致 | 通過 | `EC19` |
| 未加引號 `owner: @example-org/qa-team   # 註解` → 正確讀取通過 | 通過 | `EC20`（確認 Analyze F3 已修復） |

---

## 4. 非功能驗證

| 類別 | 要求（spec SC / 非功能需求） | 量測結果 | 狀態 |
| --- | --- | --- | --- |
| 效能 | `SC-005`：單一 Skill 驗證含啟動 < 1 秒 | QA `SC005` 中位數 < 1,000 ms；`quickstart.md` §7 實測 **433.6 ms** | 通過 |
| 資安 | `FR-005`：格式驗證 MUST NOT 執行附帶腳本 | 黑箱實測含 canary `.ps1`/`.cmd` 腳本之 Skill，驗證後 canary 檔案未產生；單元測試 `NoScriptExecutionTests` 通過 | 通過 |
| 資安 | 日誌不外洩 Skill 指令內文 | `--ci --verbose` 實測：哨兵字串未出現於 stderr 或 stdout | 通過 |
| 架構合規 | Clean Architecture 向內依賴、0 建置警告 | `LayerDependencyTests` 通過；`dotnet build -c Release` 0 警告 0 錯誤 | 通過 |

---

## 5. 缺陷

| ID | 標題 | 嚴重度（Critical/High/Medium/Low） | 重現步驟 | 預期 | 實際 | 狀態 |
| --- | --- | --- | --- | --- | --- | --- |
| *(無產品功能缺陷)* | — | — | — | — | — | — |

> **已知環境驗證缺口（非程式碼缺陷，風險等級 Medium）**：
> - 本機 Windows 11 未啟用「開發人員模式」或系統管理員權限，無法建立實體檔案／資料夾符號連結，導致 `EC15_ScriptSymlinkOutsideSkillFolder_FailsSH_E118`（QA 驗收測試 1 項）與 `SkillHub.IntegrationTests` 中 3 項符號連結測試皆標記 `[SKIP]`（未測）。
> - Domain 層「解析後路徑超出 Skill 資料夾 → `SH-E118`」邏輯已於單元測試通過，但 `PhysicalSkillFileSystem.TryResolveRealPath` 對真實 OS 符號連結的解析須於 `003-registry-ci-gate` 的 GitHub Actions `ubuntu-latest` runner 上實際執行補測（不得略過）。

---

## 6. 放行判斷

- **驗收情境（User Stories）**：通過 **11 / 11**（P1：**9 / 9 通過**、P2：**2 / 2 通過**；失敗 0、未測 0）
- **QA 黑箱驗收測試套件**：通過 **50 / 51**、失敗 **0**、略過 **1**（Windows 符號連結權限）
- **未解決 Critical / High 缺陷**：**0**
- **已知問題與緩解**：
  1. Windows 本機無建立符號連結權限導致 4 項實體符號連結測試（QA 1 項 + 整合 3 項）未實測；緩解方案：於 `003-registry-ci-gate` 建立 GitHub Actions `ubuntu-latest` workflow 時，將 `dotnet test SkillHub.sln` 與 `dotnet test tests/acceptance/SkillHub.AcceptanceTests` 納入 CI 必跑步驟，確保 0 skipped 驗證實體符號連結解析。
  2. `SC-004`、`SC-006` 依規格明定屬試用／試行期指標，由 PM 於試用期追蹤量測。
- **需 PM 決策的商業風險**：無阻塞性商業風險；請 PM 確認是否同意以「003 Linux CI 補跑實體符號連結測試」為條件放行 F01（同時請 PM 順手確認 `main` 工作目錄上先前未 commit 的 `AGENTS.md` 修改）。
- **最終結論**：**Conditional Go（放行，對應 `VERIFY: GO`）**。
