# Research: Skill Registry 與 CI 品質閘門（003-registry-ci-gate）

**Feature**: 003-registry-ci-gate | **Owner**: Developer | **Date**: 2026-12-04
**Spec**: [spec.md](./spec.md) @ `efddac8`；QA DoR READY（`checklists/quality.md` 26/26 @ `a00e049`）

每一項的格式：**Decision**（決定）／**Rationale**（理由）／**Alternatives**（考慮過但不採用）。
外部事實的查證日期都是 2026-12-04；實作時（tasks 中標示「查證」的任務）要再確認一次版本號並回寫本檔。

---

## R1. 程式放在哪裡：新增一個 CI 專用的組合根 `SkillHub.Registry.Cli`

- **Decision**：規則放 `SkillHub.Domain/Registry/`，流程放 `SkillHub.Application/Registry/`，HTTP 介接（GitHub、NuGet、npm）放 `SkillHub.Infrastructure/Registry/`。新增一個主控台專案 `src/SkillHub.Registry.Cli`（組件名稱 `skillhub-registry`），只在 CI 與本機演練使用，提供 `gate`、`publish`、`index`、`coverage` 等指令（[contracts/registry-cli.md](./contracts/registry-cli.md)）。
- **Rationale**：
  - `skillhub`（`SkillHub.Cli`）是要發給一般使用者的工具，004 會在上面加安裝指令。發佈、GitHub Token、授權查詢這些只有 CI 需要，放進去會讓一般使用者的工具多出不需要的權限與相依。
  - Clean Architecture 依賴方向不變：`Registry.Cli → Application → Domain`，Infrastructure 實作 Application 的 port。
  - 001 的格式驗證直接以 in-process 呼叫同一個 `ValidateSkillsUseCase`，不另寫規則（FR-002）。
- **Alternatives**：
  - 在 `skillhub` 加 `registry` 子指令：一般使用者的工具會帶著 GitHub API 與發佈邏輯，不採用。
  - 全部寫成 GitHub Actions 的 shell／PowerShell 腳本：規則無法用 xUnit 在本機驗證，不符合 Success Criteria「本機可驗證才能 Go」。

## R2. 只有組合根可以啟動外部程序（git）

- **Decision**：需要 git 資訊（PR 變更清單、tag 指向的 commit 是否在 main 上、指定 commit 的檔案內容）時，Application 只依賴 `IGitRepository` port；實作 `GitCli` 放在 `SkillHub.Registry.Cli/Adapters/`，用 `System.Diagnostics.Process` 執行固定的 `git` 指令（參數陣列，不經 shell）。gitleaks **不**由 .NET 啟動，見 R5。
- **Rationale**：001 的架構測試 `NoScriptExecutionTests` 規定 Domain／Application／Infrastructure 不可參考 `System.Diagnostics.Process`（FR-005「驗證不執行腳本」）。git 是工具本身的資料來源，不是 Skill 的腳本；放在最外層並以架構測試限制「只能啟動 `git`」，既不破壞既有保證，也能用真實的暫存 git repo 做整合測試。
- **Alternatives**：
  - LibGit2Sharp：多一個原生相依（含各 OS 原生函式庫），對 3 個查詢來說太重。
  - 讓 workflow 先把 git 結果寫成檔案再交給工具：tag 是否在 main 上這類判斷會變成「信任外部輸入」，本機也很難完整演練 SC-005。

## R3. 套件與 index.json 放在 GitHub Release；不啟用「Immutable releases」

- **Decision**：
  - 每個「Skill 名稱 + 版本」一個 GitHub Release（tag＝`<name>@<version>`），資產為每個 CLI 一個 `.zip` 套件，加上一份 `release-record.json`（發佈紀錄）。
  - index.json 放在固定 tag `registry-index` 的 Release，資產名稱固定 `index.json`。下載網址：`https://github.com/<owner>/<repo>/releases/download/registry-index/index.json`。
  - **不**啟用 GitHub 的 Immutable releases。「已發佈不可覆蓋」由 (a) 發佈工具在任何寫入前先查「這個 tag 已經有公開的 Release」就失敗（SH-E324）、(b) GitHub Ruleset 保護 `*@*` tag 不可更新或刪除、(c) Release 寫入權限只給 workflow，三者共同保證。
- **Rationale**：
  - 這是 spec Clarification 的決定（PM 採建議方案）。
  - 查證（2026-12-04）：GitHub Immutable releases 已 GA（2025-10-28）。啟用後「發佈後的 Release 不能再新增、替換、刪除資產」，draft 仍可修改，正好對應 FR-014／FR-015。但這個設定是整個 repo（或組織）生效，**固定位置的 `registry-index` Release 也會被鎖住，index.json 就無法更新**。要兩者兼得，index.json 必須搬到 Release 以外（例如 GitHub Pages）。這會改變 spec 已定案的位置，所以本計畫維持 spec。**2026-12-04 PM 決議：不啟用 Immutable releases**（見 plan.md「待決事項與決議」第 1 項）。
- **Alternatives**：
  - GitHub Packages／NuGet feed：三種 CLI 套件不是 .NET 套件，下載需要 Token，不採用。
  - 自架套件伺服器：spec 明定不另外架。

## R4. 發佈的「全有或全無」：draft Release 當暫存區

- **Decision**：發佈順序（細節見 [contracts/registry-cli.md](./contracts/registry-cli.md) `publish`）：
  1. 解析 tag、找 Skill、檢查版本一致、tag 在 main、沒有 `+build`、還沒有公開的 Release。
  2. 重跑 FR-002～FR-008 與 FR-007a 全部檢查（FR-012，QA 提醒 1）。
  3. 呼叫 002 轉換器輸出到暫存資料夾，打包、計算 sha256。
  4. 建立（或覆寫既有的）**draft** Release，上傳所有套件與 `release-record.json`，再逐一下載回來比對 sha256。
  5. 進入 index 寫入的序列化區段（R6）：把 Release 改為公開 → 重新產生 index.json → 結構驗證 → 寫入。
  6. 任何一步失敗：還沒公開前，刪除 draft（清除失敗不影響下次，因為步驟 4 會覆寫 draft）；已公開但 index 寫入失敗，**補償**：把 Release 改回 draft，index.json 不動（constitution「狀態異動須可逆或有補償步驟」）。
- **Rationale**：draft Release 對外不可見、資產網址不公開，等於 spec 的「未公開的暫存狀態」；「已發佈」＝公開 Release 且已在 index.json（FR-014）。
- **Alternatives**：先上傳到 Actions artifact，再一次建立公開 Release：Release 建立和資產上傳是多個 API 呼叫，仍然不是原子操作，而且多一次搬運。

## R5. 機密掃描：直接使用 gitleaks 執行檔（不使用 gitleaks-action）

- **Decision**：
  - workflow 下載 gitleaks **v8.30.1**（2026-03 發佈，MIT）的 Linux 執行檔，**以官方 checksums 檔比對 sha256 後**才執行。T006（2026-12-04）以 GitHub API 再查一次：最新版仍是 v8.30.1，下載網址 `https://github.com/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_x64.tar.gz`，checksums 檔 `…/v8.30.1/gitleaks_8.30.1_checksums.txt`。
  - 三個地方執行 gitleaks（寫法見 contracts/ci-workflows.md「gitleaks 步驟」）：
    1. `ci.yml` 的 `secrets` job：掃描每個 PR／push 的變更 commit，有命中就失敗。這是所有 PR 的必要檢查（`secrets`），涵蓋 SkillHub 程式碼本身（FR-022）。
    2. `registry-gate.yml` 的 `gate` job：PR diff 一份（FR-003）＋**整個 `skills/` 一份**（Skill 任一檔案有變更就整份重檢）。
    3. `registry-publish.yml`：整個 `skills/` 一份。
  - 第 2、3 點都**只掃整個 `skills/`、只產生一份報告**，由工具依受影響 Skill（publish 時依 tag 的 `name`）篩選命中。shell 不需要重寫 `ChangedSkillResolver` 的定位邏輯，多個 Skill 也不會互相覆蓋報告（QA analyze F3）。兩份報告中同一命中以（檔案、行號、規則）去除重複。
  - 一律加 `--redact=100`，輸出 JSON 報告。
  - `skillhub-registry gate --secrets-report <file>` 讀報告併入 Gate Report。讀取時**只取檔案、行號、規則 ID**，丟棄 `Match`、`Secret` 欄位，所以即使 gitleaks 沒遮蔽，結果與日誌也不會有原文（FR-003）。
  - 報告不存在、格式錯誤、gitleaks 結束碼不是 0／1 → SH-E313，判定失敗（FR-010）。
  - 設定檔 `.gitleaks.toml`、忽略清單 `.gitleaksignore` 由安全負責人保護（FR-005a）。
- **Rationale**：constitution 資安紅線指定 gitleaks。查證：官方 gitleaks-action 在**組織 repo 需要付費授權金鑰**，並會把授權驗證資料送到第三方服務；直接用 CLI 執行檔沒有這個限制。由 workflow 執行、.NET 只讀報告，也符合 R2 的程序啟動限制。
- **Alternatives**：Betterleaks（gitleaks 作者的新專案）、TruffleHog：constitution 已指定 gitleaks，不換。

## R6. index.json 寫入序列化（FR-020，QA 提醒 3）

- **Decision**：三層保護：
  1. **永遠整份重新產生**：index.json 是「公開 Release 的 `release-record.json` ＋ main 上的 `registry/deprecations.json` ＋ UTC 日期」的純函式，任何寫入者都從來源資料重建，不在舊 index.json 上「加一筆」。所以只要寫入不交錯，就不會蓋掉別人的結果。
  2. **GitHub Actions concurrency group**：發佈的 index 區段、每日 stale 重算、下架後更新，三個 job 都用同一個 `concurrency: { group: skillhub-registry-index, cancel-in-progress: false, queue: max }`。查證：2026-05-07 起 concurrency group 支援 `queue: max`（最多 100 個排隊）；沒有設定時，新的排隊者會取消舊的排隊者。實作時（T080）以官方文件再確認語法。
  3. **樂觀鎖**：`IIndexStore.ReadAsync` 回傳內容與版本標記（GitHub 資產 id＋`updated_at`；本機檔案版為 sha256）。寫入前再讀一次標記，不同就重試整個「讀來源 → 產生 → 寫入」，最多 3 次；工具內等待鎖的總時間上限 10 分鐘（`--index-lock-timeout`），逾時回 SH-E327、結束碼 32，index.json 不變，可重新執行。
- **本機自動化驗證**（不需要 GitHub）：`FileIndexStore`（以 `FileStream` 獨占鎖＋sha256 版本標記）搭配多工作並行測試：兩個 tag 同時發佈、發佈與 stale 重算同時、發佈與下架同時、鎖等候逾時。驗證最終 index.json 同時包含所有已完成的變更、逾時者失敗且 index.json 仍可通過結構驗證（[quickstart.md](./quickstart.md) §7）。
- **Alternatives**：把 index.json commit 到一個分支、靠 git push 的 fast-forward 檢查當鎖：可行，但改變 spec 定案的位置，也讓 main 以外多一條受保護分支，不採用。

## R7. 套件格式與可重現（FR-013、SC-004）

- **Decision**：每個 CLI 一個 `.zip`，檔名 `<name>-<version>-<cli>.zip`。
  - 用 `System.IO.Compression.ZipArchive`，**所有項目用 `CompressionLevel.NoCompression`（stored）**。
  - 項目依相對路徑（`/` 分隔）序數排序；每個項目的時間固定為 `1980-01-01T00:00:00`（ZIP 可表示的最早時間）；`ExternalAttributes = 0`；只有檔案，不寫資料夾項目；不加註解。
  - 內容就是 002 轉換器輸出資料夾裡該 CLI 的檔案（002 FR-007 已保證文字檔 UTF-8 無 BOM、LF；附帶腳本原樣）。
- **Rationale**：.NET 8 在 Windows 使用內建的 zlib 分支、在 Linux 使用系統 zlib，壓縮後的位元組不保證相同；改用 stored 就與壓縮實作無關。Skill 檔案很小，不壓縮的成本可以忽略。CI 在 Windows 與 Linux 都跑「同一份 fixture 產生的 sha256 必須等於測試中寫死的期望值」。
- **Alternatives**：tar.gz：gzip 標頭含時間與 OS 欄位，也有壓縮實作差異；`.tar` 不壓縮可行，但 Windows 使用者解壓縮不如 zip 方便。

## R8. 危險指令比對（FR-004、FR-005）

- **Decision**：
  - 清單是一份由安全負責人保護的機器可讀檔 `registry/policy/dangerous-commands.json`（初始內容與規則寫在 [contracts/dangerous-commands.md](./contracts/dangerous-commands.md)）。每條規則：`id`、說明、類別、.NET 正規表示式（一律 `IgnoreCase | CultureInvariant`，並設定 1 秒逾時防止 ReDoS）。
  - 逐行掃描 Skill 資料夾內**所有檔案**（含 `SKILL.md` 的描述資訊與指令內容、`tests/fixtures/`）。命中單位是「檔案＋行號＋規則」。
  - 例外比對：例外清單（[contracts/registry-files.md](./contracts/registry-files.md) §1）每筆有 `file`、`line`（整行內容）、`reason`。命中所在行的內容（去掉行尾 `\r`／`\n`，其他字元一律保留）與某一筆 `file`＋`line` **完全相同（序數比較）**就算有登記。同一行有多條規則命中，一筆登記涵蓋整行。
  - 例外清單有任何一筆沒有對應到任何命中 → 警告 SH-W302（過期項目），不擋合併。
- **Rationale**：spec 要「整行逐筆精確比對」，只要那一行改了一個字就必須重新登記並重新經安全負責人核准。正規表示式能涵蓋大小寫、別名、參數順序（例如 `rm -fr`、`rm -r -f`）。
- **Alternatives**：以 PowerShell AST／bash parser 解析：只涵蓋兩種語言，Markdown 指令內容也無法解析，不採用。

## R9. 授權與套件存在性查詢（FR-006）

- **Decision**：
  - 掃描 Skill 資料夾內的相依宣告檔：npm 的 `package.json`（`dependencies`、`devDependencies`、`optionalDependencies`、`peerDependencies`）、`package-lock.json`（v2／v3 的 `packages` 區段＝含間接相依）；NuGet 的 `*.csproj`／`*.fsproj`／`Directory.Packages.props` 的 `PackageReference`／`PackageVersion`、`packages.config`、`packages.lock.json`（含 `Transitive`）。
  - **NuGet Central Package Management**（QA analyze F7）：`.csproj` 的 `<PackageReference Include="X" />` 沒有 `Version` 時，版本取自同一 Skill 資料夾內、從該 `.csproj` 所在資料夾往上（不超出 Skill 資料夾）最近的 `Directory.Packages.props` 的 `<PackageVersion Include="X" Version="…" />`；有 `VersionOverride` 時以它為準。找不到版本 → SH-E307（訊息「找不到套件 X 的版本」），回報位置是 `.csproj` 的那一行。`Directory.Packages.props` 中沒被任何 `.csproj` 使用的 `PackageVersion` 也照樣檢查（它是宣告）。
  - 「確定版本」：npm 只接受精確 SemVer（不可有 `^`、`~`、`>`、`*`、`x`、`latest`、URL、`file:`、`git+`）；NuGet 接受 `1.2.3` 與 `[1.2.3]`，拒絕區間 `[1,2)`、浮動 `1.*`。不確定 → SH-E307。
  - 查詢來源（只用官方公開 API，不需要 Token）：
    - npm：`https://registry.npmjs.org/<name>/<version>` 的 `license` 欄位（SPDX 運算式）。
    - NuGet：`https://api.nuget.org/v3/registration5-gz-semver2/<id-lowercase>/<version>.json` → `catalogEntry` 的 `licenseExpression`。只有 `licenseUrl`（舊格式）或內嵌授權檔 → 視為「查不到授權」SH-E305。
  - 套件或版本 404 → SH-E306；逾時（10 秒）、5xx、連線失敗重試 3 次（1s、2s、4s）後仍失敗 → SH-E312（外部服務問題，可重新執行；FR-010 不可預設通過）。
  - SPDX 運算式自行解析（只需要 `AND`、`OR`、括號、`WITH`，`WITH` 例外子句連同主授權一起判斷）：`OR` 任一在核准清單即可；`AND` 每一個都要在核准清單（spec FR-006）。
  - 核准清單 `registry/policy/approved-licenses.json`，初始為 MIT、Apache-2.0、BSD-2-Clause、BSD-3-Clause、ISC、0BSD（ISC、0BSD 為寬鬆授權，與前四者同類。2026-12-07 使用者核准，正式列入）。
  - 同一次執行內以 `(registry, name, version)` 快取查詢結果。
- **Rationale**：只用官方 registry、不需 Token，CI 與本機行為一致；測試以假 `HttpMessageHandler` 驗證所有分支，包括逾時。
- **Alternatives**：ClearlyDefined、deps.dev：多一個第三方依賴且資料延遲，不採用；`dotnet list package --vulnerable`／`npm view`：需要安裝工具與啟動程序，違反 R2。

## R10. 負責人團隊、名稱唯一、編碼（FR-007、FR-007a、FR-008）

- **Decision**：
  - 核准團隊清單 `registry/policy/approved-teams.txt`：一行一個 `@<org>/<team>`，`#` 開頭為註解，比對不分大小寫（GitHub 團隊 slug 不分大小寫）。行號取 001 驗證結果中 `owner` 值的行號。
  - 名稱唯一：掃描 `skills/` 下所有 `SKILL.md`（沿用 001 的 `FileSystemSkillLocator`），以 `name` 序數比較分組；PR 中受影響的 Skill 只要有重名就失敗並列出所有衝突路徑（SH-E308）。
  - 編碼：檔案含 `0x00`，或以 `UTF8Encoding(false, throwOnInvalidBytes: true)` 解碼失敗 → SH-E310。UTF-8 BOM 允許。0 byte 檔案視為合法 UTF-8。
- **Rationale**：spec 明定「比對 repo 內核准團隊清單，不依賴組織 API 權限」。001 的 SH-E102 只檢查 `SKILL.md` 本身，003 擴大到資料夾內所有檔案。

## R11. 變更的 Skill 如何判定（FR-002、Edge Cases）

- **Decision**：`git diff --name-status --no-renames <merge-base>..<head>`。每個變更路徑往上找最近一個含 `SKILL.md` 的 `skills/` 下資料夾（在 head 找；head 沒有就在 base 找＝被刪除）。
  - 新增／修改 → 該 Skill 整份做所有檢查。
  - 整個 Skill 資料夾被刪除，而且該名稱在 index.json 有任何已發佈版本 → SH-E311（請改用下架流程）。index.json 讀不到時（Phase A 尚未有發佈）視為沒有已發佈版本。
  - 已發佈的 Skill 內容有變更但 `version` 沒提高（等於 index.json 中某一已發佈版本）→ SH-W303，不擋。
  - 不在 `skills/` 下的變更只做機密掃描（FR-003 涵蓋 PR 所有變更檔案）；若是 FR-005a 的保護檔，Gate Report 加 SH-W305 提醒需要安全負責人核准（真正擋合併的是 CODEOWNERS）。
- **Rationale**：rename 拆成刪除＋新增，避免「改資料夾名稱」繞過刪除檢查。

## R12. Gate Report 呈現（FR-009）

- **Decision**：同一份結果輸出三種形式：
  1. `gate-report.json`（[contracts/gate-report.schema.json](./contracts/gate-report.schema.json)），上傳為 workflow artifact，保留 90 天。schema 中的選填屬性（`field`、`rule`、`package`、`related`、`skippedReason`）沒有值時**省略不輸出**（`JsonIgnoreCondition.WhenWritingNull`），不輸出 `null`；schema 明定可為 `null` 的屬性（`base`、`name`、`package.license`）則照常輸出 `null`（QA analyze F7）。
  2. Markdown 摘要寫到 `$GITHUB_STEP_SUMMARY`（每個 Skill 一張表：檢查項目、結果、檔案、行號、原因、修正方式；採用的例外另列一節並加上「須安全負責人核准」）。
  3. 每筆錯誤輸出 GitHub workflow annotation（`::error file=…,line=…,title=SH-E302::…`），在 PR 的「Files changed」直接標在該行。
- 訊息內容一律經過跳脫（`%`、`\r`、`\n`、`::`），避免 Skill 內容注入 workflow 指令。
- **Rationale**：不需要 PR 留言權限（fork PR 的 Token 是唯讀），作者在 PR 的 Checks 頁就看得到。
- **Alternatives**：機器人留言：需要寫入權限，fork PR 拿不到。

## R13. 程式碼 CI 與覆蓋率（FR-022、FR-023、US4）

- **Decision**：
  - `.github/workflows/ci.yml` 有兩個 job：
    - `build-test`：matrix `windows-latest`、`ubuntu-latest`；步驟：checkout → setup-dotnet（`global.json`）→ setup-node 24（前端）→ `dotnet build SkillHub.sln -c Release` → `dotnet test SkillHub.sln`（`--collect:"XPlat Code Coverage"`、`--logger trx`）→ `npm ci && npm test`（`src/SkillHub.Web.Client`）→ 覆蓋率與略過數檢查。
    - `secrets`：`ubuntu-latest`，gitleaks 掃描本次變更的 commit，有命中就失敗（R5 第 1 點）。
  - **`SkillHub.sln` 必須包含 QA 的驗收測試專案** `tests/acceptance/SkillHub.AcceptanceTests`（目前沒有；T001 加入）。否則 `dotnet test SkillHub.sln` 會靜默漏跑驗收測試，其中 1 個符號連結測試也就無法在 CI 補測（QA analyze F1）。只修改 sln 的專案清單，不動驗收測試專案內容（QA 權責）。
  - **覆蓋率量測方式**（spec 要求寫在 plan）：coverlet.collector（已在 `Directory.Packages.props`）每個測試專案產生 Cobertura；`skillhub-registry coverage --threshold 80 --assemblies SkillHub.Domain,SkillHub.Application <cobertura...>` 依「組件＋原始檔＋行號」合併所有報告（同一行任一報告有命中就算有覆蓋），分別計算 Domain 與 Application 的行覆蓋率，任一低於 80% 結束碼 33。
  - **略過數 0**：`skillhub-registry coverage` 同時讀所有 `.trx`，`--max-skipped 0` 時任一略過就失敗並列出測試名稱（FR-023）。GitHub 的 Windows runner 以系統管理員執行、Linux 不需權限，兩者都能建立符號連結，所以 001／006 的 5 個 `SymlinkFact` 都會實際執行。
- **版本查證（T006，2026-12-04，GitHub API `releases/latest` 與 tag 指向的 commit）**：workflow 一律以下列 commit SHA 釘選，註解寫版本號。

  | action | 版本 | commit SHA | 發佈日 |
  | --- | --- | --- | --- |
  | `actions/checkout` | v7.0.1 | `3d3c42e5aac5ba805825da76410c181273ba90b1` | 2026-07-20 |
  | `actions/setup-dotnet` | v6.1.0 | `0f4a354dd5547a28c70b7853dbd95d5b67886e73` | 2026-11-03 |
  | `actions/setup-node` | v7.2.0 | `8fccf151e3ba8038c300f83b40c8fd1e94f9c5ce` | 2026-12-02 |
  | `actions/upload-artifact` | v7.0.2 | `cf430e030ddbb5b0abf93d22962f4752f3646cd9` | 2026-10-07 |
  | `actions/download-artifact` | v8.0.2 | `9000827ccba6bdab643e8b6fd33ac0654aef8333` | 2026-10-07 |
- **Rationale**：自己合併 Cobertura 只需要讀 XML，約百行程式，有單元測試；比引入 ReportGenerator（查證：`ReportGenerator` 5.6.1，2026-11-20，Apache-2.0；但 global tool 套件版本號查詢結果不一致）少一個需要追蹤版本的工具。
- **Alternatives**：`coverlet.msbuild` 的 `/p:Threshold`：只能對單一測試專案算，無法跨專案合併，而 Application 的覆蓋分散在單元與整合測試，不採用。

## R14. 分支保護、CODEOWNERS 與必要檢查（FR-001、FR-005a）

- **Decision**：
  - main 以 GitHub Ruleset 保護：需要 PR、需要 CODEOWNERS 審查、必要檢查 `build-test (ubuntu-latest)`、`build-test (windows-latest)`、`secrets`（以上來自 `ci.yml`）與 `gate`（來自 `registry-gate.yml`）；四個 job 名稱在所有 workflow 中唯一。禁止 force push 與刪除。Ruleset 以 JSON 匯出保存在 `.github/rulesets/main.json`、`.github/rulesets/skill-tags.json`（保護 `*@*` tag 不可更新、刪除），由 [contracts/ci-workflows.md](./contracts/ci-workflows.md) 定義，管理者在 repo 啟用時匯入。
  - `CODEOWNERS` 改為 GitHub 語法（最後符合的規則優先，與 GitLab 相同），新增 `@example-org/security-owners` 保護 FR-005a 全部 8 類檔案。實際團隊名稱由使用者提供後替換。
  - `CODEOWNERS` 屬三方共同治理檔，修改要三方核准；tasks 中標示。
- **Rationale**：分支保護只能在 GitHub 上設定，本機無法自動驗證，屬於 Success Criteria 的「GitHub 實機」層；把設定寫成檔案可以審查、可以重建。

## R15. 002 轉換器的相依（Phase B）

- **Decision**：Application 定義 port `ISkillConverter`：輸入 Skill 資料夾與 CLI，輸出「相對路徑＋位元組」清單與警告；打包由 Domain 的 `DeterministicZip` 負責。Phase B 開始時以 002 實際的 use case 實作這個 port（轉換到暫存資料夾再讀回）。002 的 plan 尚未產生，Phase B 的轉換相關任務標示「待 002 #7 完成」。
- **Rationale**：Phase A 完全不碰轉換；Phase B 其他部分（tag 解析、index 產生、sha256、Release 操作、序列化）可以先以假轉換器開發與測試，等 002 完成再接上，不必整個 Phase B 等待。

## R16. 時間與確定性

- **Decision**：
  - 時間一律 `DateTimeOffset`，寫入 JSON 時用 UTC `yyyy-MM-ddTHH:mm:ssZ`（到秒）。程式只透過 .NET 8 內建的 `TimeProvider` 取時間；測試用自寫的 `FixedTimeProvider : TimeProvider`（不引入 `Microsoft.Extensions.TimeProvider.Testing` 套件）。
  - index.json 的 `asOf` 只到「日」（`yyyy-MM-dd`，UTC）。stale 判斷：`asOf` 減去「所有未下架版本中最近一次發佈的 UTC 日期」大於 180 天才算 stale，剛好 180 天不算（FR-018）。
  - JSON 輸出用 `System.Text.Json`、屬性順序固定、`JavaScriptEncoder.Create(UnicodeRanges.All)`（中文原樣輸出，與 001 JSON 一致）、UTF-8 無 BOM、LF、2 格縮排、結尾一個換行。
- **Rationale**：只到「日」的 `asOf` 讓同一個 UTC 日重新產生的 index.json 逐位元組相同（FR-017、US3-AS4）。

## R17. 新增套件

- **Decision**：**不新增任何 NuGet／npm 套件**。HTTP 用 `HttpClient`、JSON 用 `System.Text.Json`、ZIP 用 `System.IO.Compression`、JSON Schema 驗證在測試中用手寫結構檢查＋schema 檔案本身的 draft 2020-12 語法檢查（見下）。
- **JSON Schema 驗證**：spec 要求「提供可供機器驗證的結構定義」（FR-016），schema 本身放在 contracts。工具在寫入前用 C# 型別反序列化＋`IndexInvariants` 檢查（必填、排序、sha256 格式、網址格式），測試中再以 schema 檔逐欄比對 C# 型別的屬性名稱，確保兩者不漂移。若 QA 要用通用 JSON Schema 驗證器，可在 `tests/acceptance` 自行選用（QA 範圍）。
- **Rationale**：constitution IV 要求新套件先查證；目前需求用 BCL 都能完成。

## R18. GitHub API 介接

- **Decision**：Infrastructure 中三個類別：
  - `GitHubApiClient`：用 `HttpClient` 呼叫 REST API（`2022-11-28` 版本標頭）：列出 Releases（分頁）、依 tag 取 Release（含 draft，需要 `contents: write` Token）、建立／更新／刪除 Release、上傳資產（`uploads.github.com`）、刪除與重新命名資產、下載資產。Token 只從環境變數 `GITHUB_TOKEN` 讀，絕不寫進日誌、例外訊息與 Gate Report。
  - `GitHubReleaseStore`（實作 `IReleaseStore`）與 `GitHubIndexStore`（實作 `IIndexStore`），都透過 `GitHubApiClient`。
- `GitHubIndexStore.WriteAsync` 的步驟（QA analyze F5）：
  1. 取得 `registry-index` Release；**不存在就自動建立**（公開、非預發布、`make_latest: false`、tag `registry-index` 指向 main 最新 commit），讓第一次部署只要執行一次 `registry-index` workflow 就有 `skills: []` 的 index.json（FR-017）。
  2. **先刪除殘留的 `index.next.json`**（上一次在上傳後、改名前中斷時會留下；不刪就上傳會得到 `422 already_exists`）。
  3. 上傳 `index.next.json` → 下載比對 sha256。
  4. 再讀一次 `index.json` 的版本標記（資產 id＋`updated_at`），與 `expectedToken` 不同 → 刪除 `index.next.json`，回傳 `Conflict`。
  5. 刪除舊 `index.json`（不存在則略過）→ 把 `index.next.json` 改名為 `index.json`。
  - 步驟 5 中間有短暫（一次 API 呼叫）的時間讀不到 index.json，004 的下載重試（RFC SH-E006：重試 3 次）可涵蓋；這點已寫入 [contracts/index.md](./contracts/index.md) 給 004。步驟 5 在刪除後、改名前中斷時，下一次寫入從步驟 2 開始即可恢復。
- **Alternatives**：Octokit.NET：功能遠多於需要，且要另外查證與追版本，不採用。

## R19. 日誌

- **Decision**：沿用 Serilog → stderr（`StderrSink`）。stdout 只輸出結果（`--format json` 時只有一份 JSON）。日誌不輸出 Skill 內容、命中行原文、Token、HTTP 授權標頭。

## R20. Phase 3 實作補充（2026-12-07）

implement 時確定、計畫文件沒有寫明的細節：

- **政策檔讀 head**：`gate` 從 PR head 讀 `registry/policy/*`。PR 修改政策檔時 Gate Report 有 SH-W305，合併仍需安全負責人透過 CODEOWNERS 核准。讀 base 不會更安全：workflow 本身也是從 PR 讀取，真正的保護在 CODEOWNERS（`.github/workflows/`、`registry/policy/` 都是 FR-005a 保護檔）；而讀 head 才能讓「新增核准團隊＋該團隊的 Skill」在同一個 PR 中通過。
- **format 檢查對 commit 執行**：`SnapshotFileSystem` 以 head commit 的檔案清單實作 001 的 `ISkillFileSystem`，001 規則（含腳本存在、是不是檔案、`..` 逃逸）照原樣執行，不需要 checkout；`GateFormatParityTests` 證明與 `skillhub validate` 的 (code, field, line) 相同。git 中的符號連結是內容為目標路徑的 blob，gate 把它當一般檔案（只讀內容、不跟隨）。
- **沒給 `--secrets-report` 不是參數錯誤**：依 contracts/registry-cli.md，兩個參數都沒給時照常執行，`secrets` 檢查判定 SH-E313（結束碼 30）；只有兩者同時出現才是 SH-E390。Phase 2 的參數解析原本回 64，已修正（`publish` 同樣處理，對應 publish 步驟 5「沒有報告 → SH-E313」）。
- **整合測試的假套件 registry**：`skillhub-registry` 不提供以環境變數改 npm／NuGet 網址的機制（避免 CI 被改指向其他服務）。需要假 registry 的樣本（GPL、CPM、服務無法連線）以 in-process 方式呼叫 `RegistryCliApp.RunAsync` 並注入 `HttpMessageHandler`；其他樣本照 T037 以子程序執行。UTF-16 與含 `0x00` 的樣本在測試中產生，不提交二進位檔。
- **機密命中歸屬**：受影響 Skill 資料夾內 → 該 Skill；`skills/` 以外 → `repository`；`skills/` 下但不屬於受影響 Skill 的命中，只有在 PR diff 中才放 `repository`，否則忽略（contracts/registry-cli.md）。被刪除的 Skill 只執行 `source-deletion`。
- **SH-W303 放在 `source-deletion` 檢查**：兩者都依 index.json 判斷已發佈版本，讀不到 index（404 以外）時一起回 SH-E312。
- **例外清單不是 UTF-8**：`encoding` 回 SH-E310，`dangerous-commands` 另回 SH-E303（例外清單不生效）。
- **NuGet `catalogEntry` 是網址時**：只跟隨 `https://api.nuget.org/` 的網址，其他網址視為查不到授權（SH-E305），不對任意主機發出請求。
- **CODEOWNERS 與 rulesets**：目前單人帳號 `@blackbryant`。`/skills/<…>/` 行同時列佔位團隊（與 `approved-teams.txt` 一致，T040 檢查）與 `@blackbryant`——GitHub 上不存在的團隊不算核准者，只列佔位團隊會讓該路徑沒有有效的 code owner。`main.json` 的必要檢查以 `integration_id: 15368`（GitHub Actions）綁定來源，其他 App 或 commit status 不能冒充；單人帳號無法核准自己的 PR（`require_last_push_approval`），PM 匯入時需決定是否暫時加管理者 bypass。

## R21. Phase 4 實作補充（2026-12-07）

- **Cobertura 路徑鍵**：只讀 `class` 直接底下的 `lines/line`（`method` 底下是重複資料）；相對 `filename` 在只有一個 `sources/source` 時接上該 source，分隔符號統一為 `/`，讓各測試專案的報告以相同鍵合併。
- **百分比顯示**：無條件捨去到小數 2 位，判定用整數比較（`covered × 100 ≥ threshold × total`），不會出現顯示 80% 卻未達標。
- **前端**：`build-test` 加 `actions/setup-node`（v7.2.0，SHA 已以 `gh api` 對過 tag）。`SkillHub.Web` 的建置本身會執行 `npm ci`、`npm run build`，因此 Node 必須在 `dotnet build` 之前安裝。
- **本機 T062 結果**（Windows，quickstart §1、§4）：Domain 96.69%（879/909）、Application 96.73%（534/552），都達標，不需補測試。略過 5 筆（符號連結，本機沒有建立符號連結權限）→ 結束碼 33，與 quickstart 預期相同；CI 的 Windows runner 以管理者身分執行，預期不會略過，實機結果見 1207-003-gate 報告。

## R22. Phase B 實作補充（2026-12-09）

- **zip 自行寫出結構，不用 `ZipArchive`**：.NET 的 `ZipArchive` 在中央目錄寫入「建立者作業系統」（Windows 0、Unix 3），同一份內容在兩個 OS 的位元組不同，違反 SC-004。`DeterministicZip` 直接寫 local header＋中央目錄＋EOCD：stored、UTF-8 檔名旗標、時間 1980-01-01 00:00、外部屬性 0、建立者版本 20（MS-DOS 相容）、沒有額外欄位與註解。輸出是標準 zip，`ZipArchive` 可讀（`DeterministicZipTests` 以寫死的 sha256 在雙 OS 驗證）。R7 的其餘規則不變。
- **index 不變條件的網址規則**：`IndexInvariants` 以 index.schema.json 的 `package.url` 樣式（`https://github.com/<owner>/<repo>/releases/download/<tag>/<file>.zip`）檢查。
- **本機演練的網址前綴**：`--dry-run --store` 與 `index --store` 一律用 `https://github.com/local/registry-store/releases/download/`（不可下載、但符合 schema）。`index` 的 `--store` 與 `--github` 互斥，所以兩個指令用同一個固定前綴，store 中的 index.json 才一致。
- **`publish --skip-secrets` 只允許搭配 `--dry-run`**：否則 SH-E390。演練時機密檢查為 skipped 不算失敗，其他檢查照常；CI 的 publish 一定要有 `--secrets-report`（`WorkflowContractTests` 檢查）。
- **concurrency `queue: max`**（plan 待決事項 5，T080）：2026-12-09 查官方文件 docs.github.com workflow-syntax `jobs.<job_id>.concurrency`：`queue` 可為 `single`（預設，新的排隊者取消舊的排隊者）或 `max`（最多 100 個排隊，滿了才取消），不可與 `cancel-in-progress: true` 併用，依開始等待的時間 FIFO。`registry-publish.yml`、`registry-index.yml` 依此設定。
- **GitHub 資產下載**：用資產 API（`Accept: application/octet-stream`），draft 的資產沒有公開網址；轉址到簽章網址時另發不帶 `Authorization` 的請求，Token 不會送到 GitHub API 以外的主機。GET 依 R9 重試，寫入不重試。
- **執行者**：`GITHUB_ACTOR`；本機為 `local`。發佈紀錄另寫 `$GITHUB_STEP_SUMMARY`（環境變數存在時）。


## R23. Polish 實際採用的版本與偏差（2026-12-09，T099）

- **實際使用的版本**（全部 workflow 一致；`WorkflowContractTests` 檢查以 SHA 釘選）：

  | 項目 | 版本 | 釘選 |
  | --- | --- | --- |
  | gitleaks | 8.30.1 | 官方 `gitleaks_8.30.1_checksums.txt` 以 `sha256sum --check` 驗證後才執行；一律 `--redact=100` |
  | actions/checkout | v7.0.1 | `3d3c42e5aac5ba805825da76410c181273ba90b1` |
  | actions/setup-dotnet | v6.1.0 | `0f4a354dd5547a28c70b7853dbd95d5b67886e73` |
  | actions/upload-artifact | v7.0.2 | `cf430e030ddbb5b0abf93d22962f4752f3646cd9` |

- **concurrency `queue: max`**：已確認（R22），`registry-publish` 與 `registry-index` 共用 group `skillhub-registry-index`、`cancel-in-progress: false`。
- **與 plan 的偏差**：
  - zip 自行寫出，不用 `ZipArchive`（R22，SC-004 的跨 OS 位元組一致）。
  - `publish --skip-secrets` 只能搭配 `--dry-run`（R22，PM 2026-12-09 核准）。
  - `--verbose` 的非預期錯誤（SH-E399）日誌原本輸出例外物件；改為輸出 `ToString()` 並先遮蔽 `GITHUB_TOKEN` 的值——例外訊息可能來自 `HttpClient` 或處理器，不保證不含授權資訊（T097 `LoggingSafetyTests` 發現）。
  - 效能測試（T096）放在不並行的 xUnit collection：與其他測試類別並行並收集覆蓋率時量到 7.8 秒（機器負載），單獨執行為 3.0 秒（門檻 5 秒）。
  - SH-E320 的修正建議原為「刪除這個 tag」，與「已推送的 Skill tag 不能刪除或移動」（規則集）矛盾；改為「以新的版本號打 tag」。
