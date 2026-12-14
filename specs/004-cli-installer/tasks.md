---

description: "004-cli-installer 任務清單"
---

# Tasks: CLI 安裝器（install / update / uninstall / list / search）

**Input**: `specs/004-cli-installer/` 的 spec.md（@ `25e20d8`，QA DoR READY）、plan.md、research.md、data-model.md、contracts/、quickstart.md

**Prerequisites**: plan.md、spec.md、research.md、data-model.md、contracts/

**Tests**: constitution III 要求每個 User Story 的測試任務排在實作之前（xUnit）。測試先寫、先確認失敗，再實作。

**Organization**: 依 User Story 分 Phase；US1、US2 為 P1，US3 為 P2，US4 為 P3。實作在 `developer` 分支（已含 002）。

## Format: `[ID] [P?] [Story] Description`

- **[P]**：可平行（不同檔案、沒有未完成的相依）
- **[Story]**：所屬 User Story（US1–US4）
- 路徑相對 repo 根目錄。`UT` ＝ `tests/unit/SkillHub.UnitTests`，`IIT` ＝ `tests/integration/SkillHub.Installer.IntegrationTests`，`D` ＝ `src/SkillHub.Domain/Installer`，`A` ＝ `src/SkillHub.Application/Installer`，`I` ＝ `src/SkillHub.Infrastructure/Installer`

---

## Phase 1: Setup（0.5 人天）

**Purpose**: global tool、測試專案與測試輔助

- [X] T001 `src/SkillHub.Cli/SkillHub.Cli.csproj` 加 `PackAsTool=true`、`ToolCommandName=skillhub`、`PackageId=SkillHub.Cli`（FR-001，research R1）；確認 `dotnet pack` 成功、以 `dotnet tool install --tool-path <暫存>` 安裝後 `skillhub --version` 可執行
- [X] T002 建立 `IIT/SkillHub.Installer.IntegrationTests.csproj`（參考 Cli、Application、Infrastructure；xUnit 沿用 `Directory.Packages.props`），加入 `SkillHub.sln`；更新 003 `UT/Workflows/WorkflowContractTests.cs` 的「sln 包含全部測試專案」期望清單
- [X] T003 [P] `IIT/Support/TempGitRepo.cs`：建立暫存資料夾＋`git init`（另一個變體：`git worktree add`，`.git` 為檔案）；`IIT/Support/RepoSnapshot.cs`：計算 repo 中（不含 `.git/`）所有檔案的路徑＋sha256，並檢查 `.git/skillhub/` 沒有 `tx-*`（SC-002、SC-003 共用）
- [X] T004 [P] `IIT/Support/PackageBuilder.cs`：依 003 registry-files §5 的確定性規則（序數排序、只有檔案項目、`NoCompression`、固定時間與屬性）把 002 快照（`tests/integration/SkillHub.IntegrationTests/Snapshots/convert/`）打包成每個 CLI 一個 zip；另提供產生異常 zip 的方法（`..`、絕對路徑、符號連結屬性、範圍外項目、重複大小寫、超過上限）
- [X] T005 [P] `IIT/Support/FakeRegistry.cs`（`HttpMessageHandler`）：提供 index.json、套件、轉址（指定主機與次數）、逾時、5xx、404、記錄每個請求的主機與標頭；`IIT/Support/IndexBuilder.cs` 以 C# 物件產生 index.json（3 份種子 Skill、預發布、下架）；`IIT/Support/InstallerHost.cs`：設定 `SKILLHUB_HOME`、`SKILLHUB_ORG_CONFIG` 指向暫存資料夾，行程內呼叫 `CliApp.RunAsync` 並注入 handler 與 `TimeProvider`

---

## Phase 2: Foundational（3.5 人天）

**Purpose**: 所有指令共用的規則、port 與基礎設施。**⚠️ 完成前不能開始任何 User Story。**

### 測試（先寫）

- [X] T006 [P] `UT/Domain/InstallerErrorCodesTests.cs`（比照既有 `ConversionErrorCodesTests`、`RegistryErrorCodesTests`）：004 的 `SH-E001`–`E019`、`SH-W001`–`W014` 存在、落在 `SH-E0xx`／`SH-W0xx` 區段，且與 001／002／003／006 的碼不重複；`UT/Cli/InstallerExitCodesTests.cs`：結束碼 1–9 與 contracts/error-codes.md §3 一致，多錯誤優先順序 `70>4>3>9>8>5>7>2>1>6`
- [X] T007 [P] `UT/Cli/InstallerCommandLineTests.cs`：contracts/cli-installer.md §1 每個選項；`install` 缺 `--target`、未知 CLI（含 `gemini`）、`--scope user`、`--codex-mode` 用在不含 codex、`--major` 與 `@version` 並用、版本格式錯誤、`uninstall name@1.0.0` → SH-E190；逗號分隔與重複去重；`--scope project` 接受；`--registry` 只接受於 `install`、`search`，用在 `update`／`uninstall`／`list` → SH-E190（QA F6）；`validate`、`convert` 既有參數測試不受影響。測試 `gemini` 的那一行必須加 `// skillhub-allow-gemini: <理由>` 標記，否則既有 `NoGeminiTargetTests` 失敗（QA F10）
- [X] T008 [P] `UT/Infrastructure/Installer/RepoLocatorTests.cs`：子資料夾往上找到根目錄；`.git` 為檔案（worktree，`gitdir:` 相對與絕對路徑）；找不到 → SH-E014
- [X] T009 [P] `UT/Domain/Installer/AllowlistResolverTests.cs`：contracts/config-and-network.md §1 全部規則——內建 official；組織加入、`disableOfficial`、`allowUserRegistries:false`；使用者加入；專案只能選名稱，其他鍵 → SH-W007 且不生效（US2-AS7）；選擇順序 `--registry` ＞ 專案 ＞ 使用者 ＞ 組織 ＞ official；名稱不在清單 → SH-E004；`indexUrl` 非 https、含使用者資訊、`redirectHosts` 含萬用字元 → 該層設定無效（install／update／search 回 SH-E004 並停止，不退回預設值；list 回 SH-W014，QA F7）
- [X] T010 [P] `UT/Domain/Installer/RegistryIndexReaderTests.cs`：003 index.md 範例可讀；缺必要欄位、型別錯誤、`sha256` 格式錯、`packages` 與 `targets` 不一致、`schemaVersion: "2.0"`、非 JSON → SH-E017；`schemaVersion: "1.1"` 與未知欄位接受
- [X] T011 [P] `UT/Infrastructure/Installer/RegistryHttpClientTests.cs`（假 handler）：research R5——轉址逐次檢查（不允許的主機、`http`、非預設連接埠、第 6 次轉址 → SH-E004，且該請求沒有送出）；換主機時沒有 `Authorization`；逾時 10 秒、重試 1/2/4 秒（`FakeTimeProvider`，不實際等待）；5xx／429 重試；index 404 重試、套件 404 不重試；下載超過 `size` 中止；index 超過 16 MiB 中止
- [X] T012 [P] `UT/Domain/Installer/PackageEntryRulesTests.cs`：research R7 每條規則各至少一個拒絕案例（`..`、`/abs`、`C:x`、`\`、空段、`.`、控制字元、`<>:"|?*`、段尾點或空白、`CON`／`nul.txt`、符號連結屬性、範圍外項目、缺 `SKILL.md`、codex 缺 `.skillhub/agents-md/<name>.md`、大小寫重複）與每個 CLI 的合法套件；`UT/Infrastructure/Installer/ZipPackageReaderTests.cs`：項目數、單檔、總量上限以實際讀到的位元組計算（zip 標頭謊報大小也擋下）
- [X] T013 [P] `UT/Domain/Installer/LockFileTests.cs`：contracts/lock-file.md 範例往返逐位元組相同（LF、無 BOM、2 格縮排、結尾換行）；寫出時排序；讀入時排序錯亂不算損毀；無法解析（含行號）、違反 schema、路徑含 `..` 或在 `.git/` 下、codex／antigravity 版本不同、`lockVersion: "2.0"` → SH-E015；`lockVersion: "1.1"` 含各層未知欄位 → 寬鬆讀取可讀（供 `list`）、已知欄位違規仍 SH-E015、寫入指令 SH-E015（QA F3）；`lockVersion: "1.0"` 含未知欄位 → SH-E015；`UT/Domain/Installer/LockFileSchemaSyncTests.cs`：序列化結果的屬性與 `contracts/lock-file.schema.json` 的 `properties`／`required` 一致
- [X] T014 [P] `UT/Domain/Installer/VersionSelectorTests.cs`：data-model §4 決策表每一列至少一個案例（含 US1-AS3、US3-AS1/AS2/AS7/AS8、Edge Cases「新版本不再支援某個 CLI」、QA 提醒 4）；選版單位（QA F2）：只支援 `[claude, codex]` 的 Skill 以 `claude,codex,antigravity --codex-mode agents-md` 安裝 → claude、codex 成功、只有 antigravity SH-E002（QA N1：預設 `native` 時 codex＋antigravity 是成對單位，另測成對失敗；任一 CLI 完全不被支援 → SH-E002、各自有支援但沒有共同版本 → SH-E009）；更新 claude＋codex 而新版不再支援 codex → claude 升級、codex 略過（SH-W008）；codex（原生）＋antigravity 成對時取交集，沒有共同版本 → SH-E009
- [X] T015 [P] `UT/Domain/Installer/AgentsMdDocumentTests.cs`：research R11——新增到空檔、到沒有結尾換行的檔案、到最後一行非空的檔案（`separatorAdded`）；替換；移除（含分隔空行）；CRLF 檔案維持 CRLF、UTF-8 BOM 保留；區塊雜湊在 LF／CRLF 檔案相同；只有開始、只有結束、順序相反、重複 → SH-E016（含行號）；非 UTF-8 → SH-E016；區塊外內容修改不影響雜湊
- [X] T016 [P] `UT/Application/Installer/TransactionRunnerTests.cs`（假 `IProjectFileSystem`）：每一個 `FileChange` 步驟各注入一次失敗 → 完全復原（檔案、資料夾、`AGENTS.md`、lock 檔）且 `tx-*` 被刪除；復原時參照計數保護共用檔；殘留 `journal.json` → 下次執行先復原並回報 SH-W012；跨磁碟區時 `Move` 退化為複製＋刪除仍正確
- [X] T017 [P] `UT/Infrastructure/Installer/FileWriteLockTests.cs`：第二個取得者等待逾時（`FakeTimeProvider`）→ SH-E018；第一個釋放後可取得；程序內 `Dispose` 後鎖檔不殘留
- [X] T018 [P] `UT/Infrastructure/Installer/UserStoreTests.cs`：快取 key 規則；index 快取只在新 index 通過檢查後替換（損毀不覆寫）；套件快取讀出時重新驗證；稽核 JSON Lines 欄位符合 contracts/config-and-network.md §6，不含 Token；稽核目錄不可寫 → 回報 SH-W006 而不擲出例外
- [X] T019 [P] `UT/Architecture/LayerDependencyTests.cs`、`NoScriptExecutionTests.cs` 擴充：`Domain/Installer` 不參考 I/O；`src/SkillHub.Cli` 中只有 `Adapters/GitCredentialSource.cs` 含 `ProcessStartInfo`／`Process.Start`，且 `FileName = "git"`、`UseShellExecute = false`；Domain、Application、Infrastructure 仍不參考 `System.Diagnostics.Process`（既有斷言不放寬，QA F1）

### 實作

- [X] T020 `src/SkillHub.Domain/ErrorCodes.cs` 加入 004 錯誤與警告碼（含訊息與建議範本）；`src/SkillHub.Cli/ExitCodes.cs` 加入 1–9 與 `ExitCodes.Select(IEnumerable<int>)`（優先順序規則）
- [X] T021 `src/SkillHub.Cli/CommandLineParser.cs` 加入 5 個指令與選項（contracts/cli-installer.md §1）；更新 `Usage`
- [X] T022 [P] `D/InstallMode.cs`、`D/ManagedScope.cs`（每個 CLI 的允許範圍，沿用 002 `CliTarget`）、`D/RegistrySource.cs`、`D/AllowlistResolver.cs`
- [X] T023 [P] `D/Catalog/RegistryCatalog.cs`、`D/Catalog/RegistryIndexReader.cs`（research R16）
- [X] T024 [P] `D/PackageEntryRules.cs`；`I/ZipPackageReader.cs`（邊讀邊計數）
- [X] T025 [P] `D/Lock/LockFile.cs`、`LockFileReader.cs`、`LockFileWriter.cs`（`Utf8JsonWriter`，固定順序）
- [X] T026 [P] `D/VersionSelector.cs`
- [X] T027 [P] `D/AgentsMdDocument.cs`
- [X] T028 [P] `D/InstallationState.cs`（data-model §5：Intact／Missing／Modified／Corrupt，修改優先於缺少）
- [X] T029 `A/Ports/*.cs`（`IRegistryClient`、`IIndexCache`、`IPackageCache`、`IProjectFileSystem`、`IAuditLog`、`IConfigSource`、`IWriteLock`）；`A/FileChange.cs`；`A/TransactionRunner.cs`（research R8）
- [X] T030 [P] `I/RepoLocator.cs`、`I/PhysicalProjectFileSystem.cs`（寫入位置不可經過 reparse point，research R7）、`I/FileWriteLock.cs`
- [X] T031 [P] `I/RegistryHttpClient.cs`（退避常數與 003 `RetryingHttp` 共用）
- [X] T032 [P] `I/UserStore.cs`（cache、audit）、`I/ConfigFileSource.cs`（三層設定檔讀取）
- [X] T033 `A/RegistryAccess.cs`：選 Registry → 檢查允許清單 → 網路取 index → 失敗改用快取（SH-W004）→ 取套件（快取優先、驗證 sha256 與大小、快取損毀重新下載一次 SH-W009）
- [X] T034 `src/SkillHub.Cli/InstallerWriters.cs`：文字與 JSON 輸出骨架（contracts/cli-installer.md §4–§5、installer-result.schema.json），`--ci` 只改 `mode`；所有路徑相對 repo 根目錄

**Checkpoint**: 基礎完成，單元測試全綠，User Story 可以開始。

---

## Phase 3: User Story 1 — 一行指令安裝 Skill（P1）🎯 MVP（2.0 人天）

**Goal**: `skillhub install <name>[@ver] --target …` 把 Skill 裝到 claude、codex（原生／備援）、antigravity，記錄在 lock 檔。

**Independent Test**: 空 Git repo＋假 Registry（3 份種子 Skill），分別安裝到每個 CLI，檔案與 002 快照逐位元相同、lock 檔正確（quickstart §2）。

### 測試（先寫）

- [X] T035 [P] [US1] `UT/Application/Installer/InstallPlannerTests.cs`：單一 CLI；多個 CLI；codex 原生只取 `.agents/skills/<name>/`、不寫 `.skillhub/agents-md/`；codex 備援只產生 `AGENTS.md` 變更並回報 SH-W001（有腳本時）；codex＋antigravity 共用檔案只寫一次、lock 兩筆；`createdDirectories` 只記錄實際新建的層級；同版本 `Intact` → `unchanged`、`Missing` → 只補缺少的檔案；不同版本 → SH-E008；codex 方式不同 → SH-E010（`--force` → `switched`，同一交易移除舊方式）；codex 已裝 1.2.0 再裝 antigravity 1.3.0 → SH-E009；加裝同版本另一個共用 CLI 而共用檔被修改 → SH-E011（FR-014）
- [X] T036 [P] [US1] `IIT/InstallScenarioTests.cs`：US1-AS1～AS8 每一個情境一個測試（quickstart §2 表格），比對 002 快照、lock 檔（去掉 `installedAt`）與結束碼；`--format json` 輸出以 `installer-result.schema.json` 驗證；結果顯示 `minCli`（SH-W011，FR-018a）
- [X] T037 [P] [US1] `IIT/SubdirectoryAndWorktreeTests.cs`：在 repo 子資料夾執行 → 寫到根目錄；在 worktree 中執行 → 交易與鎖在實際 git-dir

### 實作

- [X] T038 [US1] `A/InstallPlanner.cs`：依 lock 檔、磁碟狀態與套件內容算出 `FileChange` 清單與結果（data-model §3、§5）
- [X] T039 [US1] `A/InstallUseCase.cs`：contracts/cli-installer.md install 步驟 6–10；每個單位一個交易，同一 Skill 的 codex（原生）＋antigravity 同一個交易（FR-010）
- [X] T040 [US1] `src/SkillHub.Cli/CliApp.cs` 接上 `install`；組合 Infrastructure；`InstallerWriters` 完成 install 輸出
- [X] T041 [US1] 稽核：`InstallUseCase` 每個單位寫一筆（成功與失敗），失敗寫入 → SH-W006

**Checkpoint**: US1 可獨立展示（MVP）。

---

## Phase 4: User Story 2 — 不可信或不完整的內容一律不安裝（P1）（1.5 人天）

**Goal**: 每一種拒絕情境都失敗、錯誤碼正確、專案沒有任何變動。

**Independent Test**: quickstart §3 全部情境，前後 `RepoSnapshot` 相同。

### 測試（先寫）

- [ ] T042 [P] [US2] `IIT/RejectionScenarioTests.cs`：US2-AS1～AS8（sha256 不符、非允許來源、不支援 CLI、已下架、非 SkillHub 檔案衝突 SH-E005 與 `--force` 覆蓋 SH-W010、寫入中途失敗、專案設定擴增允許清單、套件越界／符號連結／大小不符），每個都以 `RepoSnapshot` 比對前後
- [ ] T043 [P] [US2] `IIT/RejectionScenarioTests.cs`（SC-002 其餘）：Skill 不存在、網路逾時（重試 3 次後 SH-E006）、非 Git repo、寫入鎖逾時（另一個 `FileWriteLock` 持有中）、lock 檔損毀、index 損毀或 `schemaVersion: "2.0"`（快取不被覆寫）、`AGENTS.md` 區塊損毀；多種錯誤同時發生時結束碼依優先順序
- [ ] T044 [P] [US2] `IIT/RedirectAndSecretTests.cs`：轉址到 `release-assets.githubusercontent.com` 成功且無 `Authorization`；轉址到不允許的主機、`http` → SH-E004；`auth: github` 時 Token 只送到 `api.github.com`；`GH_TOKEN` 假值不出現在專案、快取、稽核、stdout、stderr（`--verbose`）（SC-009）
- [ ] T045 [P] [US2] `IIT/WriteTargetLinkTests.cs`：`.claude/skills` 是指向 repo 外的符號連結（Windows 未開開發人員模式時略過並標示）→ SH-E003，repo 外沒有新檔案

### 實作

- [ ] T046 [US2] `InstallPlanner` 加入衝突檢查（lock 檔沒有記錄的既有檔案 → SH-E005，列出全部；`--force` 時覆蓋並列出 SH-W010）
- [ ] T047 [US2] `A/RegistryAccess.cs` 補齊：套件 `url` 必須以該 Registry 的 `packageUrlPrefix` 開頭（FR-007a）；錯誤訊息只顯示主機名稱，不顯示含簽章的網址
- [ ] T048 [US2] `A/Ports/IGitHubTokenSource.cs`、`I/GitHubAssetResolver.cs`、`I/EnvironmentTokenSource.cs`、`src/SkillHub.Cli/Adapters/GitCredentialSource.cs`（research R6：`GH_TOKEN` → `GITHUB_TOKEN` → `git credential fill`；只送給 `api.github.com`；`git` 只在組合根啟動，QA F1）
- [ ] T049 [US2] 依 T042–T045 的失敗修正 Phase 2 元件；確認每個拒絕路徑都寫稽核

**Checkpoint**: US1＋US2 完成＝ MVP 可交付給 QA 驗收（F04 install＋F06）。

---

## Phase 5: User Story 3 — 更新與移除（P2）（2.0 人天）

**Goal**: `update`、`uninstall` 依 FR-013–FR-015，只動 SkillHub 安裝的檔案。

**Independent Test**: 安裝舊版後在假 Registry 發佈新 minor／major／預發布並下架部分版本，執行更新與移除（quickstart §4）。

### 測試（先寫）

- [ ] T050 [P] [US3] `UT/Application/Installer/UpdatePlannerTests.cs`：新版本沒有的舊檔刪除（共用檔參照計數保護）；`Missing` 時即使已是最新也補回；`Modified` → SH-E011，`--force` 繼續；沿用 lock 檔的 codex 方式；只指定 codex 或 antigravity 其中一個而另一個也已裝 → SH-E009；指定未安裝的 Skill 或 CLI → SH-E012 且整個指令不改動；lock 檔來源不在允許清單 → SH-E004
- [ ] T051 [P] [US3] `UT/Application/Installer/UninstallPlannerTests.cs`：只刪 lock 檔記錄的檔案；使用者自己的檔案保留；`createdDirectories` 變空才刪（由深到淺），不空的留在清單；`AGENTS.md` 只移除區塊與分隔空行，SkillHub 建立且變空 → 刪檔；只移除共用檔的其中一個 CLI 時不檢查修改、不刪檔；最後一份 Skill → 刪 lock 檔；未安裝 → SH-E012（QA 提醒 3）
- [ ] T052 [P] [US3] `IIT/UpdateScenarioTests.cs`：US3-AS1～AS4、AS6～AS8、AS11；`update` 未指定 Skill 時逐一列出結果；lock 檔沒有 Skill → 「沒有已安裝的 Skill」結束碼 0；新版本不支援某個 CLI → SH-W008
- [ ] T053 [P] [US3] `IIT/UninstallScenarioTests.cs`：US3-AS4、AS5、AS9、AS10；SC-003 往返（含 QA 提醒 1：Skill A、B 共用 `.claude/skills/` 與 `AGENTS.md`，先移除 A 再移除 B → 回到安裝前狀態）；`uninstall` 不連網（假 handler 收到 0 個請求）

### 實作

- [ ] T054 [US3] `A/UpdatePlanner.cs`、`A/UpdateUseCase.cs`（contracts/cli-installer.md update 步驟 6–10）
- [ ] T055 [US3] `A/UninstallPlanner.cs`、`A/UninstallUseCase.cs`（uninstall 步驟 6–9）
- [ ] T056 [US3] `CliApp` 接上 `update`、`uninstall`；`InstallerWriters` 輸出 `updated`／`removed`／新 major 提示（SH-W002）／下架（SH-W003）

**Checkpoint**: US1–US3 可獨立運作。

---

## Phase 6: User Story 4 — 查看已安裝與搜尋 Registry（P3）（1.0 人天）

**Goal**: `list`、`search`，含離線與機器可讀輸出。

**Independent Test**: 兩份已安裝 Skill（其中一份之後被下架、一份檔案被修改），執行 `list`、`search`（含離線）（quickstart §5）。

### 測試（先寫）

- [ ] T057 [P] [US4] `UT/Application/Installer/ListUseCaseTests.cs`：狀態、可用更新（同 major／新 major）、下架原因；離線有快取 → SH-W004，沒有 → SH-W005 且 `update: null`，結束碼 0；來源不在允許清單 → SH-W013；組織或使用者設定無效 → SH-W014，本機狀態照常、結束碼 0（QA F7）；不取寫入鎖
- [ ] T058 [P] [US4] `UT/Application/Installer/SearchUseCaseTests.cs`：名稱、說明、負責人不分大小寫子字串；沒有關鍵字列全部；只有預發布 → 顯示最新預發布並標示；全部下架不顯示；`stale`；沒有結果 → 空清單結束碼 0；離線無快取 → SH-E006；在 Git repo 外執行照常（只用組織／使用者設定）；lock 檔損毀不影響 `search`（QA F5）
- [ ] T059 [P] [US4] `IIT/QueryScenarioTests.cs`：US4-AS1～AS4；每個指令的 `--format json` 以 schema 驗證；`--ci` 與 `--format json` 只差 `mode`（SC-010）；另一個程序持有寫入鎖時 `list`、`search` 照常

### 實作

- [ ] T060 [US4] `A/ListUseCase.cs`、`A/SearchUseCase.cs`
- [ ] T061 [US4] `CliApp` 接上 `list`、`search`；`InstallerWriters` 完成兩者的文字與 JSON 輸出

**Checkpoint**: 全部 User Story 完成。

---

## Phase 7: Polish & Cross-Cutting Concerns（0.5 人天，另有等 003 的項目）

- [ ] T062 [P] `IIT/OfflineAndAuditTests.cs`：SC-008（離線從快取重新安裝、快取被改一個位元組 → SH-E003）、SC-009（每次 install／update／uninstall 成功與失敗都有稽核；非 Git repo（SH-E014）時 `repo`、`registry` 為 `null`，QA F7）；JSON 頂層 `errors[]` 與 `results: []`：install 找不到 Skill（SH-E001）、index 損毀（SH-E017）、離線無快取（SH-E006）、`uninstall foo` 未安裝（SH-E012）
- [ ] T063 [P] `IIT/ConcurrencyTests.cs`：兩個 `install` 同時對同一專案執行，一個成功、一個等待後成功或 SH-E018，lock 檔不損毀（FR-012）；中斷模擬（交易套用到一半丟棄程序狀態）→ 下次指令 SH-W012 復原
- [ ] T064 [P] `IIT/InstallPerformanceTests.cs`：單一 Skill 安裝到一個 CLI ≤ 5 秒（SC-005）
- [ ] T065 [P] `IIT/CrossOsDeterminismTests.cs`：lock 檔（去掉 `installedAt`）與安裝檔案的 sha256 等於寫死的期望值，雙 OS CI 都要通過（SC-006）
- [ ] T066 [P] `IIT/ProcessSmokeTests.cs`：以真的 `skillhub` 執行檔（子程序）跑不需要網路的情境：參數錯誤 64、非 Git repo 8、`list` 空清單 0
- [ ] T067 [P] `README.md` 新增「安裝 Skill」一節（global tool 安裝方式、5 個指令、允許清單設定位置，連到 quickstart 與 contracts）
- [ ] T068 依 quickstart §1–§6、§9 從頭演練一次，結果回寫開發回報；回寫 research.md（與計畫不同的取捨）
- [ ] T069 **（等 003 Phase B：003 T074–T077、T088–T092）** `IIT/RegistryEndToEndTests.cs`：用 003 `FileReleaseStore`／`FileIndexStore` 發佈 3 份種子 Skill，再以 004 安裝到各自宣告的 CLI（SC-001，quickstart §7）
- [ ] T070 **（實機，需要安裝三個 CLI；未測時標示「未測」）** quickstart §8：SC-007

---

## Dependencies & Execution Order

### Phase 相依

- Phase 1 → Phase 2 → US1（Phase 3）→ US2（Phase 4）→ US3（Phase 5）→ US4（Phase 6）→ Polish。
- US2 的測試使用 US1 的 `install`，所以排在 US1 之後；US3 使用 install 建立初始狀態；US4 只需要 Phase 2 與 install，可以與 US3 平行。
- T069 等 003 Phase B；T070 等實機環境。其他任務不依賴 003 程式。

### 每個 Phase 內

- 測試先寫並確認失敗，再實作。
- 同一 Phase 中標 [P] 的測試可以平行撰寫；實作中 Domain 類別（T022–T028）可平行，`TransactionRunner`（T029）在 port 之後。

### 平行範例（Phase 2）

```text
T008 RepoLocatorTests ─┐
T010 RegistryIndexReaderTests ─┤
T012 PackageEntryRulesTests ─┤→ 對應的 D/ 與 I/ 實作（T022–T032）
T014 VersionSelectorTests ─┤
T015 AgentsMdDocumentTests ─┘
```

## Implementation Strategy

1. **MVP**＝Phase 1＋2＋US1＋US2：可以安全地安裝（含 F06 完整性與來源），交給 QA 開始寫驗收測試。
2. 再加 US3（更新與移除）、US4（查詢）。
3. 003 Phase B 完成後補 T069 端到端；實機 T070 由有三個 CLI 的人執行。

### 估時

| Phase | 任務 | 數量 | 人天 |
| --- | --- | --- | --- |
| 1 Setup | T001–T005 | 5 | 0.5 |
| 2 Foundational | T006–T034 | 29 | 3.5 |
| 3 US1 | T035–T041 | 7 | 2.0 |
| 4 US2 | T042–T049 | 8 | 1.5 |
| 5 US3 | T050–T056 | 7 | 2.0 |
| 6 US4 | T057–T061 | 5 | 1.0 |
| 7 Polish | T062–T070 | 9 | 0.5（T069、T070 另計，依 003 與實機排程） |
| **合計** | | **70** | **11.0** |

roadmap F04＋F06 原估 5＋1＝6 人天；差異來自 QA 第 1 輪後明確化的需求（三層允許清單、逐次轉址、交易日誌與中斷復原、`AGENTS.md` 區塊合併、共用檔參照計數、離線快取），需 PM 核准（plan 待決事項 1）。
