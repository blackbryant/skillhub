# Research: 格式轉換器（002-format-converter）

**Feature**: 002-format-converter | **Owner**: Developer | **Date**: 2026-12-07
**Spec**: [spec.md](./spec.md) @ `b88cd18`（Spec Freeze 2026-12-08；內容同 `bdf2289`）（Status: Frozen；2026-12-08 Gemini CLI 改為 Antigravity CLI。原版 @ `92f4d42`，QA DoR READY 25/25 @ `c6f7f37`）

每一項的格式：**Decision**（決定）／**Rationale**（理由）／**Alternatives**（考慮過但不採用）。
外部事實的查證日期：R1–R3 為 **2026-12-07**，R4、R5 與 R1 的語法部分為 **2026-12-08**；來源為各 CLI 官方文件（網址列在各項）。實作時（tasks T001）再確認一次並回寫本檔。**T001 已於 2026-12-08 實作開始時重查**（同上各頁）：R1–R5 的規則沒有變化；補充事實見 R5a「T001 重查補充」與 R13「min_cli 的版本值」。

---

## R1. Claude Code：project 範圍的 Skill 位置與格式

- **查證來源**：<https://code.claude.com/docs/en/skills>（官方，HTTP 200，頁面未標更新日期）。
- **事實**：
  - project 範圍：`.claude/skills/<skill-name>/SKILL.md`（「Sessions in this repository」，建議 commit 進 repo）；user 範圍：`~/.claude/skills/<skill-name>/SKILL.md`。
  - frontmatter 欄位**全部選填**，只建議寫 `description`；`name` 預設為資料夾名稱，可以覆寫。
  - 不認識的欄位**直接忽略、不報錯**（「Claude Code ignores a field it doesn't recognize without reporting an error」）。
  - frontmatter 只在檔案第 1 行是 `---` 時才讀取；YAML 解析失敗時 Skill 仍會載入但沒有任何欄位。
  - 附帶檔案放在 Skill 資料夾內，以相對路徑引用；執行腳本時以 `${CLAUDE_SKILL_DIR}` 指向 Skill 資料夾。
  - `SKILL.md` 本文中的 `` !`cmd` ``、```` ```! ```` 會在 Skill 載入時自動執行指令，frontmatter `hooks` 也會執行指令（2026-12-08 查證，見 R5a）。
  - 注意：claude.ai 上傳與 Skills API 只允許 `name`、`description`、`license`、`compatibility`、`metadata`、`allowed-tools`。**這不適用於 Claude Code 的 project Skill**，002 的輸出對象是 Claude Code（FR-003）。
- **Decision**：
  - 輸出路徑 `.claude/skills/<name>/SKILL.md`，資料夾名稱＝Skill `name`。
  - 內容＝來源 `SKILL.md` 全文，只做 FR-007 的正規化（去 BOM、CRLF／CR → LF），**不重新序列化 YAML**：描述資訊欄位（含格式以外的欄位）、註解、引號寫法都和來源一致（FR-003、Edge Cases）。
  - 附帶腳本複製到 `.claude/skills/<name>/<腳本相對路徑>`，位元組原樣。
  - 轉換到 claude 時執行 R5a 的語法檢查（`` !` ``、```` ```! ````、`hooks` 拒絕；參數佔位符與 `allowed-tools` 警告）。
- **Rationale**：Claude Code 忽略不認識的欄位，所以 001 的 `version`、`owner`、`targets`、`min_cli`、`scripts` 留著不影響載入，還能用來追溯（FR-006）。不重新序列化就不會因 YAML 函式庫差異改變內容。
- **Alternatives**：只保留 `name`、`description`：違反 FR-003「描述資訊（含格式以外的欄位）和來源一致」。

## R2. Codex CLI：project 範圍的 Skill 位置與格式

- **查證來源**：<https://developers.openai.com/codex/skills>（308 轉址至 <https://learn.chatgpt.com/docs/build-skills>，官方，頁面未標日期）。
- **事實**：
  - repo 範圍：Codex 從目前工作目錄往上到 repo 根目錄，掃描**每一層的 `.agents/skills`**；`$REPO_ROOT/.agents/skills` 對所有子資料夾生效。user 範圍 `$HOME/.agents/skills`，另有 `/etc/codex/skills`（ADMIN）與內建 Skill。
  - **官方文件沒有 `.codex/skills`**。RFC-001 §4.4 寫的 `.codex/skills/<name>/SKILL.md` 已過時（spec Assumptions：「RFC 路徑是起點，以實際查證為準」）。
  - `SKILL.md` 必須有 `name` 與 `description`；介面相關設定放在另一個檔 `agents/openai.yaml`（選用）。
  - 兩個 Skill 同名時 Codex 不合併，兩個都會出現。
  - Codex Skill 建立在開放標準 Agent Skills（<https://agentskills.io/specification>）上。該標準：
    - 欄位：`name`（必填，1–64 字，小寫英數與連字號，不可連續連字號，**必須與上層資料夾名稱相同**）、`description`（必填，1–1024 字）、`license`、`compatibility`（≤ 500 字）、`metadata`（**字串對字串的對應表**）、`allowed-tools`（實驗性）。
    - 標準沒有說明不認識的欄位是否允許；`metadata` 用來放「標準以外的額外屬性」。
  - 官方頁面沒有寫支援 Skill 的最低 Codex CLI 版本。
- **Decision**：
  - 原生 Skill 輸出路徑 `.agents/skills/<name>/SKILL.md`，資料夾名稱＝`name`（符合標準「必須與資料夾同名」）。
  - 描述資訊固定為（contracts/output-formats.md §3a）：`name`、`description`、`metadata`（`version`、`owner` 兩個鍵，依此順序）。這就是 FR-004「只保留 001 標準欄位、順序固定」的定義：`targets`、`min_cli`、`scripts` 是 SkillHub 安裝用的資訊，對 Codex 沒有意義，不輸出；`version`、`owner` 放進標準的 `metadata`，用來追溯（FR-006）。
  - 001 的 `name` 規則（`^[a-z0-9]+(-[a-z0-9]+)*$`、1–64）與標準完全相同；001 的 `description`（1–200 字、一行）在標準的 1–1024 範圍內，不需轉換。
  - 指令內容＝來源指令內容（正規化後）原樣。附帶腳本複製到 `.agents/skills/<name>/<腳本相對路徑>`。
- **Rationale**：只輸出標準定義的欄位，Codex 或其他實作標準的工具都不會因為不認識的欄位拒絕載入。
- **Alternatives**：
  - 照 RFC 用 `.codex/skills`：官方文件沒有這個位置，Codex 不會載入，違反 FR-004「Codex CLI 可以載入」。
  - 把 `version`、`owner` 放在最上層：標準沒有這兩個欄位，行為未定義。

> **與 Antigravity 共用**：`.agents/skills/` 也是 Antigravity CLI 的 workspace Skill 位置，格式同為 Agent Skills 標準（R4）。Codex 原生 Skill 與 Antigravity 輸出是同一份檔案。

## R3. Codex `AGENTS.md` 備援區塊

- **查證來源**：<https://developers.openai.com/codex/guides/agents-md>（308 轉址至 <https://learn.chatgpt.com/docs/agent-configuration/agents-md>）。
- **事實**：
  - 從 project 根目錄（通常是 git 根目錄）往下到目前工作目錄，每層讀 `AGENTS.override.md` → `AGENTS.md` → 設定的備援檔名，每層最多一個檔；由根往下串接，以空行分隔。
  - 合併後大小上限 `project_doc_max_bytes`，**預設 32 KiB**，超過後不再加入檔案。
- **Decision**：
  - 區塊以 HTML 註解標記（Markdown 中不顯示）：開始 `<!-- skillhub:<name> -->`、結束 `<!-- /skillhub:<name> -->`（沿用 RFC-001 §9 第 4 點的 `<!-- skillhub:<name> -->`，補上結束標記）。內容依 contracts/output-formats.md §3b：追溯註記、標題、說明、指令內容；不含腳本。
  - 輸出成獨立檔案 `.skillhub/agents-md/<name>.md`（輸出資料夾內），由 004 附加進使用者的 `AGENTS.md`。002 不修改任何 `AGENTS.md`（spec Clarifications）。
  - 區塊位元組數超過 32 KiB（32768）時加警告 SH-W214：單一區塊就會吃掉 Codex 預設的全部額度。
  - 標記衝突偵測（Edge Cases）：說明或指令內容任一行符合 `<!--\s*/?\s*skillhub:`（不分大小寫）就失敗 SH-E213，列出所有行號。這個樣式涵蓋開始與結束標記、任何 Skill 名稱、標記內多或少空白的寫法。
- **Rationale**：HTML 註解在 Markdown 中不顯示，又是文字檔中最容易精確比對的形式；獨立檔案讓 004 能決定附加到哪一層 `AGENTS.md`。

## R4. Antigravity CLI：project 範圍的 Skill 位置與格式（2026-12-08 取代 Gemini CLI）

- **背景**：Gemini CLI 官方文件每頁標示「Gemini CLI was replaced by Antigravity CLI on June 18th, 2026」（2026-12-07 查證）。使用者決定第三種輸出改為 Antigravity CLI（spec Clarifications 2026-12-08）。原本的 Gemini 自訂指令檔（`.gemini/commands/*.toml`）、TOML 跳脫、`!{...}`／`@{...}`／`{{args}}` 規則全部取消。
- **查證來源**（2026-12-08，頁面都沒有標更新日期）：
  - <https://antigravity.google/docs/skills>（「Agent skills」主頁）
  - <https://antigravity.google/docs/customization-discovery?tab=cli>
  - <https://antigravity.google/docs/cli/gcli-migration/>
  - <https://antigravity.google/docs/migration/workflows-to-skills/>
  - <https://antigravity.google/docs/cli/skills> 回 404（不存在）。
- **事實**：
  - workspace 範圍：`<workspace-root>/.agents/skills/<skill-folder>/`；也讀每一層上層資料夾的 `.agents/skills/`，直到 repo 根目錄。Skill 資料夾必須直接位於 `skills/` 底下。
  - 舊名稱 `.agent/skills` 仍相容；Gemini CLI 的 workspace `.gemini/skills/` **不讀**，遷移文件要求改名為 `.agents/skills/`。`.gemini/commands/*.toml` 沒有出現在任何頁面。
  - global 範圍（CLI）：`~/.gemini/config/skills/`、`~/.gemini/antigravity-cli/skills/`、`~/.gemini/skills/`（user 範圍由 004 處理）。
  - `SKILL.md` frontmatter：`description` 必填；`name` 選填（小寫、連字號），沒寫時＝資料夾名稱。頁面沒有提到 `license`、`metadata`、`allowed-tools`，也沒有說明不認識的欄位是否忽略。
  - 「In May 2026, Antigravity adopted the open industry standard for Agent Skills」（workflows-to-skills 頁）——與 Codex 相同的標準（agentskills.io）。
  - 建議上限：`name` 64 字、`description` 1,024 字、本文 500 行以內。執行時：預先載入的本文上限 **24,000 位元組**，超過「from the bottom」截斷；單次讀取上限 800 行或 46,080 位元組。
  - 每個 Skill 會自動變成 `/<skill-name>` 斜線指令。文件**沒有**描述任何參數、檔案注入或執行指令的語法（R5）。
  - Workflows（`.agents/workflows/<name>.md`）已標示 deprecated，「Skills take precedence over legacy workflows」。002 不輸出 workflow。
- **Decision**：
  - Antigravity 輸出＝**與 Codex 原生 Skill 完全相同的檔案**：`.agents/skills/<name>/SKILL.md`＋附帶腳本，描述資訊 `name`、`description`、`metadata`（`version`、`owner`）（contracts/output-formats.md §3a）。兩者位置與格式相同（同一個目錄、同一個開放標準），依 spec FR-005「MUST 逐位元相同」，由**同一個 renderer** 產生，不是兩份各自產生再比對。
  - 一次轉換同時包含 codex 與 antigravity 時，`.agents/skills/<name>/` 只寫一次，結果中兩個 CLI 都列出這些檔案；codex 另外有 `AGENTS.md` 區塊。
  - `name` 一律輸出且等於資料夾名稱（Antigravity 選填、Agent Skills 標準必填且須與資料夾同名，兩者都滿足）。
  - 輸出的 `SKILL.md` 超過 24,000 位元組時警告 SH-W215（Antigravity 只預先載入前 24,000 位元組）。不拒絕：超過時 Antigravity 仍可在需要時讀取全文。
- **Rationale**：同一份檔案讓 004 同時安裝兩個 CLI 時沒有衝突（004 spec FR-005a）。`metadata` 是標準欄位，Antigravity 採用該標準，預期不會拒絕；**實際是否載入以 SC-006 實機驗證為準**（quickstart §7）。
- **Alternatives**：
  - Antigravity 輸出只含 `name`、`description`（不含 `metadata`）：與 Codex 輸出不同，違反「同位置同格式逐位元相同」，且失去版本追溯（FR-006）。
  - 輸出到 `.agent/skills`（舊名）：文件說預設是 `.agents/skills`，舊名只是相容。
- **對其他功能的影響**：`.agents/skills/` 同時被 Codex 與 Antigravity 讀取。只宣告 codex 的 Skill 安裝後，使用 Antigravity 的人也會看到它（反之亦然）。這不違反 002 spec；004（FR-005a）與 F09 doctor 需要知道。

## R5. 各 CLI 會自動處理的語法（spec Clarifications 2026-12-08 通用規則）

規則：目標 CLI 在載入或呼叫 Skill 時**會自動執行指令**的語法 → 轉換到該 CLI 時拒絕；**會自動讀入檔案或替換參數**的語法 → 原樣保留並警告。只檢查本次轉換目標包含的 CLI。

### R5a. Claude Code（**有**會自動執行指令的語法）

- **查證來源**（2026-12-08，以下為官方原文）：<https://code.claude.com/docs/en/skills>、<https://code.claude.com/docs/en/settings-reference>。
- **會執行指令**：
  - 行內：「The `` !`<command>` `` syntax runs shell commands before the skill content is sent to Claude.」只在「`!` appears at the start of a line or immediately after whitespace」時生效；`` KEY=!`cmd` `` 這種寫法保留為文字、不執行。
  - 多行：「use a fenced code block opened with ` ```! `」。
  - 「Injected commands never prompt for permission while the skill renders」（依使用者的權限規則檢查，不詢問）；「A failed command aborts the entire skill invocation」。
  - 可用設定 `disableSkillShellExecution` 關閉，但「**Default**: unset, so inline shell can run」——預設會執行。
  - 文件沒有說明 Claude 自動呼叫（非使用者輸入 `/name`）時是否也執行；以「會執行」處理。
- **frontmatter 會執行指令的欄位**：`hooks`（以事件為鍵的 hook 定義，例如 `PreToolUse`，Skill 啟用期間自動執行指令）。Claude 輸出保留來源全部 frontmatter（FR-003），所以 001 允許的「格式以外的欄位」若有 `hooks`，會原樣進入 Claude 輸出。
- **替換參數或變數**：`$ARGUMENTS`、`$ARGUMENTS[N]`、`$N`（`$0`、`$1`…）、frontmatter `arguments` 宣告的具名參數 `$<name>`；`${CLAUDE_SESSION_ID}`、`${CLAUDE_EFFORT}`、`${CLAUDE_SKILL_DIR}`、`${CLAUDE_PROJECT_DIR}`（`${CLAUDE_PLUGIN_ROOT}`、`${CLAUDE_PLUGIN_DATA}` 只在 plugin Skill 中替換）。沒有任何佔位符時，使用者輸入的參數以 `ARGUMENTS: <value>` 附加到結尾（預設行為，不警告）。跳脫：`\$1.00`。
- **權限相關欄位**：`allowed-tools`「tools Claude can use without asking once the skill is invoked」——本身不執行指令，但讓 Skill 啟用後的工具呼叫（含 Bash）不再詢問。
- **T001 重查補充（2026-12-08）**：描述資訊 `shell`（`bash`／`powershell`）只指定 C1／C2 用哪個 shell 執行，本身不執行指令——不另設規則，含 `` !` `` 時已被 C1 拒絕；`${CLAUDE_*}` 不受 `\` 跳脫影響（C7 不看前一個字元，與此一致）；未宣告的具名參數會被替換成空字串（C6 只比對已宣告的名稱，維持不變）。
- **讀入檔案**：Skill 文件**沒有**描述 `SKILL.md` 中的 `@path` 會自動展開（只提到 MCP／同步 Skill 的 `@` 不會附加檔案）。以「不處理」看待，不檢查。
- **Decision**（鎖進 contracts/cli-syntax.md §1）：
  - **拒絕 SH-E212**（只在目標含 claude 時）：
    - 指令內容中任何 `` !` ``（驚嘆號緊接反引號）。**不判斷前一個字元**：比文件規則更嚴（`` KEY=!`cmd` `` 也擋），避免 Claude Code 之後放寬規則時漏擋；誤擋時作者可改寫成 `` ! ` ``。
    - 指令內容中，去掉開頭空白後以 3 個以上反引號或波浪號開頭、接著（可有空白）`!` 的行（```` ```! ````、`~~~!`）。
    - 描述資訊中有 `hooks` 鍵（欄位＝`hooks`，行號＝該鍵的行號）。
  - **警告並原樣保留 SH-W210**：指令內容中的 `$ARGUMENTS`、`$` 緊接數字（前面不是 `\`）、`${CLAUDE_`；描述資訊有 `arguments` 鍵時，另比對 `$<宣告的名稱>`。每個 Skill 一則，列出所有行號。
  - **警告 SH-W211**：描述資訊有 `allowed-tools` 鍵（001 已有「格式以外的欄位」警告 SH-W101，這則補充說明安全影響）。
  - 不分辨 Markdown 程式碼區塊：寧可誤擋（紅線：不自動執行腳本）。
- **影響（需 PM 知悉）**：原本 Claude 輸出是「來源原樣」，沒有任何語法檢查。依新的通用規則，含 `` !`...` `` 的 Skill **轉換到 claude 會失敗**。001 驗證不擋（001 不知道目標 CLI 的語法），所以 `skillhub validate` 通過、`convert --target claude` 失敗是預期行為；建議 003 gate 未來也呼叫同一個掃描器（不在 002 範圍）。

### R5b. Codex CLI（原生 Skill、`AGENTS.md` 區塊）

- **查證來源**（2026-12-08）：<https://learn.chatgpt.com/docs/build-skills>、<https://learn.chatgpt.com/docs/custom-prompts>、<https://agentskills.io/specification>。
- **事實**：Skill 頁沒有描述 `SKILL.md` 本文中任何執行指令、注入檔案或參數佔位符的語法（`$` 只用在使用者輸入中提及 Skill）。Agent Skills 標準：「The Markdown body … There are no format restrictions」，沒有定義任何佔位符。`$1`–`$9`、`$ARGUMENTS`、`$FOO` 只屬於 custom prompts（`~/.codex/prompts/`），且「Custom prompts are deprecated」，不是 002 的輸出。`AGENTS.md` 是純文字指示，文件沒有任何特殊語法。
- **Decision**：codex 沒有拒絕或警告的語法規則（標記衝突 SH-E213 是另一回事，R3）。

### R5c. Antigravity CLI

- **事實**：R4 列出的頁面都沒有描述 Skill 或 workflow 中的執行指令、檔案注入或參數替換語法。
- **Decision**：antigravity 沒有拒絕或警告的語法規則。

### R5d. 共通

- 目前沒有任何目標 CLI 文件記載「Skill 中會自動讀入檔案」的語法，所以「讀入檔案 → 警告」這一類暫時沒有規則與警告碼；之後查到時在 contracts/cli-syntax.md 新增一列並使用新的 `SH-W21x`。
- CLI 文件新增或改變這類語法時：Developer 更新 contracts/cli-syntax.md 與 `CliSyntaxScannerTests`，PR 需安全負責人核准（與 003 FR-005a 保護檔相同的審查方式）。T001 實作開始時再查一次。

## R6. 程式放在哪裡

- **Decision**：
  - **Domain**（`SkillHub.Domain/Conversion/`，純函式）：文字正規化、renderer（Claude、Agent Skill〔Codex 原生與 Antigravity 共用〕、Codex `AGENTS.md` 區塊）、CLI 語法掃描（R5）、Codex 標記掃描、小型 YAML 字串跳脫。輸入是 001 的 `SkillDocument`＋`SkillMetadata`＋已讀入的腳本位元組；輸出是「相對路徑＋位元組」清單與 issue。
  - **Application**（`SkillHub.Application/Conversion/`）：`ConvertSkillsUseCase`：找 Skill（001 `ISkillLocator`）→ 001 `SkillValidator` → 目標檢查 → 同名檢查 → 讀腳本 → renderer → 交給 `IConversionOutputWriter` 一次寫入一份 Skill。另提供不碰磁碟的 `ConvertInMemory`，供 003 打包使用（003 research R15 的 `ISkillConverter` 可直接呼叫，不必寫暫存資料夾）。
  - **Infrastructure**：`ScriptContentReader`（讀腳本位元組）、`AtomicOutputWriter`（R8）、`OutputPathGuard`（R9）。
  - **Cli**：在現有 `skillhub` 加 `convert` 指令（R10）。
- **Rationale**：FR-001「同一套規則」＝直接呼叫 001 的 `SkillValidator`；FR-013「與 001 驗證相同的使用方式」＝同一個 `skillhub` 指令。不新增專案（constitution V）。
- **Alternatives**：獨立的 `skillhub-convert` 主控台程式：多一個組合根，作者要裝兩個工具。

## R7. 確定性輸出（FR-007、SC-002）

- **Decision**：
  - 文字正規化：去掉 UTF-8 BOM；`\r\n` → `\n`，單獨的 `\r` → `\n`。不改其他字元、不做 Unicode 正規化、不去行尾空白。
  - 產生的檔案（Agent Skill `SKILL.md`、`AGENTS.md` 區塊）一律以 `\n` 結尾；Claude `SKILL.md` 是來源全文，結尾照來源（只做正規化），維持「與來源一致」。
  - UTF-8 無 BOM 寫出（`new UTF8Encoding(false)`）。
  - 檔案清單與結果中的路徑一律 `/`，依序數排序；Skill 依來源路徑序數排序（與 001 相同）。
  - 輸出不含時間、電腦名稱、絕對路徑、工具版本以外的變動資訊。**工具版本也不寫進輸出檔**（升版不該讓未變更的 Skill 的 sha256 改變；003 的 index 以 `release-record.json` 記錄工具版本）。
  - 附帶腳本：位元組原樣（不改換行、不改編碼），符號連結複製目標內容。
- **驗證**：快照測試（FR-012）＋CRLF／BOM 變體雜湊比對＋Windows／Linux 都跑（003 `ci.yml` 雙 OS，SC-002）。

## R8. 全有或全無寫入（FR-008、FR-011）

- **Decision**（`AtomicOutputWriter`）：
  1. 先在記憶體中產生這份 Skill 所有目標的所有檔案；任何轉換錯誤都在寫磁碟之前發生，這時輸出資料夾完全沒被碰過。
  2. 輸出資料夾不存在時在這裡才建立（第一份要寫入的 Skill 觸發；全部 Skill 都在步驟 1 之前失敗時不建立，FR-001、SC-003）。建立輸出資料夾內的暫存區 `<out>/.skillhub-staging/<隨機 id>/`（FR-008：暫存只能在記憶體或輸出資料夾內；**不使用系統暫存資料夾**，FR-011），把檔案寫到 `new/`。
  3. 「受管理單位」：每個 CLI 對這份 Skill 管理的路徑（contracts/output-formats.md §1，例如 Claude 是 `.claude/skills/<name>/` 整個資料夾）。對每個單位：既有內容移到暫存區 `backup/`，再把 `new/` 中的內容移到位置上（同一磁碟區內的 `Directory.Move`／`File.Move`，不跨磁碟區）。
  4. 任何一步失敗：依相反順序把已移入的刪除、把 `backup/` 移回原位，回報 SH-E215。
  5. 最後（成功或失敗）刪除整個 `.skillhub-staging/<id>/`；暫存區空了就刪除 `.skillhub-staging/`。
  - 成功時「整份替換」：舊輸出中這次不存在的檔案因為整個單位被替換而消失；同一 Skill 其他 CLI 的單位、輸出資料夾其他檔案都不動（Edge Cases）。
- **限制（寫在 quickstart，QA 知悉）**：程序被強制終止或斷電時，可能留下 `.skillhub-staging/`；下次寫入時刪除**最後修改時間超過 1 小時**、名稱符合 `.skillhub-staging/<id>` 的殘留（只刪這種資料夾，不碰其他檔案；未過期的可能屬於另一個同時執行、共用同一 `--out` 的程序，不刪）。時間經 `TimeProvider` 注入，測試以假時間驗證「過期刪除、未過期保留」。這不違反 FR-008（FR-008 描述的是轉換結束時的狀態）。
- **測試**：以可注入失敗的檔案系統抽象（`IOutputFileSystem`）在第 N 次寫入／移動時丟例外，驗證「原本沒有舊輸出 → 沒有任何檔案」「原本有舊輸出 → 位元組完全相同」「沒有暫存區殘留」（SC-003）。
- **Alternatives**：直接寫最終位置、失敗時刪除：失敗發生在覆寫一半時無法還原舊輸出。

## R9. 輸出資料夾的安全檢查（FR-011、Edge Cases）

- **Decision**（`OutputPathGuard`，轉換任何 Skill 前執行，失敗時整個請求不轉換）：
  - 輸出路徑是既有的一般檔案 → SH-E214。
  - 解析真實路徑：輸出資料夾存在時用 001 的 `PhysicalSkillFileSystem.TryResolveRealPath`（逐段解析符號連結）；不存在時解析最近存在的上層資料夾再接上剩餘部分。來源（單一 Skill 時是 Skill 資料夾；資料夾轉換時是該資料夾）也同樣解析。
  - 輸出真實路徑等於來源或在來源之下 → SH-E214。比較時 Windows 不分大小寫、Linux 分大小寫，並以「路徑＋分隔符號」前綴比較，避免 `skills2` 被當成 `skills` 的子資料夾。
  - 輸出資料夾不存在 → 自動建立（Edge Cases），但延到第一份 Skill 實際寫入時（R8 步驟 2）才建立；檢查階段不建立任何資料夾。
  - 輸出資料夾在來源的**上層**（例如來源 `skills/`、輸出 `.`）是允許的。
- **Rationale**：避免轉換結果被下一次轉換當成來源，或覆寫來源。

## R10. 指令與結果格式（FR-010、FR-013）

- **Decision**：
  - `skillhub convert <path> --out <dir> [--target <cli>]… [--format text|json] [--ci] [--verbose]`（contracts/cli-convert.md）。`--target` 可重複或以逗號分隔；不給＝每份 Skill 各自宣告的全部 CLI。
  - 參數錯誤（含不認識的 CLI 名稱）沿用 001 的 SH-E190／結束碼 64（同一個 `skillhub` 程式，同一個參數錯誤碼），不轉換任何 Skill。
  - 結束碼：`0` 全部成功（可有警告）、`20` 至少一份 Skill 失敗（含輸出路徑被拒絕）、`64` 參數錯誤、`70` 內部錯誤。`20` 不與 001（10）、003（30–33、75）、004（1–6）重複。`--target` 的可用值為 `claude`、`codex`、`antigravity`；`gemini` 視為不認識的 CLI（SH-E190）。
  - JSON 結構：contracts/conversion-result.schema.json，沿用 001 `validation-result.schema.json` 的寫法（`schemaVersion`、`tool`、`mode`、`summary`、`results[]`，issue 四欄位）。
- **Rationale**：作者與 CI 用法與 `skillhub validate` 一致（FR-013）。

## R11. 錯誤碼與警告碼的編號（FR-010，**需 PM 確認**）

- **事實**：PM 指示 002 使用 `SH-E2xx`／`SH-W2xx`。但 **006 已經使用 `SH-E201`–`SH-E206`、`SH-E299`**（`src/SkillHub.Domain/ErrorCodes.cs`、specs/006-web-ui/contracts/error-codes.md），另有 `SH-W104`、`SH-W105`。
- **Decision**：002 使用 **`SH-E210`–`SH-E219`** 與 **`SH-W210`–`SH-W219`**，避開 006 的 `SH-E201`–`E209`、`SH-E299`，也避開 001（`SH-E1xx`、`SH-W101`–`W103`）、003（`SH-E3xx`、`SH-W3xx`）、RFC-001 §4.6／004（`SH-E001`–`E006`）。清單見 contracts/error-codes.md。測試檢查全部碼唯一。
- **PM 已同意**（2026-12-07），已寫入共用編號表 specs/003-registry-ci-gate/contracts/error-codes.md（`developer` 分支 `2147c04`）。
- 2026-12-08 改版：002 的碼尚未發佈，依 Antigravity 決議重新定義 SH-W210–W215 的意義（Gemini 專用的警告取消，見 contracts/error-codes.md「與 12-07 版的差異」）。

## R12. 新增套件

- **Decision**：**不新增任何套件**。YAML 輸出是固定格式的字串跳脫（數十行）；001 的 YamlDotNet 只用在讀取，留在 Infrastructure。12-07 版為了驗證 Gemini TOML 而在測試專案加 `Tomlyn` 的計畫取消（不再輸出 TOML）。Agent Skill 輸出的描述資訊由測試以既有的 YamlDotNet 解析回來比對。

## R13. Gemini → Antigravity 的跨功能更新範圍（spec 001 規格變更 2026-12-08）

- **Decision**：001 的可用值 `claude、codex、gemini` 直接改為 `claude、codex、antigravity`，不保留 `gemini`（Registry 還沒有已發佈的 Skill）。`targets` 或 `min_cli` 寫 `gemini` 的 Skill 會得到 001 既有的錯誤（不支援的 CLI），訊息列出新的可用值。
- **Developer 更新**（tasks Phase 2b）：
  - 001：`src/SkillHub.Domain/Model/CliTarget.cs`、`Rules/SkillFormatRules.cs`；`specs/001-skill-format/contracts/`（`skill-format.md`、`error-codes.md`、`cli-validate.md`、`validation-result.schema.json`）、`data-model.md`；`examples/skill-format/full-example/`；`tests/unit`、`tests/integration` 的 001 樣本與斷言（含 `Fixtures/valid/claude-gemini-only` 改名為 `claude-antigravity-only`）。
  - 006：`src/SkillHub.Web.Client`（CLI 清單、標籤、篩選、範本、測試資料與測試）；`tests/integration/SkillHub.Web.IntegrationTests`；`specs/006-web-ui/contracts/`（`web-api.md`、`ui-pages.md`）、`data-model.md`、`quickstart.md`。
  - 003：`specs/003-registry-ci-gate/contracts/index.md`、`index.schema.json` 的 CLI 列舉（003 Phase B 尚未實作，只改文件）。
  - 001／006 的 `research.md`、`tasks.md` 是當時的紀錄，不改寫；在各自 `research.md` 末尾加一行變更註記指向本項。
- **不是 Developer 的檔案**（回報中列給負責人）：
  - QA：`tests/acceptance/`（4 個檔案有 `gemini`）、001／006 `qa-report.md`。
  - UI/UX：`specs/006-web-ui/ui-spec.md`（目錄篩選按鈕、範例畫面）。
  - PM：`docs/`（RFC-001、roadmap、product、`docs/design/006-redesign/*.html`）、006 `spec.md`。
  - 不改：`GEMINI.md`、`.specify/integrations/gemini.*`——這是開發團隊用的 AI agent 設定，與產品支援的 CLI 無關。
- **min_cli 的版本值**：範例中 `gemini: "0.10"` 改為 `antigravity: "1.0"`。官方頁面沒有寫出 Antigravity CLI 的版本號格式；001 的格式規則（主.次 或 主.次.修訂）不變，T001 實作開始時查證實際版本號後再調整範例值。**T001 結果（2026-12-08）**：Antigravity 更新紀錄（<https://antigravity.google/docs/changelog/>）的 CLI 版本號為 `vX.Y.Z`（最新 `v1.5.16`），入門頁要求 `agy` `v1.2+`；001 範例與種子樣本改為 `antigravity: "1.2"`（符合 001「主.次」格式）。
- **順序**：這些更新放在 002 Phase 2（Foundational），在 renderer 之前完成，否則 `antigravity` 無法通過 001 驗證、無法轉換。001／006 既有測試在同一個 commit 中一起更新，任何時候 `dotnet test`、`npm test` 都保持全綠。

## R14. 實作回寫（T056，2026-12-08）

**查證日期與結果**

- T001（2026-12-08）：Claude Code Skill 文件、Codex Skill 文件、Antigravity CLI 更新紀錄與入門頁重查，結果已寫回 R4、R5a、R13。
- 實機（quickstart §7、SC-006）：本次實作沒有在已安裝的 CLI 上實測，**未測**。包括 Antigravity 是否接受描述資訊 `metadata`（plan 待決事項 2），也還沒有實測結果。
- 效能：在 Windows 11 開發機上，`convert examples/skill-format/full-example`（三種 CLI，子程序，含啟動）三次分別為 224、219、232 ms（SC-005 上限 2 秒）。

**與 plan／tasks 不同的取捨**

1. **T033 的簡單 writer 沒有另外實作。** US1 直接使用 `AtomicOutputWriter`（T042），US2 再補上它的失敗注入測試（T037）。原因：兩份 writer 的介面相同，先寫簡單版再替換只會多一次重工。US1 的檢查點（快照、子程序測試）不受影響。
2. **「寫入途中失敗」（quickstart §3 最後一列）只由單元測試涵蓋。** `AtomicOutputWriterTests` 用記憶體檔案系統，對成功路徑上的**每一步**（建立、寫入、移動、刪除）各注入一次失敗，驗證兩件事：沒有舊輸出時連 `--out` 都不留；有舊輸出時逐位元組不變。整合測試無法在真實磁碟上穩定地在指定步驟注入失敗，所以 `ConvertAtomicityTests` 不含這一列。
3. **`large-body` 樣本在測試中產生。** 依 T002 的說明不 commit，由 `ConvertProcessTests.Large_body_warns_for_antigravity_only` 產生。
4. **快照產生方式。** 由建置好的 CLI 產生，再逐項人工審查後才 commit：Claude `SKILL.md` 與來源逐位元組相同（`cmp`）；腳本與來源相同；Agent Skill 與 `AGENTS.md` 區塊對照 output-formats §3a、§3b；全部是 LF、沒有 BOM。測試只比對，不會自動接受新快照（不一致時寫到 `bin/.../SnapshotReview/` 供審查）。
5. **SH-E214 的結果。** 只輸出一筆結果，`path` 是輸出資料夾，`name`／`version` 為 null，`targets` 為 `[]`（F5）。
6. **FR-014「互相連結」。** `guide/cli-outputs.md` 連到 001 `contracts/skill-format.md`；001 的格式說明本文已凍結，依 T055 不加反向連結。repo `README.md` 同時列出兩份文件作為入口。是否要在 001 加反向連結，由 PM 決定。
