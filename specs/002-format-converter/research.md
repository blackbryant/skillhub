# Research: 格式轉換器（002-format-converter）

**Feature**: 002-format-converter | **Owner**: Developer | **Date**: 2026-12-07
**Spec**: [spec.md](./spec.md) @ `92f4d42`（Status: Clarified；QA DoR READY，`checklists/quality.md` 25/25 @ `c6f7f37`）

每一項的格式：**Decision**（決定）／**Rationale**（理由）／**Alternatives**（考慮過但不採用）。
外部事實的查證日期都是 **2026-12-07**，來源為各 CLI 官方文件（網址列在各項）。實作時（tasks T001）再確認一次並回寫本檔。

---

## R1. Claude Code：project 範圍的 Skill 位置與格式

- **查證來源**：<https://code.claude.com/docs/en/skills>（官方，HTTP 200，頁面未標更新日期）。
- **事實**：
  - project 範圍：`.claude/skills/<skill-name>/SKILL.md`（「Sessions in this repository」，建議 commit 進 repo）；user 範圍：`~/.claude/skills/<skill-name>/SKILL.md`。
  - frontmatter 欄位**全部選填**，只建議寫 `description`；`name` 預設為資料夾名稱，可以覆寫。
  - 不認識的欄位**直接忽略、不報錯**（「Claude Code ignores a field it doesn't recognize without reporting an error」）。
  - frontmatter 只在檔案第 1 行是 `---` 時才讀取；YAML 解析失敗時 Skill 仍會載入但沒有任何欄位。
  - 附帶檔案放在 Skill 資料夾內，以相對路徑引用；執行腳本時以 `${CLAUDE_SKILL_DIR}` 指向 Skill 資料夾。
  - 注意：claude.ai 上傳與 Skills API 只允許 `name`、`description`、`license`、`compatibility`、`metadata`、`allowed-tools`。**這不適用於 Claude Code 的 project Skill**，002 的輸出對象是 Claude Code（FR-003）。
- **Decision**：
  - 輸出路徑 `.claude/skills/<name>/SKILL.md`，資料夾名稱＝Skill `name`。
  - 內容＝來源 `SKILL.md` 全文，只做 FR-007 的正規化（去 BOM、CRLF／CR → LF），**不重新序列化 YAML**：描述資訊欄位（含格式以外的欄位）、註解、引號寫法都和來源一致（FR-003、Edge Cases）。
  - 附帶腳本複製到 `.claude/skills/<name>/<腳本相對路徑>`，位元組原樣。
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
  - 描述資訊固定為（contracts/output-formats.md §2）：`name`、`description`、`metadata`（`version`、`owner` 兩個鍵，依此順序）。這就是 FR-004「只保留 001 標準欄位、順序固定」的定義：`targets`、`min_cli`、`scripts` 是 SkillHub 安裝用的資訊，對 Codex 沒有意義，不輸出；`version`、`owner` 放進標準的 `metadata`，用來追溯（FR-006）。
  - 001 的 `name` 規則（`^[a-z0-9]+(-[a-z0-9]+)*$`、1–64）與標準完全相同；001 的 `description`（1–200 字、一行）在標準的 1–1024 範圍內，不需轉換。
  - 指令內容＝來源指令內容（正規化後）原樣。附帶腳本複製到 `.agents/skills/<name>/<腳本相對路徑>`。
- **Rationale**：只輸出標準定義的欄位，Codex 或其他實作標準的工具都不會因為不認識的欄位拒絕載入。
- **Alternatives**：
  - 照 RFC 用 `.codex/skills`：官方文件沒有這個位置，Codex 不會載入，違反 FR-004「Codex CLI 可以載入」。
  - 把 `version`、`owner` 放在最上層：標準沒有這兩個欄位，行為未定義。

> **對其他功能的影響（需 PM 知悉）**：`.agents/skills/` 也被 Gemini CLI（別名）與 Antigravity CLI 讀取（R4）。所以安裝 Codex 輸出的專案，Gemini／Antigravity 也會看到同一個 Skill。這不違反 002 spec，但 004 安裝器與 F09 doctor 要知道這件事。

## R3. Codex `AGENTS.md` 備援區塊

- **查證來源**：<https://developers.openai.com/codex/guides/agents-md>（308 轉址至 <https://learn.chatgpt.com/docs/agent-configuration/agents-md>）。
- **事實**：
  - 從 project 根目錄（通常是 git 根目錄）往下到目前工作目錄，每層讀 `AGENTS.override.md` → `AGENTS.md` → 設定的備援檔名，每層最多一個檔；由根往下串接，以空行分隔。
  - 合併後大小上限 `project_doc_max_bytes`，**預設 32 KiB**，超過後不再加入檔案。
- **Decision**：
  - 區塊以 HTML 註解標記（Markdown 中不顯示）：開始 `<!-- skillhub:<name> -->`、結束 `<!-- /skillhub:<name> -->`（沿用 RFC-001 §9 第 4 點的 `<!-- skillhub:<name> -->`，補上結束標記）。內容依 contracts/output-formats.md §3：追溯註記、標題、說明、指令內容；不含腳本。
  - 輸出成獨立檔案 `.skillhub/agents-md/<name>.md`（輸出資料夾內），由 004 附加進使用者的 `AGENTS.md`。002 不修改任何 `AGENTS.md`（spec Clarifications）。
  - 區塊位元組數超過 32 KiB（32768）時加警告 SH-W214：單一區塊就會吃掉 Codex 預設的全部額度。
  - 標記衝突偵測（Edge Cases）：說明或指令內容任一行符合 `<!--\s*/?\s*skillhub:`（不分大小寫）就失敗 SH-E213，列出所有行號。這個樣式涵蓋開始與結束標記、任何 Skill 名稱、標記內多或少空白的寫法。
- **Rationale**：HTML 註解在 Markdown 中不顯示，又是文字檔中最容易精確比對的形式；獨立檔案讓 004 能決定附加到哪一層 `AGENTS.md`。

## R4. Gemini CLI：自訂指令檔的位置、格式與特殊語法

- **查證來源**：<https://geminicli.com/docs/cli/custom-commands/>（官方，「Last updated: Apr 30, 2026」，格式標示「TOML file format (v1)」）。
- **事實**：
  - project 範圍：`<project>/.gemini/commands/`；user 範圍：`~/.gemini/commands/`。同名時 project 優先。指令名稱＝相對 `commands` 的路徑，分隔符號轉為 `:`（`git/commit.toml` → `/git:commit`）。
  - 檔案為 TOML（副檔名 `.toml`）：`prompt`（必填，字串，可多行）、`description`（選填，字串，顯示在 `/help`）。文件沒有其他鍵。
  - `prompt` 中的特殊語法（處理順序：`@{...}` 先於 `!{...}` 與 `{{args}}`）：

    | 語法 | 作用 | 會執行指令？ |
    | --- | --- | --- |
    | `!{...}` | 執行 shell 指令，以輸出取代；執行前會詢問使用者確認；大括號必須成對 | **會** |
    | `@{path}` | 把檔案（或資料夾下所有檔案；圖片、PDF 等多媒體）內容注入 prompt；路徑必須在工作區內 | 不會（但會讀檔） |
    | `{{args}}` | 以使用者輸入的參數取代；在 `!{...}` 內會先做 shell 跳脫 | 不會（本身） |
    | （沒有 `{{args}}` 時） | 使用者有輸入參數時，整個指令附加到 prompt 結尾 | 不會 |

  - 文件中**只有 `!{...}` 會執行指令**，沒有其他會執行指令的鍵或語法。
- **Decision**（鎖進 contracts/gemini-syntax.md）：
  - 只檢查轉成 `prompt` 的指令內容（`description` 不經過語法處理）。只有轉換目標含 gemini 時檢查（Edge Cases）。
  - **拒絕**：任何 `!{`（驚嘆號緊接左大括號）→ SH-E212，列出所有行號。不判斷大括號是否成對、不判斷是否在程式碼區塊內：Gemini 不區分 Markdown 程式碼區塊，寧可誤擋（紅線：不自動執行腳本）。
  - **警告並原樣保留**：`{{args}}` → SH-W211；`@{` → SH-W212（每種語法一則警告，列出所有行號）。
- **Rationale**：PM 裁示（spec Clarifications 第 2 輪）。字面比對 `!{` 比解析成對大括號簡單，而且不會因為大括號不成對而漏擋。
- **Alternatives**：把 `!{` 改寫成別的字（跳脫）：Gemini 沒有文件化的跳脫方式，改寫會讓輸出與來源不一致（FR-005），不採用。

### R4a. 重大外部變化：Gemini CLI 已由 Antigravity CLI 取代（**需 PM 決定**）

- **事實**：
  - Gemini CLI 官方文件每一頁都有橫幅：「Gemini CLI was replaced by Antigravity CLI on June 18th, 2026」（<https://antigravity.google>）。
  - Antigravity CLI（指令 `agy`）的遷移文件 <https://antigravity.google/docs/cli/gcli-migration/> 說它保留 Gemini CLI 主要建構的相容性，`GEMINI.md`、`AGENTS.md` 仍會讀取；但**我們查到的頁面都沒有提到 `.gemini/commands/*.toml`**。舊擴充套件的指令要用 `agy plugin import gemini` **轉換成 Skill**，不是直接載入。
  - Antigravity 的 workspace Skill 位置是 `.agents/skills/<name>/`（`.gemini/skills/` 不載入，要改名）。Gemini CLI 本身也支援 Agent Skills：`.gemini/skills/` 與別名 `.agents/skills/`（<https://geminicli.com/docs/cli/skills/>）。
- **影響**：spec FR-005 規定 Gemini 輸出是「自訂指令檔」（TOML）。已安裝 Gemini CLI 的使用者仍可使用；改用 Antigravity CLI 的使用者**可能讀不到** TOML 指令，SC-006 實機驗收可能失敗。
- **本計畫的處理**：照凍結的 spec 實作 TOML（不自行改需求，constitution I）。轉換器以「每個 CLI 一個 renderer」設計，若 PM 改 spec，只要新增或替換 gemini renderer。
- **建議 PM 決定**（寫在回報）：
  - A. 維持 spec：gemini＝`.gemini/commands/<name>.toml`。成本 0；風險是 Antigravity 使用者不能用。
  - B. 改 spec：gemini 目標改輸出 Agent Skill（`.agents/skills/<name>/`，與 Codex 原生輸出相同）；或兩種都輸出。Gemini 的 `!{...}` 限制與腳本警告就不再需要；約可省 0.5 人天，但要走 spec 修改與重新凍結。
  - 需要 004 一起考慮：`.agents/skills/` 同時被 Codex、Gemini CLI、Antigravity 讀取，安裝時不能重複寫入。

## R5. Gemini TOML 的寫法（FR-005、SC-004）

- **Decision**：
  - 檔案開頭是 TOML 註解行（`#`），寫追溯資訊（FR-006：名稱、版本、「由 SkillHub 產生，請勿手動修改」），不影響解析出的 `description` 與 `prompt`。
  - `description`：TOML **basic string**（`"..."`），跳脫 `\`、`"` 與所有控制字元（`\b \t \n \f \r`，其他用 `\uXXXX`）。001 已保證說明只有一行。
  - `prompt`：TOML **multi-line basic string**（`"""` 換行開頭），跳脫 `\` → `\\`、`"` → `\"`、除了 LF 與 tab 以外的控制字元 → `\uXXXX`。開頭 `"""` 後的換行會被 TOML 去掉，所以解析結果的第一個字元就是指令內容第一個字元。不使用 literal string（`'''`），因為它無法表示內容中的 `'''`。
  - 鍵的順序固定：`description`、`prompt`。
- **驗證方式**：測試以 **Tomlyn**（TOML 1.0 解析器）解析輸出，比對解析後的 `description`、`prompt` 與來源（LF、去 BOM）逐字相同；樣本含 `"""`、`'''`、`\`、`"`、tab、中文、emoji、`\u0000` 以外的控制字元。
- **新套件**（constitution IV，只在測試專案使用）：`Tomlyn` 2.11.1（2026-11-08 發佈，BSD-2-Clause，xoofx 維護，NuGet 上 56 個版本、持續更新）。產品程式碼不引入。T001 再確認 net8.0 相容並寫入 `Directory.Packages.props`。
- **Alternatives**：自己寫 TOML 解析器驗證：用自己的寫法驗證自己的寫法，不能證明「標準解析器可以解析」（SC-004）。

## R6. 程式放在哪裡

- **Decision**：
  - **Domain**（`SkillHub.Domain/Conversion/`，純函式）：文字正規化、三種 renderer、Gemini 語法掃描、Codex 標記掃描、小型 YAML／TOML 字串跳脫。輸入是 001 的 `SkillDocument`＋`SkillMetadata`＋已讀入的腳本位元組；輸出是「相對路徑＋位元組」清單與 issue。
  - **Application**（`SkillHub.Application/Conversion/`）：`ConvertSkillsUseCase`：找 Skill（001 `ISkillLocator`）→ 001 `SkillValidator` → 目標檢查 → 同名檢查 → 讀腳本 → renderer → 交給 `IConversionOutputWriter` 一次寫入一份 Skill。另提供不碰磁碟的 `ConvertInMemory`，供 003 打包使用（003 research R15 的 `ISkillConverter` 可直接呼叫，不必寫暫存資料夾）。
  - **Infrastructure**：`ScriptContentReader`（讀腳本位元組）、`AtomicOutputWriter`（R8）、`OutputPathGuard`（R9）。
  - **Cli**：在現有 `skillhub` 加 `convert` 指令（R10）。
- **Rationale**：FR-001「同一套規則」＝直接呼叫 001 的 `SkillValidator`；FR-013「與 001 驗證相同的使用方式」＝同一個 `skillhub` 指令。不新增專案（constitution V）。
- **Alternatives**：獨立的 `skillhub-convert` 主控台程式：多一個組合根，作者要裝兩個工具。

## R7. 確定性輸出（FR-007、SC-002）

- **Decision**：
  - 文字正規化：去掉 UTF-8 BOM；`\r\n` → `\n`，單獨的 `\r` → `\n`。不改其他字元、不做 Unicode 正規化、不去行尾空白。
  - 產生的檔案（Codex `SKILL.md` 的描述資訊、`AGENTS.md` 區塊、Gemini TOML）一律以 `\n` 結尾；Claude `SKILL.md` 是來源全文，結尾照來源（只做正規化），維持「與來源一致」。
  - UTF-8 無 BOM 寫出（`new UTF8Encoding(false)`）。
  - 檔案清單與結果中的路徑一律 `/`，依序數排序；Skill 依來源路徑序數排序（與 001 相同）。
  - 輸出不含時間、電腦名稱、絕對路徑、工具版本以外的變動資訊。**工具版本也不寫進輸出檔**（升版不該讓未變更的 Skill 的 sha256 改變；003 的 index 以 `release-record.json` 記錄工具版本）。
  - 附帶腳本：位元組原樣（不改換行、不改編碼），符號連結複製目標內容。
- **驗證**：快照測試（FR-012）＋CRLF／BOM 變體雜湊比對＋Windows／Linux 都跑（003 `ci.yml` 雙 OS，SC-002）。

## R8. 全有或全無寫入（FR-008、FR-011）

- **Decision**（`AtomicOutputWriter`）：
  1. 先在記憶體中產生這份 Skill 所有目標的所有檔案；任何轉換錯誤都在寫磁碟之前發生，這時輸出資料夾完全沒被碰過。
  2. 建立輸出資料夾內的暫存區 `<out>/.skillhub-staging/<隨機 id>/`（FR-008：暫存只能在記憶體或輸出資料夾內；**不使用系統暫存資料夾**，FR-011），把檔案寫到 `new/`。
  3. 「受管理單位」：每個 CLI 對這份 Skill 管理的路徑（contracts/output-formats.md §1，例如 Claude 是 `.claude/skills/<name>/` 整個資料夾）。對每個單位：既有內容移到暫存區 `backup/`，再把 `new/` 中的內容移到位置上（同一磁碟區內的 `Directory.Move`／`File.Move`，不跨磁碟區）。
  4. 任何一步失敗：依相反順序把已移入的刪除、把 `backup/` 移回原位，回報 SH-E215。
  5. 最後（成功或失敗）刪除整個 `.skillhub-staging/<id>/`；暫存區空了就刪除 `.skillhub-staging/`。
  - 成功時「整份替換」：舊輸出中這次不存在的檔案因為整個單位被替換而消失；同一 Skill 其他 CLI 的單位、輸出資料夾其他檔案都不動（Edge Cases）。
- **限制（寫在 quickstart，QA 知悉）**：程序被強制終止或斷電時，可能留下 `.skillhub-staging/`；下次轉換開始時刪除超過 0 秒、名稱符合 `.skillhub-staging/<id>` 的殘留（只刪這個資料夾，不碰其他檔案）。這不違反 FR-008（FR-008 描述的是轉換結束時的狀態）。
- **測試**：以可注入失敗的檔案系統抽象（`IOutputFileSystem`）在第 N 次寫入／移動時丟例外，驗證「原本沒有舊輸出 → 沒有任何檔案」「原本有舊輸出 → 位元組完全相同」「沒有暫存區殘留」（SC-003）。
- **Alternatives**：直接寫最終位置、失敗時刪除：失敗發生在覆寫一半時無法還原舊輸出。

## R9. 輸出資料夾的安全檢查（FR-011、Edge Cases）

- **Decision**（`OutputPathGuard`，轉換任何 Skill 前執行，失敗時整個請求不轉換）：
  - 輸出路徑是既有的一般檔案 → SH-E214。
  - 解析真實路徑：輸出資料夾存在時用 001 的 `PhysicalSkillFileSystem.TryResolveRealPath`（逐段解析符號連結）；不存在時解析最近存在的上層資料夾再接上剩餘部分。來源（單一 Skill 時是 Skill 資料夾；資料夾轉換時是該資料夾）也同樣解析。
  - 輸出真實路徑等於來源或在來源之下 → SH-E214。比較時 Windows 不分大小寫、Linux 分大小寫，並以「路徑＋分隔符號」前綴比較，避免 `skills2` 被當成 `skills` 的子資料夾。
  - 輸出資料夾不存在 → 自動建立（Edge Cases），建立發生在檢查通過後。
  - 輸出資料夾在來源的**上層**（例如來源 `skills/`、輸出 `.`）是允許的。
- **Rationale**：避免轉換結果被下一次轉換當成來源，或覆寫來源。

## R10. 指令與結果格式（FR-010、FR-013）

- **Decision**：
  - `skillhub convert <path> --out <dir> [--target <cli>]… [--format text|json] [--ci] [--verbose]`（contracts/cli-convert.md）。`--target` 可重複或以逗號分隔；不給＝每份 Skill 各自宣告的全部 CLI。
  - 參數錯誤（含不認識的 CLI 名稱）沿用 001 的 SH-E190／結束碼 64（同一個 `skillhub` 程式，同一個參數錯誤碼），不轉換任何 Skill。
  - 結束碼：`0` 全部成功（可有警告）、`20` 至少一份 Skill 失敗（含輸出路徑被拒絕）、`64` 參數錯誤、`70` 內部錯誤。`20` 不與 001（10）、003（30–33、75）、004（1–6）重複。
  - JSON 結構：contracts/conversion-result.schema.json，沿用 001 `validation-result.schema.json` 的寫法（`schemaVersion`、`tool`、`mode`、`summary`、`results[]`，issue 四欄位）。
- **Rationale**：作者與 CI 用法與 `skillhub validate` 一致（FR-013）。

## R11. 錯誤碼與警告碼的編號（FR-010，**需 PM 確認**）

- **事實**：PM 指示 002 使用 `SH-E2xx`／`SH-W2xx`。但 **006 已經使用 `SH-E201`–`SH-E206`、`SH-E299`**（`src/SkillHub.Domain/ErrorCodes.cs`、specs/006-web-ui/contracts/error-codes.md），另有 `SH-W104`、`SH-W105`。
- **Decision**：002 使用 **`SH-E210`–`SH-E219`** 與 **`SH-W210`–`SH-W219`**，避開 006 的 `SH-E201`–`E209`、`SH-E299`，也避開 001（`SH-E1xx`、`SH-W101`–`W103`）、003（`SH-E3xx`、`SH-W3xx`）、RFC-001 §4.6／004（`SH-E001`–`E006`）。清單見 contracts/error-codes.md。測試檢查全部碼唯一。
- **請 PM 確認**：區段劃分「`SH-E201`–`E209`、`E299` 屬 006；`SH-E210`–`E219`、`SH-W210`–`W219` 屬 002」，並寫入 roadmap 或 constitution 的編號表，避免 004 等之後撞號。

## R12. 新增套件

- **Decision**：產品程式碼**不新增套件**（YAML／TOML 輸出都是固定格式的字串跳脫，數十行；001 的 YamlDotNet 只用在讀取，留在 Infrastructure）。測試專案新增 `Tomlyn`（R5）。
