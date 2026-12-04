---

description: "003-registry-ci-gate 任務清單"
---

# Tasks: Skill Registry 與 CI 品質閘門

**Input**: `specs/003-registry-ci-gate/` 的 spec.md（@ `efddac8`）、plan.md、research.md、data-model.md、contracts/、quickstart.md

**Prerequisites**: plan.md、spec.md、research.md、data-model.md、contracts/

**Tests**: constitution III 要求每個 User Story 的測試任務排在實作之前（xUnit），所以每個 Phase 都先列測試。測試要先寫、先確認失敗，再做實作。

**Organization**: 依 spec Assumptions 分兩個交付階段，各自驗收、各自 Go/No-Go：

| 交付階段 | Phase | User Story | 相依 |
| --- | --- | --- | --- |
| **Phase A**（現在可做） | 1 Setup、2 Foundational、3 US1、4 US4 | US1 PR 閘門（P1）、US4 程式碼 CI（P2） | 001（已完成） |
| **Phase B**（排在 002 之後） | 5 US3、6 US2 | US3 index.json（P2）、US2 發佈（P1） | 002 轉換器；只有 T084 真正要等 002 #7 |
| 共通 | 7 Polish | — | — |

> **為什麼 US3 排在 US2 前面**：spec 中 US2 優先度較高，但發佈的最後一步就是「寫入 index.json」（FR-014「已發佈＝寫入 index.json」）。先完成 index 的產生、儲存與序列化（US3），US2 才有東西可以寫。US3 可用手工建立的 `release-record.json` 獨立測試，不需要真的發佈。

## Format: `[ID] [P?] [Story] Description`

- **[P]**：可平行（不同檔案、沒有未完成的相依）
- **[Story]**：所屬 User Story（US1–US4）
- 路徑相對 repo 根目錄。`UT` ＝ `tests/unit/SkillHub.UnitTests`，`RIT` ＝ `tests/integration/SkillHub.Registry.IntegrationTests`

---

## Phase 1: Setup（0.5 人天）

**Purpose**: 專案、政策檔與工具版本

- [X] T001 建立 `src/SkillHub.Registry.Cli/SkillHub.Registry.Cli.csproj`（`OutputType Exe`、`AssemblyName skillhub-registry`、參考 Application 與 Infrastructure、`PackageReference Serilog`、`InternalsVisibleTo SkillHub.UnitTests`）與空的 `Program.cs`，加入 `SkillHub.sln`；同時把**既有的** QA 驗收專案 `tests/acceptance/SkillHub.AcceptanceTests/SkillHub.AcceptanceTests.csproj` 加入 `SkillHub.sln`（放在 `tests` 方案資料夾下新增的 `acceptance` 資料夾；只改 sln，不改該專案內容），讓 `dotnet test SkillHub.sln` 執行驗收測試（FR-022、FR-023，QA analyze F1）；確認 `dotnet build SkillHub.sln -c Release` 0 警告
- [X] T002 建立 `RIT/SkillHub.Registry.IntegrationTests.csproj`（xunit、coverlet.collector、參考 Domain／Application／Infrastructure／Registry.Cli），加入 `SkillHub.sln`
- [X] T003 [P] `UT/SkillHub.UnitTests.csproj` 加入 `src/SkillHub.Registry.Cli` 專案參考
- [X] T004 [P] 依 contracts/registry-files.md §2–§4 與 contracts/dangerous-commands.md 建立 `registry/policy/dangerous-commands.json`、`registry/policy/approved-licenses.json`、`registry/policy/approved-teams.txt`（內容為 `@example-org/dev-team-a`、`@example-org/dev-team-b`、`@example-org/qa-team`，涵蓋 001 完整範例與 3 份種子樣本的 `owner`，見 contracts/ci-workflows.md §6 佔位團隊表，QA analyze F6）
- [X] T005 [P] 建立 `.gitleaks.toml`（沿用預設規則，`[allowlist] paths` 只放行 `tests/**/Fixtures/secrets/`）；`.gitignore` 加入 `TestResults/`、`.registry-store/`
- [X] T006 查證並記錄外部版本到 `specs/003-registry-ci-gate/research.md`（R5、R13）：gitleaks 最新版與 checksums 檔網址、`actions/checkout`、`actions/setup-dotnet`、`actions/setup-node`、`actions/upload-artifact`、`actions/download-artifact` 的版本與 commit SHA

---

## Phase 2: Foundational（1.5 人天）

**Purpose**: 所有 User Story 共用的型別、port、git 介接、指令骨架

**⚠️ CRITICAL**: 這個 Phase 完成前不開始任何 User Story

### 測試（先寫）

- [ ] T007 [P] `UT/Domain/Registry/SemVersionTests.cs`：解析（共用 001 regex）、SemVer 2.0.0 §11 優先順序（`1.0.0-alpha < 1.0.0-alpha.1 < 1.0.0-beta < 1.0.0`、數字識別碼比數字）、`Build` 不參與比較、`HasBuild`
- [ ] T008 [P] `UT/Domain/Registry/SkillTagTests.cs`：`pr-check@1.3.0` 合法；`v0.2.0`、`pr-check`、`Pr-Check@1.0.0`、`a@b@1.0.0`、`pr-check@1.2` 回傳 null；`pr-check@1.2.0+build.1` 解析成功但 `HasBuild = true`（交給 publish 回 SH-E322）
- [ ] T009 [P] `UT/Domain/Registry/RegistryErrorCodesTests.cs`：`ErrorCodes` 所有常數值唯一；003 新碼都在 `SH-E3xx`／`SH-W3xx`；與 contracts/error-codes.md 的碼清單一致（測試讀 contracts 檔案比對）
- [ ] T010 [P] `UT/Domain/Registry/GateIssueTests.cs`：`GateIssue.FromValidation` 保留 code、field、line、message、suggestion，檔案設為該 `SKILL.md` 的 repo 相對路徑（`/` 分隔）；排序「檔案 → 行號 → 碼」
- [ ] T011 [P] `RIT/Support/TempGitRepo.cs` ＋ `RIT/GitCliTests.cs`：暫存 repo 中驗證 `GetChangesAsync`（A／M／D、`--no-renames` 把改名拆成 D＋A）、`MergeBaseAsync`、`IsAncestorAsync`、`ReadFileAtAsync(commit, path)`、`ListFilesAtAsync(commit, dir)`；參數含空白與中文路徑
- [ ] T012 [P] `UT/Architecture/RegistryArchitectureTests.cs`：`skillhub-registry` 不參考 `skillhub`、`SkillHub.Web`；Domain／Application／Infrastructure 仍不參考 `System.Diagnostics.Process`；原始碼掃描 `src/SkillHub.Registry.Cli` 中 `ProcessStartInfo` 只出現在 `Adapters/GitCli.cs`，且 `FileName` 為 `"git"`、`UseShellExecute = false`
- [ ] T013 [P] `UT/RegistryCli/RegistryCommandLineTests.cs`：`gate`／`publish`／`index`／`coverage` 的必要參數與選項（contracts/registry-cli.md）；缺少參數、未知選項 → `SH-E390` 與結束碼 64；`--secrets-report` 可給多次；`--secrets-report` 與 `--skip-secrets` 同時出現、兩者都沒給（gate／publish 都適用）、`--annotations` 與 `--format` 同時出現、`index` 的 `--github` 與 `--store` 同時出現或都沒給 → SH-E390；`publish` 與 `index` 都接受 `--index-lock-timeout`（預設 10 分鐘）；`--help`、`--version`

### 實作

- [ ] T014 `src/SkillHub.Domain/Rules/FieldPatterns.cs` 新增 `TryMatchSemVer`（回傳 major／minor／patch／prerelease／build 群組，沿用既有 regex），新增 `src/SkillHub.Domain/Registry/SemVersion.cs`、`SkillTag.cs`
- [ ] T015 `src/SkillHub.Domain/ErrorCodes.cs` 新增 contracts/error-codes.md 全部 003 碼（SH-E301–E314、SH-W301–W305、SH-E320–E329、SH-E390、SH-E399）
- [ ] T016 [P] `src/SkillHub.Domain/Registry/GateIssue.cs`、`GateCheck.cs`（十種檢查 enum，對應 schema `check` 字串）
- [ ] T017 [P] `src/SkillHub.Application/Registry/GateReport.cs`：`CheckResult`（`Status = Fail` 若且唯若有 error）、`SkillGateResult`、`GateReport`（`Passed`＝沒有 error 且沒有 `Skipped`；`Skills` 依 path 序數排序；`Summary`）
- [ ] T018 [P] `src/SkillHub.Application/Registry/Ports/`：`IGitRepository`、`IRepoFiles`（以「工作目錄」或「某 commit」兩種來源列出與讀取檔案位元組，async）、`IPackageRegistry`＋`PackageLookupResult`
- [ ] T019 `src/SkillHub.Registry.Cli/Adapters/GitCli.cs`（`ProcessStartInfo` 參數陣列、讀 stdout／stderr、非 0 結束碼丟出含指令名稱但不含環境變數的例外）與 `src/SkillHub.Infrastructure/Registry/PhysicalRepoFiles.cs`（排除 `.git`、不跟隨資料夾符號連結）、`GitCommitRepoFiles`（以 `IGitRepository` 讀某 commit 的檔案）
- [ ] T020 `src/SkillHub.Registry.Cli/RegistryCommandLine.cs`、`RegistryExitCodes.cs`（0／30／31／32／33／64／70／75）、`RegistryCliApp.cs`（指令分派、Serilog → stderr 沿用 `StderrSink`、SH-E399 只輸出例外類型）、`Program.cs`

**Checkpoint**: `dotnet build SkillHub.sln` 0 警告；T007–T013 通過；F01／006 既有測試全部通過

---

## Phase 3: User Story 1 — 送 PR 自動檢查，不合格不能合併（P1，Phase A）🎯 MVP（3.5 人天）

**Goal**: `skillhub-registry gate` 對 PR 中每個受影響 Skill 做全部檢查，結果以 JSON、Markdown 摘要、PR 行內標註呈現；`registry-gate.yml` 在 PR 上執行。

**Independent Test**: quickstart §2、§3 的樣本集在本機 100% 判定正確（SC-001 本機部分）；GitHub 上擋合併屬實機層（quickstart §9.1）。

### 測試（先寫）

- [ ] T021 [P] [US1] `UT/Domain/Registry/TextEncodingRulesTests.cs`：UTF-8（含 BOM）、0 byte 通過；含 `0x00`、UTF-16 LE／BE（含 BOM）、無效 UTF-8 位元組 → SH-E310（FR-008）
- [ ] T022 [P] [US1] `UT/Domain/Registry/DangerousCommandRulesTests.cs`：以 `registry/policy/dangerous-commands.json` 為資料來源，逐條驗證 contracts/dangerous-commands.md 每列「應命中」與「不應命中」範例；大小寫變體（`REMOVE-ITEM -RECURSE`）、別名（`ri -r`、`iwr`、`iex`）、`rm -fr`／`rm -r -f`、管線接 shell；規則逾時 → SH-E313
- [ ] T023 [P] [US1] `UT/Domain/Registry/DangerousCommandPolicyTests.cs`：政策檔缺少、JSON 錯誤、`id` 重複、`pattern` 無法編譯、未知 `category` → 整份無效；contracts/dangerous-commands.md 表格中的 `id` 集合與 JSON 相同（`DangerousCommandPolicyDocTests`）
- [ ] T024 [P] [US1] `UT/Domain/Registry/ExceptionListTests.cs`：contracts/registry-files.md §1 每條欄位規則；缺 `file`／`line`／`reason`、`reason` 空白、絕對路徑、含 `..`、未知鍵、重複項目、YAML 錯誤 → SH-E303 且 `List = null`；`\` 正規化為 `/`；錯誤行號正確
- [ ] T025 [P] [US1] `UT/Domain/Registry/ExceptionMatcherTests.cs`：整行序數完全相同才算登記（多一個空白就不算）；CRLF 檔案去掉 `\r` 後比對；同檔已登記一行＋另一行未登記 → 只回報未登記那行（US1-AS5）；一筆登記涵蓋同一行多條規則；未對應命中的登記 → SH-W302；採用的例外列入 `exceptionsUsed` 並產生 SH-W301（US1-AS4）；例外清單無效時全部命中都是 SH-E302
- [ ] T026 [P] [US1] `UT/Domain/Registry/DependencyParserTests.cs`：`package.json` 四種相依區段、`package-lock.json` v2／v3 `packages`（間接相依 `IsTransitive`）、`*.csproj`／`Directory.Packages.props`（`PackageReference`、`PackageVersion`）、`packages.config`、`packages.lock.json`（含 `Transitive`）；**Central Package Management**：`.csproj` 的 `PackageReference` 沒有 `Version` 時取 Skill 資料夾內最近的 `Directory.Packages.props`，`VersionOverride` 優先，找不到 → SH-E307 指向 `.csproj` 該行（research R9，QA analyze F7）；回報行號；同一套件版本只回報一次
- [ ] T027 [P] [US1] `UT/Domain/Registry/ExactVersionRulesTests.cs`：npm `1.2.3` 接受，`^1.2.3`、`~1.2.3`、`>=1`、`*`、`1.x`、`latest`、`file:`、`git+`、`https:` → SH-E307；NuGet `1.2.3`、`[1.2.3]` 接受，`[1.0,2.0)`、`1.*`、`(1.0,)` → SH-E307
- [ ] T028 [P] [US1] `UT/Domain/Registry/LicenseExpressionTests.cs`：`MIT`、`(MIT OR GPL-3.0-only)` 通過；`MIT AND GPL-3.0-only` 失敗；`Apache-2.0 WITH LLVM-exception` 以主授權判斷；`AND` 優先於 `OR`；大小寫不敏感；`LicenseRef-x`、`UNLICENSED`、`SEE LICENSE IN x`、語法錯誤 → 查不到授權
- [ ] T029 [P] [US1] `UT/Domain/Registry/OwnerTeamRulesTests.cs`、`NameUniquenessRulesTests.cs`：`approved-teams.txt` 解析（註解、空行、格式錯誤 → SH-E313）、不分大小寫比對、SH-E309 行號取 `owner` 值行號（US1-AS7）；名稱重複 SH-E308 列出所有衝突路徑（序數排序）
- [ ] T030 [P] [US1] `UT/Application/Registry/RegistryPolicyLoaderTests.cs`：三份政策檔任一缺少或無效 → 受影響檢查回 SH-E313，不可預設通過（FR-010）
- [ ] T031 [P] [US1] `UT/Application/Registry/ChangedSkillResolverTests.cs`：變更檔案歸屬最近的 Skill 資料夾（含巢狀 `skills/team/x/`）；只改腳本也算該 Skill 修改；整個資料夾刪除 → `Deleted`；改名 → 舊的 `Deleted`＋新的 `Added`；`skills/` 以外的檔案不屬於任何 Skill；修改 FR-005a 保護檔 → SH-W305
- [ ] T032 [P] [US1] `UT/Infrastructure/Registry/PackageRegistryClientTests.cs`（假 `HttpMessageHandler`）：npm `license` 字串／物件／缺少；NuGet `licenseExpression`、只有 `licenseUrl`（→ 查不到授權）；404 → `NotFound`；逾時、503、連線失敗重試 3 次（1s／2s／4s，以 `TimeProvider` 控制不實際等待）後 `Unavailable`；URL 中 NuGet id 轉小寫；同一次執行快取
- [ ] T033 [P] [US1] `UT/Infrastructure/Registry/GitleaksReportReaderTests.cs`：讀出檔案、行號、規則 ID；報告含 `Match`、`Secret` 欄位時讀取結果與任何 `ToString()` 都不含其內容；空陣列＝無命中；檔案缺少或 JSON 錯誤 → SH-E313
- [ ] T034 [P] [US1] `UT/Application/Registry/GateUseCaseTests.cs`（全部 port 用假物件）：每個 Skill 依固定順序執行 8 項檢查、前一項失敗不跳過後面；`format` 失敗讀不到 owner → `owner-team` 為 `skipped`；`encoding` 失敗的檔案不做危險指令掃描；機密命中依路徑分配到 Skill 或 `repository`，**單一份 `skills/` 報告中兩個受影響 Skill 各有命中 → 兩個都回報**（QA analyze F3）、未受影響 Skill 中的命中忽略、diff 報告與 `skills/` 報告的同一命中（檔案、行號、規則）只回報一次；沒有 secrets 報告 → SH-E313；沒有任何受影響 Skill（只改 `registry/` 或程式碼）→ `skills` 為空、只執行 `repository` 區段的 `secrets`／`protected-files` 檢查；兩個 Skill 一個失敗 → 兩者都有結果、整體失敗；刪除已發佈 Skill → SH-E311；修改已發佈 Skill 未提版本 → SH-W303；`--index` 讀不到（404）＝沒有已發佈版本；授權服務無法連線 → SH-E312 且結束碼 75（只有這類失敗時）
- [ ] T035 [P] [US1] `UT/RegistryCli/GateOutputWritersTests.cs`：JSON 符合 `contracts/gate-report.schema.json` 的屬性名稱與必要欄位（測試讀 schema 檔比對）、UTF-8 無 BOM、結尾換行、輸出兩次位元組相同；選填屬性（`field`、`rule`、`package`、`related`、`skippedReason`）沒有值時**不出現在 JSON 中**（不輸出 `null`），`base`、`name`、`package.license` 為 null 時照常輸出 `null`（QA analyze F7）；`--annotations` 時 stdout 只有 annotation 行；Markdown 每個 Skill 一張表、例外另列並註明「須安全負責人核准」；annotation 格式 `::error file=…,line=…,title=SH-E302::…`，`%`、`\r`、`\n` 依 GitHub 規則跳脫，訊息含 `::` 也不會產生新指令
- [ ] T036 [US1] `RIT/Fixtures/gate/` 建立 SC-001 樣本（合格、缺 owner、`Password=` 假值放在 `Fixtures/secrets/`、未登記危險指令、同檔多一行、未宣告檔案含危險指令、已登記例外、例外清單格式錯誤、GPL 套件、名稱重複、owner 不在核准團隊、UTF-16 檔、含 `0x00` 檔、兩個 Skill 一個失敗、兩個 Skill 各含一個假機密（QA analyze F3）、`.csproj` 搭配 `Directory.Packages.props` 的 CPM 樣本（QA analyze F7））。機密樣本附一份**預先產生的 gitleaks 報告** `gitleaks-report.json`（格式與 gitleaks 8.x 相同，刻意保留 `Match`、`Secret` 欄位與假值，用來驗證工具不會輸出它們），讓 `build-test` job 不需要安裝 gitleaks、也不會因此略過測試；gitleaks 實際偵測這些樣本由 quickstart §2 手動演練與 `secrets` job 涵蓋與 `RIT/Support/FakePackageRegistryHandler.cs`、`RIT/Support/RegistryCliRunner.cs`
- [ ] T037 [US1] `RIT/GateSampleSetTests.cs`：每個樣本在暫存 git repo（base＝政策檔＋空 `skills/`，head＝加入樣本）以子程序執行 `skillhub-registry gate`，比對結束碼、碼、檔案、行號（quickstart §2 表格逐列一個測試）；外部服務無法連線樣本結束碼 75
- [ ] T038 [P] [US1] `RIT/GateFormatParityTests.cs`：同一份 Skill，gate `format` 檢查的 (code, field, line) 與 `skillhub validate --ci` 完全相同（FR-002、US1-AS1）
- [ ] T039 [P] [US1] `RIT/GateSecretLeakTests.cs`：機密樣本執行後，stdout、stderr（`--verbose`）、`gate-report.json`、Markdown 摘要中搜尋假值字串都是 0 筆（FR-003、US1-AS2）
- [ ] T040 [P] [US1] `UT/Workflows/WorkflowContractTests.cs`（gate 部分）：解析 `.github/workflows/registry-gate.yml`，檢查 contracts/ci-workflows.md §2：只用 `pull_request`、頂層 `permissions: {}`、只有一個 job `gate`（job 名稱不與 `ci.yml` 重複）、gitleaks 有 checksum 驗證步驟、有 `--redact=100`、Skill 掃描是單一指令 `gitleaks dir skills` 寫出單一報告（不在 shell 迴圈中逐一掃描 Skill 資料夾，QA analyze F3）、`gate` 指令帶兩個 `--secrets-report`、action 以 40 字元 SHA 釘選、`run:` 中沒有 `github.event.pull_request.title`／`body`／`head.ref`；另外檢查 `registry/policy/approved-teams.txt` 每個團隊都出現在 `CODEOWNERS`，且 CODEOWNERS 中 `/skills/<…>/` 行的團隊都在 `approved-teams.txt`（FR-007a，QA analyze F6）

### 實作

- [ ] T041 [P] [US1] `src/SkillHub.Domain/Registry/TextEncodingRules.cs`
- [ ] T042 [P] [US1] `src/SkillHub.Domain/Registry/DangerousCommandPolicy.cs`（由 JSON 文字建立；Regex `IgnoreCase | CultureInvariant`、逾時 1 秒）、`DangerousCommandScanner.cs`（逐行，回傳 `CommandHit`；`skillhub-exceptions.yml` 本身不掃描）
- [ ] T043 [P] [US1] `src/SkillHub.Domain/Registry/ExceptionList.cs`（`ExceptionList`／`ExceptionEntry` 與欄位驗證，輸入是已解析的原始項目）、`ExceptionMatcher.cs`。YAML 解析放在 T049 的 `ExceptionListReader`，因為 Domain 不可參考 YamlDotNet
- [ ] T044 [P] [US1] `src/SkillHub.Domain/Registry/Dependencies/`：`DependencyDeclaration.cs`、`ExactVersionRules.cs`；JSON／XML 解析器 `NpmManifestParser`、`NpmLockParser`、`NuGetProjectParser`、`PackagesConfigParser`、`NuGetLockParser`（只用 BCL `System.Text.Json`、`System.Xml.Linq`，含行號）；`NuGetProjectParser` 支援 Central Package Management（research R9）
- [ ] T045 [P] [US1] `src/SkillHub.Domain/Registry/LicenseExpression.cs`
- [ ] T046 [P] [US1] `src/SkillHub.Domain/Registry/OwnerTeamRules.cs`、`NameUniquenessRules.cs`
- [ ] T047 [US1] `src/SkillHub.Application/Registry/RegistryPolicyLoader.cs`、`ChangedSkillResolver.cs`（保護檔清單與 contracts/ci-workflows.md §6 一致）
- [ ] T048 [P] [US1] `src/SkillHub.Infrastructure/Registry/RetryingHttp.cs`、`NpmRegistryClient.cs`、`NuGetRegistryClient.cs`（實作 `IPackageRegistry`；逾時 10 秒、重試 3 次；日誌不記錄回應內容）
- [ ] T049 [P] [US1] `src/SkillHub.Infrastructure/Registry/GitleaksReportReader.cs`（只反序列化 `File`、`StartLine`、`RuleID`）、`ExceptionListReader.cs`、`PublishedVersionsReader.cs`（從 index.json 檔案或網址只讀 `name`＋`version`；404／檔案不存在＝空）
- [ ] T050 [US1] `src/SkillHub.Application/Registry/Checks/`：`EncodingCheck`、`FormatCheck`（呼叫 001 `SkillValidator`，`GateIssue.FromValidation`）、`OwnerTeamCheck`、`UniqueNameCheck`、`DangerousCommandCheck`、`LicenseCheck`、`SecretsCheck`、`SourceDeletionCheck`
- [ ] T051 [US1] `src/SkillHub.Application/Registry/GateUseCase.cs`：`pr` 模式（base/head 差異）與 `full` 模式（指定 commit 的整個 Skill，供 US2 FR-012 重用），組成 `GateReport`
- [ ] T052 [US1] `src/SkillHub.Registry.Cli/Output/GateJsonWriter.cs`、`GateTextWriter.cs`、`GateMarkdownWriter.cs`、`GitHubAnnotationWriter.cs`；`RegistryCliApp` 接上 `gate` 指令（`--out`、`--summary`、`--annotations`（stdout 只有 annotation，與 `--format` 互斥）、`--secrets-report`（多次）、`--skip-secrets`）與結束碼 0／30／75；`GateJsonWriter` 對選填屬性使用 `JsonIgnoreCondition.WhenWritingNull`
- [ ] T053 [US1] `.github/workflows/registry-gate.yml`（contracts/ci-workflows.md「gitleaks 步驟」與 §2：單一 job `gate`，gitleaks 產生 `gitleaks-diff.json` 與 `gitleaks-skills.json` 兩份報告；gitleaks 版本與 SHA 用 T006 查證結果）
- [ ] T054 [US1] `.github/rulesets/main.json`（contracts/ci-workflows.md §5）；`CODEOWNERS` 改為 GitHub 語法並追加 §6 的安全負責人規則——**CODEOWNERS 為共同治理檔，PR 需 PM、Developer、QA 三方核准**

**Checkpoint**: T021–T040 全部通過；quickstart §2、§3 手動演練結果與表格一致。US1 可單獨交付（Phase A MVP）

---

## Phase 4: User Story 4 — SkillHub 程式碼也受同一套 CI 把關（P2，Phase A）（1.0 人天）

**Goal**: `ci.yml` 在 Windows 與 Linux 建置並執行全部測試（含 `tests/acceptance`、前端），覆蓋率 Domain／Application 各 ≥ 80%、略過數 0。

**Independent Test**: quickstart §4 本機執行 `coverage` 指令得到兩個組件的覆蓋率；`WorkflowContractTests` 通過；GitHub 實機見 quickstart §9.2。

### 測試（先寫）

- [ ] T055 [P] [US4] `UT/Infrastructure/Registry/CoberturaReaderTests.cs`、`TrxReaderTests.cs`：小型 XML 樣本；路徑分隔符號正規化；`NotExecuted` 計為略過並取得測試名稱
- [ ] T056 [P] [US4] `UT/Application/Registry/CoverageAggregatorTests.cs`：兩份報告同一行一份有命中 → 算覆蓋；只計算指定組件；兩個組件各自計算；79.99% 未達、80.00% 達標；略過 1 > 上限 0 → 不通過
- [ ] T057 [P] [US4] `RIT/CoverageCommandTests.cs`：子程序執行 `coverage`，達標結束碼 0、未達或有略過結束碼 33，輸出格式符合 contracts/registry-cli.md
- [ ] T058 [P] [US4] `UT/Workflows/WorkflowContractTests.cs`（ci 部分）：`ci.yml` 觸發 `pull_request`、`push main`、沒有 `paths`；matrix 同時有 `ubuntu-latest`、`windows-latest`，`fail-fast: false`；有 `dotnet test SkillHub.sln`（不以 filter 排除任何測試專案）、`npm test`、`--threshold 80`、`--assemblies SkillHub.Domain,SkillHub.Application`、`--max-skipped 0`；**`SkillHub.sln` 包含 5 個測試專案**（`SkillHub.UnitTests`、`SkillHub.IntegrationTests`、`SkillHub.Web.IntegrationTests`、`SkillHub.Registry.IntegrationTests`、`SkillHub.AcceptanceTests`，QA analyze F1）；**有 job `secrets`**（`ubuntu-latest`、`permissions: contents: read`、gitleaks checksum 驗證、`--redact=100`、`pull_request` 與 `push` 都掃描變更 commit，QA analyze F2）；`ci.yml` 與 `registry-gate.yml` 的 job 名稱沒有重複，`.github/rulesets/main.json` 的必要檢查正好是 `build-test (ubuntu-latest)`、`build-test (windows-latest)`、`secrets`、`gate`

### 實作

- [ ] T059 [P] [US4] `src/SkillHub.Infrastructure/Registry/CoberturaReader.cs`、`TrxReader.cs`
- [ ] T060 [US4] `src/SkillHub.Application/Registry/Coverage/CoverageAggregator.cs`、`CoverageVerdict.cs`；`RegistryCliApp` 接上 `coverage` 指令（結束碼 0／33，輸出寫入 stdout，CI 另以 `>> $GITHUB_STEP_SUMMARY` 附加）
- [ ] T061 [US4] `.github/workflows/ci.yml`（contracts/ci-workflows.md「gitleaks 步驟」與 §1）：job `build-test`（雙 OS matrix）與 job `secrets`（gitleaks 掃描 PR／push 的變更 commit，有命中即失敗，摘要只列檔案、行號、規則）
- [ ] T062 [US4] 在本機 Windows 執行 quickstart §1、§4，記錄目前 Domain／Application 覆蓋率；若低於 80%，在 `UT` 補單元測試直到達標（列出補了哪些檔案），**不得**以排除規則規避

**Checkpoint**: Phase A（US1＋US4）完成，可送 QA #8 驗收 Phase A；GitHub 實機項目在啟用真實 repo 前標示「未測」

---

## Phase 5: User Story 3 — index.json 是安裝器可信賴的唯一來源（P2，Phase B）（2.5 人天）

**Goal**: 從公開 Release 的 `release-record.json`＋`registry/deprecations.json` 確定性地產生 index.json，處理 stale、下架、只有預發布版；所有寫入序列化。

**Independent Test**: 以手工建立的 release record（3 份種子樣本，`pr-check` 兩版）放進 `FileReleaseStore` 執行 `index`，結果通過 schema 與不變條件、重產兩次位元組相同（quickstart §7）。

### 測試（先寫）

- [ ] T063 [P] [US3] `UT/Domain/Registry/ReleaseRecordTests.cs`：contracts/registry-files.md §7 序列化與反序列化往返；`publishedAt` 只到秒、UTC `Z`；`packages` 依 `cli` 排序
- [ ] T064 [P] [US3] `UT/Domain/Registry/DeprecationLedgerTests.cs`：`reason` 空白、指向未發佈版本、刪除既有紀錄、修改既有紀錄、重複 → SH-E314（FR-019 不可撤銷）；只新增 → 通過
- [ ] T065 [P] [US3] `UT/Domain/Registry/IndexBuilderTests.cs`：空 Registry → `skills: []`；名稱序數排序；版本依 SemVer 排序（`1.2.5` 晚於 `1.3.0` 發佈仍排在前面）；`prerelease` 標示；**代表版本三段規則**：有正式版取最高未下架正式版、**只有 `0.1.0-beta.1` 時取最高未下架預發布版**（QA 提醒 2）、全部下架取最高版本；stale 剛好 180 天 `false`、181 天 `true`；全部下架 `allDeprecated: true`、`stale: false`；已下架版本不影響 stale 計算；下載網址中 `@` 編碼為 `%40`
- [ ] T066 [P] [US3] `UT/Domain/Registry/IndexInvariantsTests.cs`、`IndexSerializerTests.cs`：違反任一不變條件 → SH-E328；同一輸入序列化兩次位元組相同、UTF-8 無 BOM、LF、2 格縮排、中文原樣
- [ ] T067 [P] [US3] `UT/Domain/Registry/IndexSchemaSyncTests.cs`：`contracts/index.schema.json` 每個物件的 `properties` 與 `required` 和 C# 序列化後的屬性名稱完全一致（防止 schema 與程式漂移，research R17）
- [ ] T068 [P] [US3] `UT/Infrastructure/Registry/FileIndexStoreTests.cs`：不存在時讀回 `(null, null)`；版本標記＝sha256；`WriteAsync` 標記不符 → `Conflict`；`AcquireAsync` 逾時丟出可辨識的例外
- [ ] T069 [P] [US3] `UT/Application/Registry/IndexUpdateUseCaseTests.cs`：內容沒變不寫入；`Conflict` 從「讀來源」重試、第 3 次仍衝突 → SH-E327；鎖等待逾時 → SH-E327；不變條件失敗 → SH-E328 且不寫入
- [ ] T070 [P] [US3] `UT/Infrastructure/Registry/GitHubReleaseStoreReadTests.cs`（假 handler）：列出 Releases 分頁、只取 tag 符合 `SkillTag` 且非 draft 者、下載 `release-record.json`；`GitHubIndexStore` 讀取與版本標記（資產 id＋`updated_at`）、替換步驟 `index.next.json` → 驗證 → 再讀版本標記 → 刪舊 → 改名（research R18）；**上一次中斷留下 `index.next.json` 時，先刪除殘留再上傳，不會遇到 422**；**`registry-index` Release 不存在時自動建立公開 Release 並寫入**（第一次部署產生 `skills: []`，FR-017）；刪除舊 `index.json` 後、改名前中斷，下一次寫入可恢復（QA analyze F5）；Token 不出現在例外訊息與日誌
- [ ] T071 [US3] `RIT/ConcurrentIndexWriteTests.cs`（**FR-020，QA 提醒 3**）：同一個 `FileIndexStore`／`FileReleaseStore`，(a) 兩個不同 Skill 的發佈同時完成並各自觸發 index 更新 (b) 發佈＋stale 重算 (c) 發佈＋下架 (d) 10 個寫入者並行 (e) 一個持有鎖、另一個 `--index-lock-timeout` 很短 → 後者 SH-E327／32 且 index.json 未變且合法、重跑成功 (f) 讀取與寫入之間注入內容替換 → 重試後成功。每個情境的最終 index.json 包含所有已完成變更並通過不變條件
- [ ] T072 [US3] `RIT/IndexScenarioTests.cs`：3 份種子樣本 record（`pr-check` 1.2.0、1.3.0）→ `index --store` 結果符合 US3-AS1；加入下架 → US3-AS3（zip 仍在 store）；`--as-of` 前後跨 180 天 → US3-AS2；同一 `asOf` 重產兩次位元組相同 → US3-AS4
- [ ] T073 [P] [US3] `UT/Workflows/WorkflowContractTests.cs`（index 部分）：`registry-index.yml` 有 `schedule`、`push main paths registry/deprecations.json`、`workflow_dispatch`；`permissions: contents: write`；concurrency group 為 `skillhub-registry-index`、`cancel-in-progress: false`

### 實作

- [ ] T074 [P] [US3] `src/SkillHub.Domain/Registry/ReleaseRecord.cs`、`Deprecation.cs`、`DeprecationLedger.cs`
- [ ] T075 [P] [US3] `src/SkillHub.Domain/Registry/Index/RegistryIndex.cs`、`IndexBuilder.cs`、`IndexInvariants.cs`、`IndexSerializer.cs`
- [ ] T076 [US3] `src/SkillHub.Application/Registry/Ports/IReleaseStore.cs`、`IIndexStore.cs`；`src/SkillHub.Application/Registry/IndexUpdateUseCase.cs`
- [ ] T077 [P] [US3] `src/SkillHub.Infrastructure/Registry/FileReleaseStore.cs`、`FileIndexStore.cs`（獨占 `FileStream` 鎖、sha256 標記、先寫暫存檔再 `File.Move(overwrite)`）
- [ ] T078 [P] [US3] `src/SkillHub.Infrastructure/Registry/GitHubApiClient.cs`（REST `2022-11-28`、分頁、`GITHUB_TOKEN`）、`GitHubReleaseStore.cs`（讀取部分）、`GitHubIndexStore.cs`（`WriteAsync` 依 research R18 步驟 1–5：自動建立 `registry-index` Release、先清除殘留 `index.next.json`）
- [ ] T079 [US3] `src/SkillHub.Application/Registry/Checks/DeprecationsCheck.cs` 接入 `GateUseCase` 的 `repository` 區段（PR 修改 `registry/deprecations.json` 時執行，SH-E314）；`RegistryCliApp` 接上 `index` 指令（`--store`、`--as-of`、`--index-lock-timeout`）
- [ ] T080 [US3] 以官方文件確認 concurrency `queue: max` 語法（plan 待決事項 5），建立 `.github/workflows/registry-index.yml`（contracts/ci-workflows.md §4）；第一次部署只要手動執行一次 `workflow_dispatch`，工具會自動建立 `registry-index` Release 與 `skills: []` 的 index.json（不需要手動初始化）

**Checkpoint**: US3 可單獨演練：手工 record → index.json 正確、並發安全

---

## Phase 6: User Story 2 — 合併並打 tag 後自動發佈（P1，Phase B）（3.0 人天）

**Goal**: `skillhub-registry publish` 依 contracts/registry-cli.md 步驟 1–9 發佈，全有或全無；`registry-publish.yml` 由 `*@*` tag 觸發。

**Independent Test**: quickstart §5、§6 以 `--dry-run --store` 在本機演練每個情境；GitHub 實機見 quickstart §9.3。

### 測試（先寫）

- [ ] T081 [P] [US2] `UT/Domain/Registry/DeterministicZipTests.cs`：固定輸入（含中文檔名、子資料夾、空檔）產生的 zip sha256 等於寫死的期望值（Windows／Linux CI 都跑，SC-004）；項目序數排序、沒有資料夾項目、時間 1980-01-01、`ExternalAttributes = 0`、stored；輸入順序不同結果相同
- [ ] T082 [P] [US2] `UT/Application/Registry/PublishUseCaseTests.cs`（假 git／store／converter）：非 Skill tag → 略過、結束碼 0；SH-E320、E321、E322、E323、E324 各一案，且 store 與 index 完全沒有寫入；**發佈前重跑檢查使用 `GateUseCase` full 模式，owner 不在核准團隊 → SH-E325 含 SH-E309（FR-012 含 FR-007a，QA 提醒 1）**，機密報告缺少 → SH-E325 含 SH-E313；轉換失敗、上傳失敗、sha256 不一致 → 刪除 draft、SH-E326；刪除 draft 也失敗 → 仍回 SH-E326，下次發佈覆寫 draft 成功（US2-AS5）；公開後 index 寫入失敗 → 改回 draft（補償），補償失敗 → SH-E329；轉換警告 → SH-W304 寫入 record；成功時 record 含 tag、commit、執行者、sha256、警告（FR-021）且不含 Token
- [ ] T083 [P] [US2] `UT/Infrastructure/Registry/GitHubReleaseStoreWriteTests.cs`（假 handler）：建立 draft（`draft: true`、`make_latest: false`、`prerelease` 依版本）、上傳資產、下載比對、改為公開、改回 draft、刪除 draft、覆寫既有 draft 的資產
- [ ] T084 [US2] **（等 002 #7 完成）** `RIT/ConverterAdapterTests.cs`：以 001 完整範例與 3 份種子樣本呼叫 002 轉換器，`ConverterAdapter` 回傳的檔案清單與 002 快照一致；002 回報的警告原樣轉成 SH-W304
- [ ] T085 [US2] `RIT/PublishScenarioTests.cs`：暫存 git repo（main＋tag）＋`--dry-run --store`，逐一執行 quickstart §5 表格每一列，比對結束碼、錯誤碼、store 與 index.json 是否變更（SC-005）；成功發佈後從 store 讀回每份 zip 重算 sha256 與 index.json 一致（SC-004）
- [ ] T086 [P] [US2] `RIT/DeterministicPackageTests.cs`：同一 Skill 版本在兩個獨立 store 各發佈一次，所有 sha256 相同（SC-004）
- [ ] T087 [P] [US2] `UT/Workflows/WorkflowContractTests.cs`（publish 部分）：`registry-publish.yml` 只由 `push.tags: ['*@*']` 觸發；`permissions: contents: write` 只在 publish job；concurrency group 與 index 相同；tag 以環境變數傳入、`run:` 中沒有直接展開 `github.ref_name`；gitleaks 有 checksum 驗證與 `--redact=100`，掃描指令是 `gitleaks dir skills`（不在 shell 中以資料夾名稱定位 Skill，QA analyze F4）；`publish` 指令帶 `--secrets-report`

### 實作

- [ ] T088 [P] [US2] `src/SkillHub.Domain/Registry/DeterministicZip.cs`（`ZipArchive`、`CompressionLevel.NoCompression`）
- [ ] T089 [US2] `src/SkillHub.Application/Registry/Ports/ISkillConverter.cs`；`src/SkillHub.Application/Registry/PublishUseCase.cs`（步驟 1–9；index 區段呼叫 `IndexUpdateUseCase`）
- [ ] T090 [US2] `src/SkillHub.Infrastructure/Registry/GitHubReleaseStore.cs` 寫入部分（建立／上傳／驗證／公開／改回 draft／刪除）
- [ ] T091 [US2] **（等 002 #7 完成）** `src/SkillHub.Infrastructure/Registry/ConverterAdapter.cs`：呼叫 002 use case 轉換到暫存資料夾、讀回檔案位元組、刪除暫存資料夾；依 002 contracts 補上 contracts/registry-files.md §5 各 CLI 的根目錄名稱
- [ ] T092 [US2] `RegistryCliApp` 接上 `publish` 指令（`--dry-run --store`、`--secrets-report`（整個 `skills/` 的報告，只採用 tag 對應 Skill 資料夾的命中）、`--skip-secrets`、`--index-lock-timeout`；發佈紀錄寫 stdout 與 `$GITHUB_STEP_SUMMARY`；結束碼 0／31／32／75）
- [ ] T093 [US2] `.github/workflows/registry-publish.yml`（contracts/ci-workflows.md §3）、`.github/rulesets/skill-tags.json`（§5）

**Checkpoint**: Phase B（US3＋US2）完成，可送 QA #8 驗收 Phase B

---

## Phase 7: Polish & Cross-Cutting Concerns（1.0 人天）

- [ ] T094 [P] 起草 `docs/registry/publishing-guide.md`（FR-024：如何送 PR、每項檢查的意義與修正方式——逐一對應 SH-E301–E314、如何申請危險指令例外與格式範例、如何打 tag 發佈、如何申請下架）——**`docs/` 屬 PM，由 PM 審核合併**；Phase A 先寫 PR 與例外章節，Phase B 補發佈與下架章節
- [ ] T095 [P] `README.md` 新增「Registry 與 CI」一節（四個 workflow、`skillhub-registry` 本機演練指令，連到 quickstart）
- [ ] T096 [P] `RIT/GatePerformanceTests.cs`：10 個 Skill（假 registry、不連網）`gate` ≤ 5 秒（plan Performance Goals）
- [ ] T097 [P] `RIT/LoggingSafetyTests.cs`：`--verbose` 下 gate、publish、index 的 stderr 不含 Skill 指令內容、命中行原文、`GITHUB_TOKEN` 值、`Authorization` 標頭
- [ ] T098 依 quickstart §1–§8 從頭演練一次（Phase A 完成時跑 §1–§4、§8；Phase B 完成時再跑全部），回寫結果到開發回報；GitHub 實機 §9 在真實 repo 啟用前標示「未測」
- [ ] T099 回寫 `specs/003-registry-ci-gate/research.md`：實際使用的 gitleaks、actions 版本與 SHA；`queue: max` 確認結果；與 plan 不同的取捨

---

## Dependencies & Execution Order

### Phase 相依

```text
Phase 1 Setup ─▶ Phase 2 Foundational ─┬─▶ Phase 3 US1 ─┐
                                        └─▶ Phase 4 US4 ─┴─▶ （Phase A 驗收）
                                        ┌─▶ Phase 5 US3 ─▶ Phase 6 US2 ─▶ （Phase B 驗收）
                     002 #7 完成 ───────┘（只有 T084、T091 需要）
Phase 7 Polish：T094／T098 分 Phase A、B 兩次；其餘在各自相關 Phase 之後
```

- **US1** 與 **US4** 在 Foundational 後可平行；US4 的 `coverage` 指令不依賴 US1。
- **US3** 依賴 Foundational（SemVersion、SkillTag、GateReport 型別）；不依賴 US1 的檢查。T079 的 `DeprecationsCheck` 依賴 US1 的 `GateUseCase`（T051）。
- **US2** 依賴 US3（index 寫入）與 US1（`GateUseCase` full 模式，FR-012）；T084、T091 依賴 002 #7。

### 每個 Phase 內

- 測試 → Domain 規則 → Application 流程 → Infrastructure 介接 → CLI 指令 → workflow。
- 每個測試任務先確認失敗（紅燈）再實作。

### 平行機會

- Phase 1：T003–T005 平行。
- Phase 2：T007–T013 測試全部平行；T016–T018 平行。
- Phase 3：T021–T035 測試全部平行（不同檔案）；T041–T046 Domain 規則平行；T048、T049 平行。
- Phase 4：T055–T058 平行。
- Phase 5：T063–T070 平行；T074、T075、T077、T078 平行。
- Phase 6：T081–T083、T086、T087 平行。

## Parallel Example: User Story 1

```text
# 一次發出 US1 的 Domain 測試：
Task: "TextEncodingRulesTests in tests/unit/SkillHub.UnitTests/Domain/Registry/TextEncodingRulesTests.cs"
Task: "DangerousCommandRulesTests in tests/unit/SkillHub.UnitTests/Domain/Registry/DangerousCommandRulesTests.cs"
Task: "ExceptionMatcherTests in tests/unit/SkillHub.UnitTests/Domain/Registry/ExceptionMatcherTests.cs"
Task: "LicenseExpressionTests in tests/unit/SkillHub.UnitTests/Domain/Registry/LicenseExpressionTests.cs"

# 測試紅燈後，一次發出 Domain 實作：
Task: "TextEncodingRules in src/SkillHub.Domain/Registry/TextEncodingRules.cs"
Task: "DangerousCommandScanner in src/SkillHub.Domain/Registry/DangerousCommandScanner.cs"
Task: "LicenseExpression in src/SkillHub.Domain/Registry/LicenseExpression.cs"
```

## Parallel Example: User Story 3

```text
Task: "IndexBuilderTests in tests/unit/SkillHub.UnitTests/Domain/Registry/IndexBuilderTests.cs"
Task: "DeprecationLedgerTests in tests/unit/SkillHub.UnitTests/Domain/Registry/DeprecationLedgerTests.cs"
Task: "FileIndexStoreTests in tests/unit/SkillHub.UnitTests/Infrastructure/Registry/FileIndexStoreTests.cs"
```

## Implementation Strategy

### MVP（Phase A 的 US1）

1. Phase 1 → Phase 2 → Phase 3（US1）。
2. **停下驗證**：quickstart §2、§3 樣本集 100% 正確。
3. 此時 PR 閘門已可在 GitHub 上啟用（需要真實 repo）。

### 增量交付

1. **Phase A**＝US1＋US4（≈ 7.0 人天，含 Polish 的 Phase A 部分 0.5）→ QA #8 驗收 → Go／Conditional Go（GitHub 實機項目標「未測」）。
2. **Phase B**＝US3＋US2（≈ 6.0 人天，含 Polish 的 Phase B 部分 0.5）→ 002 完成後接上轉換器 → QA #8 驗收。
3. 每個階段完成都不破壞前一階段：Phase B 只新增 `publish`／`index` 指令與兩個 workflow，`gate` 只新增 `deprecations` 檢查。

### 估時

| Phase | 任務 | 數量 | 人天 |
| --- | --- | --- | --- |
| 1 Setup | T001–T006 | 6 | 0.5 |
| 2 Foundational | T007–T020 | 14 | 1.5 |
| 3 US1（Phase A） | T021–T054 | 34 | 3.5 |
| 4 US4（Phase A） | T055–T062 | 8 | 1.0 |
| 5 US3（Phase B） | T063–T080 | 18 | 2.5 |
| 6 US2（Phase B） | T081–T093 | 13 | 3.0 |
| 7 Polish | T094–T099 | 6 | 1.0 |
| **合計** | | **99** | **13.0** |

- 測試任務 51 項（T007–T013、T021–T040、T055–T058、T063–T073、T081–T087、T096、T097；含 T036 建立樣本），實作、設定與文件 48 項。
- Phase A 約 7.0 人天、Phase B 約 6.0 人天（含各自一半的 Polish）。RFC-001 §8 原估「CI 品質閘門與發佈流程 3 人天」，差異來自 QA 第 1 輪補上的需求（授權含 lock 檔、例外整行比對、可重現套件、並發寫入、本機可驗證的檔案版 store、覆蓋率合併）。

## Notes

- [P]＝不同檔案、沒有相依；[Story]＝對應 spec User Story。
- 樣本中的機密只用假值，放在 `tests/**/Fixtures/secrets/`（`.gitleaks.toml` 只放行這個路徑，變更需安全負責人核准）。
- 沒有實際執行過的測試，在任何回報中都不寫「通過」；GitHub 實機項目在真實 repo 啟用前一律「未測」。
- T043 註記：Domain 不可參考 YamlDotNet（`LayerDependencyTests`），例外清單的 YAML 解析放 Infrastructure，Domain 只做欄位驗證與比對。
