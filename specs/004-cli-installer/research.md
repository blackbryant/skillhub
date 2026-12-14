# Research: CLI 安裝器（004-cli-installer）

**Feature**: 004-cli-installer | **Owner**: Developer | **Date**: 2026-12-09
**Spec**: [spec.md](./spec.md) @ `25e20d8`（QA DoR READY，`qa/1208-004-recheck.md`）

每一項：Decision／Rationale／Alternatives considered。spec 中沒有 `[NEEDS CLARIFICATION]`；以下是 spec 留給 Developer 決定的技術細節（FR-007、FR-007a、FR-008a、FR-018、Edge Cases 網路重試），以及 QA recheck 的 4 項非阻塞提醒。

---

## R1. 放在哪個程式：擴充既有 `skillhub`

- **Decision**：`install`、`update`、`uninstall`、`list`、`search` 加進既有的 `skillhub`（`src/SkillHub.Cli`，與 `validate`、`convert` 同一個程式），並把 `SkillHub.Cli.csproj` 改成 .NET global tool（`PackAsTool`、`ToolCommandName=skillhub`、`PackageId=SkillHub.Cli`）。規則放 `SkillHub.Domain/Installer/`，流程放 `SkillHub.Application/Installer/`，HTTP、檔案、快取放 `SkillHub.Infrastructure/Installer/`。
- **Rationale**：FR-001 要求以 .NET global tool 發佈；RFC §4.5 的指令都是 `skillhub <cmd>`。安裝器只讀 Registry，不需要 003 `skillhub-registry` 的寫入權限與 git 程序，所以放在一般使用者的工具中是對的（003 research R1 的分界）。
- **Alternatives**：新增 `SkillHub.Installer.Cli` 專案——多一個組合根與一個工具名稱，使用者要裝兩個工具，不採用。

## R2. 不新增 NuGet 套件

- **Decision**：只用 BCL：`HttpClient`／`SocketsHttpHandler`、`System.Text.Json`、`System.IO.Compression.ZipArchive`、`System.Security.Cryptography.SHA256`、`TimeProvider`、`FileStream`（`FileShare.None` 做寫入鎖）。版本比較沿用 003 `SemVersion`。
- **Rationale**：constitution IV 引入套件要查證；BCL 已足夠。沿用 `Directory.Packages.props` 既有的 Serilog、xUnit。
- **Alternatives**：NuGet.Versioning（SemVer）——003 已有 `SemVersion`；Polly（重試）——003 `RetryingHttp` 已有同樣的退避邏輯；Spectre.Console（表格輸出）——不需要。

## R3. 官方 Registry 位置與下載主機（FR-007a，QA recheck「GitHub Releases 實際 302 下載主機查證」）

- **查證**（2026-12-09，本機 `curl -sIL`，對公開 Release 資產，未帶任何認證）：
  `https://github.com/<owner>/<repo>/releases/download/<tag>/<file>` → `302 Found`，`Location: https://release-assets.githubusercontent.com/github-production-release-asset/…?sig=…`（短效簽章網址）→ `200 OK`。只有一次轉址。
- **Decision**：官方 Registry 的預設設定寫死在程式中（[config-and-network.md](./contracts/config-and-network.md) §2）：
  - index：`https://github.com/blackbryant/skillhub/releases/download/registry-index/index.json`（003 index.md「位置」）。
  - 套件前綴：`https://github.com/blackbryant/skillhub/releases/download/`（套件 `url` 必須以此開頭，FR-007a「同一個 Registry」）。
  - 允許的轉址主機：`release-assets.githubusercontent.com`（2026-12-09 實測）、`objects.githubusercontent.com`（GitHub 先前使用的下載主機，同屬 GitHub 官方；保留是為了 GitHub 改回舊主機時不會讓所有安裝失敗）。**已決**：使用者 2026-12-09 決定保留（QA F9）。
- **Rationale**：轉址主機只列 GitHub 官方的下載主機，不用萬用字元（`*.githubusercontent.com` 會包含 `raw.githubusercontent.com`，任何人都能放內容）。
- **Alternatives**：只列實測到的一個主機——GitHub 換主機時官方 Registry 會整個無法安裝；用萬用字元——過寬，不採用。
- **後續**：GitHub 再換主機時，使用者會看到 SH-E004（訊息含被拒絕的主機名稱），由 Developer 更新預設清單並發新版；組織層級設定可以先自行加入（§R4）。

## R4. 允許清單與設定的層級（FR-007，QA recheck 提醒 2）

- **Decision**：三層設定，只有前兩層可以定義 Registry：
  1. **組織層級**：`SKILLHUB_ORG_CONFIG` 環境變數指定的檔案；沒有設定時讀 Windows `%ProgramData%\SkillHub\config.json`、macOS／Linux `/etc/skillhub/config.json`。由 IT 以系統管理權限部署。
  2. **使用者層級**：`~/.skillhub/config.json`（Windows `%USERPROFILE%\.skillhub\config.json`；`SKILLHUB_HOME` 可改根目錄，測試用）。
  3. **專案層級**：repo 根目錄的 `.skillhub/config.json`，**只能**寫 `registry`（選擇允許清單中的一個名稱）。其他任何鍵（含 `registries`、`allowlist`、`hosts`）一律忽略並發出 SH-W007；選擇的名稱不在允許清單 → SH-E004。
  - 允許清單＝內建官方 Registry ∪ 組織層級 `registries` ∪ 使用者層級 `registries`。組織層級可以設 `"allowUserRegistries": false` 禁止使用者自行加入、設 `"disableOfficial": true` 移除官方 Registry。
  - 選用哪個 Registry：`--registry <name>` ＞ 專案 `registry` ＞ 使用者 `defaultRegistry` ＞ 組織 `defaultRegistry` ＞ `official`。
- **Rationale**：spec Clarification「專案裡的檔案可以被任何送 PR 的人修改」；只讓專案選名稱，名稱一定要先在專案以外定義。
- **Alternatives**：只支援使用者層級——組織無法統一管理內部 Registry；讓專案設定 URL 但需使用者確認——互動式確認在 CI 無法使用，且使用者習慣按「是」。

## R5. HTTP：逐次轉址檢查、重試、逾時（FR-007a、Edge Cases 網路）

- **Decision**：
  - `SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = None }`，自行跟隨轉址，最多 5 次。每一次（含第一次）都要：`https`、主機在**這個 Registry** 的允許主機（index／套件前綴的主機＋轉址主機）、預設連接埠。任一不符 → SH-E004，不送出該請求。
  - 認證標頭只送給 Registry 設定的 `auth` 主機（§R6）；轉址到不同主機時不帶任何認證（FR-007a）。
  - 逾時：每次請求 10 秒（RFC §4.6）。重試 3 次，等待 1、2、4 秒（與 003 `RetryingHttp` 相同）。
  - 可重試：連線失敗、逾時、HTTP 5xx、429；讀 **index.json** 時的 404 也重試（003 替換 index 的短暫空窗，003 index.md「位置」）。套件 404 不重試 → SH-E003（index 記錄的套件不存在，表示 Registry 內容不一致）。
  - 下載上限：讀取時超過 index 記錄的 `size` 立即中止 → SH-E003；index.json 上限 16 MiB。
- **Rationale**：`AllowAutoRedirect = true` 時 .NET 會自動跟隨，無法在每一步檢查主機。
- **Alternatives**：沿用 003 `RetryingHttp` 原樣——它不處理轉址與 404 重試；改為在 003 類別上加參數會改到 003 已完成的行為，所以 004 新增 `RegistryHttpClient`，退避表共用同一組常數。

## R6. 私人 Registry 的認證（FR-009「沿用使用者既有的 Git／GitHub 憑證」）

- **Decision**：Registry 設定 `"auth": "github"` 時：
  1. Token 來源依序：環境變數 `GH_TOKEN` → `GITHUB_TOKEN` → `git credential fill`（`protocol=https`、`host=github.com`，讀出 `password`）。都沒有 → 不帶認證（公開 Registry 照常可用；私人的會得到 404 → SH-E001／SH-E006 的訊息提示「私人 Registry 需要 GitHub 憑證」）。
  2. 私人 repo 的 `releases/download/...` 網址不接受 Token，所以 `auth: github` 時把 `https://github.com/<o>/<r>/releases/download/<tag>/<file>` 轉成 API：`GET https://api.github.com/repos/<o>/<r>/releases/tags/<tag>` 取得資產 id → `GET …/releases/assets/<id>`（`Accept: application/octet-stream`），之後轉址到下載主機時不帶 Token。`api.github.com` 只在 `auth: github` 時加入該 Registry 的允許主機。
  3. Token 只存在記憶體；日誌、錯誤訊息、稽核紀錄、快取路徑都不含 Token（FR-009、SC-009）。`git credential fill` 是唯一會啟動外部程序的地方，參數固定、不經過 shell。
  4. **放置位置**（QA F1）：Application 定義 `IGitHubTokenSource`；環境變數來源 `EnvironmentTokenSource` 在 Infrastructure；`git credential fill` 在組合根 `src/SkillHub.Cli/Adapters/GitCredentialSource.cs`（比照 003 `skillhub-registry` 的 `Adapters/GitCli.cs`），由 `skillhub` 組合兩者（環境變數優先）。Domain、Application、Infrastructure 維持完全不參考 `System.Diagnostics.Process`——既有 `NoScriptExecutionTests`、`RegistryArchitectureTests` 不必放寬；架構測試另加「`src/SkillHub.Cli` 中只有 `Adapters/GitCredentialSource.cs` 啟動程序，`FileName = "git"`、`UseShellExecute = false`」。
- **Rationale**：使用者已用 `gh auth login` 或 Git Credential Manager 登入，不需要另外設定 Token。
- **Alternatives**：只支援環境變數——要求使用者把 Token 放進環境，增加外洩機會；呼叫 `gh auth token`——要求安裝 gh，`git` 一定存在（project 範圍本來就要 Git repo）。
- **風險**：私人 Registry 實機測試需要真實私人 repo，與 003 待決事項 3 相同，未提供前標示「未測」。

## R7. 套件內容檢查（FR-008a）

- **Decision**：sha256 與 `size` 先通過，才打開 zip。每個項目：
  - 名稱以 `/` 分隔；拒絕 `\`、開頭 `/`、磁碟代號（`C:`）、空段、`.`、`..`、控制字元、Windows 不允許的字元（`<>:"|?*`）、段尾為 `.` 或空白、Windows 保留名稱（`CON`、`NUL`、`COM1` …，不分大小寫，含副檔名）。
  - 拒絕資料夾項目以外的非一般檔案：`ExternalAttributes` 高 16 位元的 Unix 檔案類型為符號連結（`0xA000`）或其他非一般檔案。
  - 不分大小寫重複的路徑 → 拒絕（Windows 上會互相覆蓋）。
  - 每個 CLI 的允許範圍（002 output-formats §1）：
    | CLI | 允許的項目 |
    | --- | --- |
    | `claude` | `.claude/skills/<name>/` 之下 |
    | `codex` | `.agents/skills/<name>/` 之下，以及剛好 `.skillhub/agents-md/<name>.md` |
    | `antigravity` | `.agents/skills/<name>/` 之下 |
    範圍外任何項目 → 拒絕。原生方式必須有 `<skill 資料夾>/SKILL.md`；codex 套件必須有 `.skillhub/agents-md/<name>.md`。
  - 上限：項目數 ≤ 1,000；單一檔案解壓後 ≤ 8 MiB；全部解壓後 ≤ 32 MiB；套件 `size` ≤ 32 MiB。解壓時邊讀邊計數，超過立即停止（不相信 zip 標頭的大小）。
  - 任一項不符 → SH-E003（不完整內容），不寫入任何檔案。
- **寫入位置檢查**：repo 根目錄到目標檔案之間，每一層已存在的資料夾都不可以是符號連結或 junction（`FileAttributes.ReparsePoint`／`LinkTarget != null`）；目標檔案本身若是符號連結也拒絕。任一不符 → SH-E003（FR-008a「解析符號連結後仍在 repo 根目錄內」，用「不經過任何連結」實作，比解析後比對更嚴格且跨 OS 一致）。
- **Rationale**：Skill 是文字檔，002 已警告 `AGENTS.md` 區塊超過 32 KiB；上限遠高於正常需求，只擋異常套件。003 套件是 `NoCompression`，壓縮炸彈的風險低，但仍以實際讀到的位元組計數。
- **Alternatives**：只檢查 `..`——擋不住 Windows 保留名稱與大小寫衝突。

## R8. 原子性：暫存區、備份與日誌（FR-010，RFC §4.6「暫存目錄 → 驗證 → 原子搬移」）

- **Decision**：工作區放在 Git 資料夾內：`<git-dir>/skillhub/`（一般 repo 是 `.git/skillhub/`；worktree 依 `.git` 檔案的 `gitdir:` 找到實際位置）。
  1. **準備**：下載、驗證、解壓到 `<git-dir>/skillhub/tx-<id>/new/`；算出所有變更（新增、替換、刪除、`AGENTS.md` 新內容、lock 新內容）。任何錯誤 → 刪除 `tx-<id>`，專案完全沒碰。
  2. **日誌**：寫 `tx-<id>/journal.json`（每一步的目標路徑與備份路徑），`FileOptions.WriteThrough`。
  3. **套用**：對每個要替換或刪除的檔案，先**移動**到 `tx-<id>/backup/`，再把新檔案移進去；同一磁碟區內 `File.Move` 是原子操作。`AGENTS.md` 與 lock 檔最後寫：寫到暫存檔再 `File.Move(overwrite: true)`。
  4. **失敗**：依日誌反向復原（移回備份、刪除新增的檔案與新建的資料夾），刪除 `tx-<id>`。
  5. **中斷**（程序被終止、斷電）：下一個寫入指令拿到寫入鎖後，先找 `<git-dir>/skillhub/tx-*`，有 `journal.json` 就依日誌復原並顯示 SH-W012，再執行本次操作。
- **Rationale**：放在 `.git/` 內不會出現在 `git status`，也一定與工作目錄在同一個磁碟區（除非使用者把 `.git` 放到別處——這時 `File.Move` 會退化為複製＋刪除，仍正確，只是不是原子；以單元測試覆蓋跨磁碟區路徑）。
- **Alternatives**：沿用 002 `AtomicOutputWriter`——它以「受管理單位」整個資料夾替換，會刪掉使用者放在 Skill 資料夾中的自有檔案（違反 US3-AS5）；暫存放在 `%TEMP%`——可能在不同磁碟區，`File.Move` 不是原子操作。

## R9. 寫入鎖（FR-012）

- **Decision**：`<git-dir>/skillhub/write.lock`，以 `FileStream(FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose)` 取得。拿不到時每 200 ms 重試，最多 10 秒，之後 SH-E018。程序結束時作業系統自動釋放，不會留下殘留鎖。`list`、`search` 不取鎖。
- **Rationale**：作業系統層級的獨占開檔在 Windows、Linux、macOS 都會在程序結束時釋放；不需要處理「鎖檔留下但程序已死」。
- **Alternatives**：以 PID 寫鎖檔——要處理 PID 重用與殘留，不採用。

## R10. lock 檔與「由 SkillHub 建立」的資訊（FR-011、FR-015、SC-003，QA recheck 提醒 1）

- **Decision**：`skillhub.lock.json`（RFC §4.5 檔名），放 repo 根目錄。「由 SkillHub 建立」的資料夾與 `AGENTS.md` 記在 **lock 檔層級**（`createdDirectories`、`agentsMd.createdBySkillHub`），不記在個別 Skill：
  - 安裝時新建的每一層資料夾加入 `createdDirectories`（例如 `.claude`、`.claude/skills`、`.claude/skills/pr-check`）。
  - 移除後，`createdDirectories` 中變空的資料夾由深到淺刪除並從清單移除；不是空的保留在清單中，等之後的移除再檢查。
  - 移除最後一份 Skill 時，刪除空的資料夾、刪除 lock 檔；仍有使用者檔案的資料夾保留（它們不再是「SkillHub 建立後沒有其他內容」）。
- **Rationale**：QA 提醒 1 的情境（A 建立 `.claude/skills/`，B 也使用，先移除 A 再移除 B）只有記在共用層級才能在最後完整清理。spec FR-011 要求 lock 檔記錄「安裝時新建的資料夾」，記在檔案層級仍滿足。
- **Alternatives**：每份 Skill 各自記錄、移除時轉移給仍在使用的 Skill——規則較多，結果相同。

## R11. `AGENTS.md` 區塊合併（FR-005、FR-014、FR-015、Edge Cases）

- **Decision**：
  - 讀取：保留原始位元組。偵測 BOM（UTF-8 BOM 原樣保留）與換行（檔案中第一個換行是 `\r\n` → CRLF，否則 LF；空檔或新檔 → LF）。非 UTF-8 → SH-E016（不修改）。
  - 找區塊：行內容去掉行尾空白後**完全等於** `<!-- skillhub:<name> -->`（開始）與 `<!-- /skillhub:<name> -->`（結束）。只有開始、只有結束、順序相反、出現兩次以上 → SH-E016，訊息列出行號。
  - 區塊內容＝002 `.skillhub/agents-md/<name>.md` 的內容，換行轉成檔案的換行格式。lock 檔記錄的 sha256 以**正規化為 LF 的區塊文字**（開始標記行到結束標記行，含最後的 `\n`）計算，所以 CRLF 檔案與 LF 檔案得到同一個雜湊（SC-006）。
  - 新增：檔案結尾沒有換行時補一個換行；最後一行不是空行時再加一個空行（`separatorAdded: true`），然後附加區塊。新檔：直接寫區塊（`createdBySkillHub: true`）。
  - 替換：只換開始到結束標記之間（含標記）的行。
  - 移除：刪除區塊行；`separatorAdded` 為 true 且區塊前一行是空行時一併刪除那一行。之後若 `createdBySkillHub` 且檔案只剩空白 → 刪除檔案。
- **Rationale**：保留使用者原本的換行與 BOM（Edge Cases）；以 LF 正規化計算雜湊，讓 lock 檔跨 OS 相同。
- **Alternatives**：重新序列化整份 `AGENTS.md`——會改到使用者內容。

## R12. 版本選擇（FR-004、FR-013）

- **Decision**：純函式 `VersionSelector`（Domain），**每個選版單位呼叫一次**（QA F2）。輸入 index 中該 Skill 的版本清單、該單位的 CLI 集合、目前版本（可空）、使用者指定版本（可空）、`--major`、必須相同的已安裝版本（可空）。候選版本先過濾「`targets` 包含該單位的所有 CLI」。規則逐條對應 FR-004／FR-013，結果是 `Selected(version)`、`UpToDate`、`Failed(code, reason)` 加上提示（新 major、已下架、略過不支援的版本）。決策表見 [data-model.md](./data-model.md) §4。
- **選版單位**＝FR-010 的「一份 Skill 的一個 CLI」：`claude`、codex（`agents-md`）、單獨的 antigravity 或單獨的 codex（原生）各自獨立選版、各自成功或失敗——同一次 `install pr-check --target claude,codex,antigravity --codex-mode agents-md` 中，只有不支援的那個 CLI 失敗（SH-E002；未加 `--codex-mode agents-md` 時 codex（原生）與 antigravity 是成對單位，一起成功或失敗，QA N1），其他照常（cli-installer.md §4 範例）；未指定版本時不同單位可以選到不同版本。
- **唯一的例外**是共用 `.agents/skills/<name>/` 的 codex（原生）＋antigravity（FR-005a）：同一次操作同時處理兩者時合成**一個**單位，以交集選版本，找不到同時支援兩者的版本 → SH-E009；只處理其中一個而另一個已安裝時，版本固定為已安裝的版本（不是該版本 → SH-E009）。
- **Rationale**：版本選擇是 SC-004 的核心，純函式最好以表格測試窮舉。

## R13. 快取與稽核紀錄的位置（FR-019、FR-020）

- **Decision**：使用者層級根目錄 `~/.skillhub/`（`SKILLHUB_HOME` 可改）：
  - `cache/<registry-key>/index.json`、`cache/<registry-key>/index.meta.json`（`fetchedAt`、`sha256`、`indexUrl`）、`cache/<registry-key>/packages/<sha256>.zip`。`<registry-key>`＝Registry 名稱（只留 `[a-z0-9-]`）＋`-`＋index URL 的 sha256 前 12 碼，避免不同 URL 同名互相覆蓋。
  - index 快取只在**新下載的 index 通過解析與結構檢查後**才替換（FR-008：損毀的 index 不覆寫有效快取）。套件快取以內容雜湊為檔名，讀出時重新計算 sha256。
  - 稽核：`audit/audit-<yyyy-MM>.jsonl`（JSON Lines，每次操作每個安裝單位一行），寫入時 `FileShare.Read` 附加。寫入失敗 → SH-W006，不回復操作。
- **Rationale**：依月份分檔避免單一檔案無限增長；JSON Lines 可附加寫入且容易用工具讀取。
- **Alternatives**：Windows `%LOCALAPPDATA%`——與設定檔分在兩處，使用者難找；SQLite——新增套件，不需要。

## R14. 結束碼與多錯誤時的選擇（FR-018）

- **Decision**：錯誤碼用 `SH-E001`–`SH-E006`（RFC）與 `SH-E007`–`SH-E019`（004 新增），警告碼 `SH-W001`–`SH-W014`；參數錯誤與內部錯誤沿用全功能共用的 `SH-E190`（64）、`SH-E199`（70），與 002、006 相同。結束碼 1–6（RFC）＋ 7、8、9（004 新增）。這些區段沒有被 001（`SH-E1xx`、10）、002（`SH-E21x`、20）、003（`SH-E3xx`、30–33、75）、006（`SH-E20x`、`SH-E299`、69）使用。多種錯誤時依固定優先順序選一個（[error-codes.md](./contracts/error-codes.md) §3）。
- **Rationale**：Clarification「不登記到 003 的共用編號表」——004 的區段只寫在 004 自己的 contracts；`SH-E0xx`／`SH-W0xx` 原本就由 RFC 歸給 004（`SH-E001` 起）。
- **Alternatives**：用 `SH-E4xx`——與 RFC 已給的 `SH-E001`–`E006` 分在兩個區段，查表不便。

## R15. 測試方式（SC-001–SC-010）

- **Decision**：
  - **單元測試**（`tests/unit/SkillHub.UnitTests/…/Installer/`）：版本選擇、套件內容檢查、lock 檔序列化、`AGENTS.md` 合併、允許清單、轉址檢查、交易日誌復原（以假檔案系統逐步注入失敗，沿用 002 的做法）。
  - **整合測試**（新專案 `tests/integration/SkillHub.Installer.IntegrationTests`）：在暫存資料夾建立 Git repo，**行程內**呼叫 `CliApp.RunAsync`，以假的 `HttpMessageHandler`（`FakeRegistry`）提供 index.json、套件與轉址；套件以測試輔助程式依 003 registry-files §5 的確定性規則打包 002 快照（`Snapshots/convert/`），所以 SC-001「與 002 快照逐位元相同」可直接比對。
  - **不加測試後門**：正式程式沒有「略過 TLS」或「改用 http」的開關；HTTP 只在測試中替換 handler。子程序（真的 `skillhub` 執行檔）測試只涵蓋不需要網路的情境（參數錯誤、非 Git repo、離線快取）。
  - SC-006 跨 OS：雙 OS CI（003 `ci.yml`）執行同一組整合測試，比較 lock 檔與檔案的 sha256 與寫死的期望值。
- **Rationale**：003 已有雙 OS CI；行程內呼叫可以注入 HTTP 而不在產品中留後門。
- **Alternatives**：本機起 HTTPS 伺服器——需要信任自簽憑證，要麼改系統信任區、要麼在產品中留後門，不採用。

## R16. 與 003 Phase B 的相依

- **Decision**：004 自己實作**讀取端**的 index 解析（`RegistryIndexReader`，Domain），依 003 `index.schema.json` 檢查必要欄位、型別與 `schemaVersion` 主版號（`1.x` 接受、其他 → SH-E017），不使用 003 尚未實作的 `RegistryIndex`／`IndexSerializer`（003 T075）。
- **Rationale**：003 的序列化器是寫入端（嚴格的不變條件、固定排序），讀取端需要的是「不信任輸入」的檢查與相容規則（未知欄位忽略）；兩者目的不同。004 不必等 003 Phase B 就能完成全部單元與整合測試。
- **相依仍在**：SC-001、SC-007 要求「發佈到測試 Registry 後安裝」——需要 003 Phase B（`publish`、`index`）與 002 合併。tasks.md 將這些任務標為「等 003 Phase B」。
- **Alternatives**：共用 003 的 `RegistryIndex`——004 要等 003 T075，且讀取端會被寫入端的嚴格規則綁住（例如 003 未來新增欄位時，舊版安裝器應忽略而不是拒絕）。

## R17. `--force` 的範圍

- **Decision**：單一旗標 `--force`，涵蓋三種情況：覆蓋不屬於 SkillHub 的檔案（FR-006）、處理被修改的檔案（FR-014）、切換 Codex 安裝方式（FR-005b）。每次被 `--force` 覆蓋或刪除的檔案都列在結果中（SH-W010）。`--force` **不能**繞過：同版本約束（FR-005a）、來源、完整性、已下架、lock 檔損毀、`AGENTS.md` 區塊損毀。
- **Rationale**：spec 每處都寫「使用者明確要求強制」，RFC §4.6 已用 `--force`。
- **Alternatives**：三個不同旗標——使用者難記，spec 沒有要求分開。
