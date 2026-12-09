# Feature Specification: 格式轉換器（Claude / Codex / Antigravity）

**Feature Branch**: `002-format-converter`

**Created**: 2026-12-04

**Status**: Frozen（2026-12-08 QA DoR 25/25 READY、speckit-analyze PASS〔0 CRITICAL〕，PM 核准估時 6.75 人天；Analyze F1–F5、F7 由 Developer 於實作前修正 plan/tasks/contracts，不變更本規格）

**Input**: User description: "F02 格式轉換器。作者只維護一份符合 001 格式的 Skill 來源檔，轉換器依 Skill 宣告的支援 CLI，產生 Claude Code、Codex CLI、Gemini CLI 各自可以直接讀取的輸出。輸出要穩定、可重現，供 003 CI 打包計算 sha256、004 安裝器寫入使用者專案。"（來源：`docs/roadmap.md` F02、US-01 各 target 輸出；`docs/rfc/RFC-001-skillhub.md` §4.4、§9）

## Clarifications

### Session 2026-12-04

- Q: Codex 要產生原生 Skill，還是寫進 `AGENTS.md`？ → A: 兩種都產生。原生 Skill 是主要輸出；另外產生一段可附加到 `AGENTS.md` 的標記區塊，給不支援 Skill 目錄的 Codex 版本使用。要用哪一種，由 004 安裝器在安裝時決定。（RFC-001 §9 第 4 點；PM 採建議方案，使用者已指示「繼續完成 002」）
- Q: Gemini 的指令檔無法附帶腳本，Skill 有腳本時怎麼辦？ → A: 照樣轉換，腳本一起放進輸出，並在結果中顯示警告，提醒「Gemini 不會自動知道腳本位置，指令內容要用相對路徑描述」。不因為有腳本就拒絕轉換。（**2026-12-08 已由下方 Antigravity 決議取代**）
- Q: 轉換器只產生檔案，還是直接安裝到使用者專案？ → A: 只把結果寫到指定的輸出資料夾。寫進使用者專案、lock 檔、更新與移除，都是 004 的範圍。

### Session 2026-12-04（QA checklist 第 1 輪，PM 裁示）

- Q: Gemini 指令檔中會執行 shell 指令或注入檔案內容的語法怎麼處理？ → A: 會執行 shell 指令的語法（如 `!{...}`）一律拒絕轉換，守住「不自動執行腳本」紅線；會注入檔案內容的語法（如 `@{...}`）與參數替換字樣（如 `{{args}}`）原樣保留並顯示警告。實際語法清單由 Developer 在 `research.md` 依 Gemini CLI 官方文件查證後鎖進 `contracts/`；查到其他會執行指令的語法，同樣拒絕。（**2026-12-08 已由下方 Antigravity 決議取代**）
- Q: 同一次資料夾轉換有兩份以上 Skill 名稱相同？ → A: 所有同名的 Skill 都判定失敗，不寫入該名稱的任何輸出；其他 Skill 照常轉換，整體結束狀態為失敗。
- Q: 已有舊輸出、這次轉換失敗？ → A: 舊輸出維持轉換前的原狀，不刪除也不部分覆蓋。
- Q: 批次轉換資料夾時指定了某個 CLI，但部分 Skill 沒宣告支援它？ → A: 這些 Skill 判定失敗（與 FR-002 一致），其他 Skill 照常輸出，整體結束狀態為失敗。可以一次指定多個 CLI。
- Q: Codex 的 `AGENTS.md` 備援區塊遇到附帶腳本？ → A: 區塊不包含腳本內容，轉換時顯示警告：「`AGENTS.md` 備援方式不會自動提供腳本，請改用原生 Skill 或由 004 安裝腳本」。原生 Skill 照常附帶腳本。

### Session 2026-12-08（使用者決定：Gemini CLI 改為 Antigravity CLI）

- 背景：Developer 在 `research.md` 查證，Gemini CLI 已於 2026-06-18 由 Antigravity CLI 取代，官方不再以 `.gemini/commands/*.toml` 為主要擴充方式；Antigravity 讀取 project 範圍的 Agent Skill。
- Q: 第三種輸出改成什麼？ → A: 使用者決定改為 **Antigravity CLI**，不再產生 Gemini 自訂指令檔。CLI 識別名稱改為 `antigravity`。
- Q: 001 格式的支援 CLI 清單怎麼辦？ → A: 001 的可用值由 `claude、codex、gemini` 改為 `claude、codex、antigravity`。目前 Registry 還沒有任何已發佈的 Skill，直接替換，不保留 `gemini` 舊名。001 規格、契約、範例與測試樣本，以及 006 網頁中的 CLI 清單，由 Developer 在 002 實作時一併更新（跨功能變更，PM 已在 001 規格記錄）。
- Q: Antigravity 與 Codex 原生 Skill 讀同一個位置怎麼辦？ → A: 兩者若讀取相同位置與格式，MUST 產生逐位元相同的檔案，讓 004 同時安裝兩者時不會互相衝突；實際位置與格式以 `research.md` 查證為準。
- Q: 原本針對 Gemini `!{...}`、`@{...}`、`{{args}}` 的規則？ → A: 改為通用規則：任何目標 CLI 會在載入或呼叫 Skill 時**自動執行指令**的語法，轉換到該 CLI 時一律拒絕；會自動讀入檔案或替換參數的語法，原樣保留並顯示警告。各 CLI 的實際語法清單由 Developer 依官方文件查證，鎖進 `contracts/`。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 一份來源，產生三種 CLI 的輸出 (Priority: P1)

Skill 作者寫好一份通過格式驗證的 Skill。執行轉換後，Skill 宣告支援的每一種 AI CLI，都會得到一份可以直接使用的輸出。作者不用自己研究三種 CLI 的格式。

**Why this priority**: 這是 F02 的核心價值，也是 RFC「一份格式發佈到三種 CLI」的承諾。004 安裝器和 003 CI 打包都要靠它。

**Independent Test**: 拿 001 的完整範例和 3 份種子 Skill 測試樣本執行轉換，確認每個宣告的 CLI 都有輸出，而且輸出內容和事先核准的快照完全一致。

**Acceptance Scenarios**:

1. **Given** 一份宣告支援 claude、codex、antigravity 的 Skill，**When** 執行轉換到全部 CLI，**Then** 產生 3 種 CLI 的輸出，結果顯示每一種的 CLI 與檔案清單，結束狀態為成功。
2. **Given** 一份 Skill，**When** 只指定轉換到 Claude，**Then** 產生 Claude 的輸出：Skill 的指令內容和描述資訊完整保留，附帶的腳本也一起放進輸出。
3. **Given** 一份 Skill，**When** 轉換到 Codex，**Then** 產生 Codex 原生 Skill 輸出（有附帶腳本時一起輸出），同時產生一段可附加到 `AGENTS.md` 的區塊。區塊有開始和結束標記，標記中寫著 Skill 名稱，讓 004 之後可以只替換或刪除這一段。Skill 有附帶腳本時，顯示警告說明 `AGENTS.md` 備援方式不會提供腳本。
4. **Given** 一份 Skill，**When** 轉換到 Antigravity，**Then** 產生 Antigravity CLI 在 project 範圍可以載入的 Skill，附帶腳本一起輸出並保持相對位置。
5. **Given** 一份同時宣告 codex 與 antigravity 的 Skill，**When** 兩者都轉換，**Then** 若兩種 CLI 讀取相同位置與格式，產生的這份 Skill 檔案逐位元相同。
6. **Given** 一份描述資訊或指令內容含有某個目標 CLI 會自動執行指令之語法或欄位的 Skill，**When** 轉換到該 CLI，**Then** 轉換失敗，指出語法所在的來源行號；轉換到不會執行該語法的 CLI 時不受影響。

---

### User Story 2 - 不合格或不支援時拒絕轉換，且不留下半成品 (Priority: P1)

來源格式不合格，或指定了 Skill 沒宣告的 CLI 時，轉換器要拒絕，並說清楚原因。拒絕時不能留下只寫了一半的輸出。

**Why this priority**: 錯誤的輸出一旦被 CI 打包發佈，所有人裝到的都是壞掉的 Skill。轉換器是發佈前最後一道把關。

**Independent Test**: 用 001 的錯誤範例集和「指定未宣告 CLI」的案例執行轉換，確認每次都失敗、原因清楚，而且輸出資料夾沒有新增任何檔案。

**Acceptance Scenarios**:

1. **Given** 一份格式驗證失敗的 Skill（例如缺少負責人），**When** 執行轉換，**Then** 轉換失敗，顯示和格式驗證相同的錯誤清單，不產生任何輸出。
2. **Given** 一份只宣告支援 claude 的 Skill，**When** 指定轉換到 codex，**Then** 轉換失敗，指出這個 Skill 不支援 codex，並列出它支援的 CLI。
3. **Given** 一份 Skill 在轉換途中發生錯誤（例如輸出資料夾無法寫入），**When** 轉換結束，**Then** 若原本沒有這份 Skill 的舊輸出，輸出資料夾中不存在它的任何檔案；若原本已有舊輸出，舊輸出維持轉換前的原狀。兩種情況都不會留下部分檔案或暫存檔。
4. **Given** 一個資料夾裡有 3 份 Skill，其中 1 份格式錯誤，**When** 轉換整個資料夾，**Then** 另外 2 份照常產生輸出，結果分別列出每一份（含來源路徑）成功或失敗，整體結束狀態為失敗。
5. **Given** 一個資料夾裡有 2 份 Skill 名稱相同、另 1 份名稱不同，**When** 轉換整個資料夾，**Then** 2 份同名 Skill 都失敗，結果指出重複的名稱與各自來源路徑，且不寫入該名稱的任何輸出；名稱不同的那份照常輸出，整體結束狀態為失敗。

---

### User Story 3 - 同樣輸入永遠得到同樣輸出，CI 可直接呼叫 (Priority: P2)

同一份 Skill 不管在誰的電腦上、轉換幾次，輸出的每個檔案內容都要完全相同。CI 可以用機器可讀的方式呼叫轉換器，拿到輸出清單。

**Why this priority**: 003 要依輸出計算 sha256 並寫入 index.json；004 安裝時要比對 sha256。輸出只要有一個位元不同，安裝就會被判定為完整性失敗。

**Independent Test**: 在 Windows 和 Linux 上，各轉換同一組 Skill 兩次，比對所有輸出檔案的雜湊值，必須全部相同。來源檔的換行符號改成 CRLF 或加上 BOM，輸出也不能改變。

**Acceptance Scenarios**:

1. **Given** 同一份 Skill，**When** 連續轉換兩次，**Then** 兩次輸出的檔案清單和每個檔案的內容完全相同。
2. **Given** 兩份只差在換行符號（LF 與 CRLF）或有無 BOM 的相同 Skill，**When** 分別轉換，**Then** 輸出完全相同。
3. **Given** CI 以機器可讀模式呼叫轉換，**When** 轉換完成，**Then** 結果包含每份 Skill 的來源路徑、名稱、版本、每個 CLI 的輸出檔案清單、警告與錯誤，成功和失敗有不同的結束狀態。

---

### Edge Cases

**會自動執行或讀入內容的語法**

- 描述資訊或指令內容含某個目標 CLI 會在載入或呼叫時自動執行指令的語法或欄位：轉換到該 CLI 時失敗，指出來源行號（多處一次列出）。只檢查本次轉換目標包含的 CLI。
- 描述資訊或指令內容含目標 CLI 會自動讀入檔案、替換參數或自動放行工具的語法或欄位：原樣保留，並顯示警告。
- 各 CLI 的實際語法清單以 `research.md` 查證結果為準，鎖進 `contracts/`。

**Codex 區塊標記**

- 指令內容或說明中出現任何 SkillHub 區塊標記格式的文字（不論是開始或結束標記、不論標記中是哪個 Skill 名稱）：轉換失敗，列出所有衝突的來源 `SKILL.md` 行號（與 001 相同的行號計算方式），避免 004 之後切錯區塊。只有轉換目標包含 codex 時才檢查。
- Skill 的名稱在 Codex 區塊標記或各 CLI 的 Skill 名稱中需要的字元限制：001 的名稱規則（小寫英數與連字號）已足夠，不另外轉換。

**輸出資料夾與舊輸出**

- 輸出資料夾裡已經有同一份 Skill、同一個 CLI 的舊輸出：轉換成功時整份替換成這次的結果，舊輸出中這次已不存在的檔案一併移除；同一份 Skill 其他 CLI 的舊輸出、以及輸出資料夾中其他檔案都不動；例外是 Codex 原生 Skill 與 Antigravity 共用同一個輸出位置時，轉換其中任一者，該共用位置依本次結果替換（Codex 的 `AGENTS.md` 區塊不受影響）。
- 轉換失敗且已有舊輸出：舊輸出維持原狀（見 FR-008）。
- 指定的輸出資料夾不存在：自動建立。
- 輸出資料夾指向來源（單一 Skill 資料夾或批次轉換的來源資料夾）本身或其子資料夾：拒絕轉換。比對前先解析真實路徑（含符號連結與 `..`）。
- 輸出路徑指向一個既有的一般檔案：拒絕轉換。

**附帶腳本**

- 附帶腳本是二進位檔或非 UTF-8 文字：原樣複製，不改換行、不改編碼。
- 附帶腳本是指向 Skill 資料夾內部的合法符號連結：輸出時複製它指向的檔案內容，不在輸出中建立符號連結。
- 同一個腳本被宣告多次（001 允許但警告）：只輸出一次。
- 腳本在深層子資料夾：保持相對位置；宣告時用 `\` 或 `/` 都視為相同位置，輸出與結果中的路徑一律用 `/`。
- 附帶腳本不存在或位置不合法：001 格式驗證就會擋下，轉換器不重複定義規則。

**其他**

- 描述資訊中的最低版本需求：轉換器不檢查使用者電腦上的 CLI 版本，只把需求帶進輸出結果，交給 004 / F09 使用。
- 格式以外的欄位（001 允許但會警告）：不寫進 Codex 與 Antigravity 的輸出。Claude 輸出保留來源的描述資訊欄位（含格式以外的欄位）與指令內容，但仍依 FR-007 統一轉為 UTF-8（無 BOM）與 LF 換行。001 的警告照常顯示。
- 未指定任何 CLI：預設轉換到 Skill 宣告支援的全部 CLI。
- 指定了 claude、codex、antigravity 以外的 CLI 名稱：視為呼叫參數錯誤，不轉換任何 Skill。

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: 轉換器 MUST 只接受通過 001 格式驗證的 Skill。驗證失敗時 MUST 停止轉換、不產生輸出，並回報與 001 相同的錯誤清單（同一套規則，不另外維護）。
- **FR-002**: 轉換器 MUST 支援 claude、codex、antigravity 三種輸出，可一次指定一個或多個 CLI，未指定時轉換到 Skill 宣告的全部 CLI。只能轉換到 Skill 宣告支援的 CLI：指定了某份 Skill 未宣告的 CLI 時，這份 Skill MUST 失敗並列出它支援的 CLI（批次轉換時其他 Skill 照常處理）。指定三種以外的 CLI 名稱 MUST 視為呼叫參數錯誤，不轉換任何 Skill。
- **FR-003**: Claude 輸出 MUST 是 Claude Code 在 project 範圍可以載入的 Skill，指令內容與描述資訊（含格式以外的欄位）和來源一致，附帶腳本一起輸出並保持相對位置。文字仍依 FR-007 正規化。命中 FR-005a 拒絕規則時轉換失敗。
- **FR-004**: Codex 輸出 MUST 包含兩份：(a) Codex CLI 在 project 範圍可以載入的原生 Skill：描述資訊只保留 001 的標準欄位（不含格式以外的欄位），欄位順序固定，實際欄位與順序由 Developer 在 `contracts/` 定義；附帶腳本一起輸出並保持相對位置。(b) 一段可附加到 `AGENTS.md` 的區塊，以帶有 Skill 名稱的開始、結束標記包住，內容包含 Skill 說明與指令內容，不包含腳本；Skill 有附帶腳本時 MUST 顯示警告。指令內容或說明中出現 SkillHub 區塊標記格式的文字時 MUST 失敗（見 Edge Cases）。
- **FR-005**: Antigravity 輸出 MUST 是 Antigravity CLI 在 project 範圍可以載入的 Skill：描述資訊只保留 001 的標準欄位（不含格式以外的欄位），欄位順序固定，實際欄位與順序由 Developer 在 `contracts/` 定義；附帶腳本一起輸出並保持相對位置。若 Antigravity 與 Codex 原生 Skill 讀取相同位置與格式，兩者的輸出 MUST 逐位元相同。
- **FR-005a**: 轉換到任一目標 CLI（claude、codex、antigravity）時，若 Skill 的描述資訊或指令內容含有該 CLI 會在載入或呼叫時自動執行指令的語法或欄位，MUST 轉換失敗並一次列出所有來源行號；含有該 CLI 會自動讀入檔案、替換參數或自動放行工具的語法或欄位時，原樣保留並顯示警告。只檢查本次轉換目標包含的 CLI。各 CLI 的實際語法與欄位清單依官方文件查證，由 Developer 鎖進 `contracts/`。
- **FR-006**: 每個輸出 MUST 可追溯來源：Codex 區塊中 MUST 註明 Skill 名稱、版本，以及「由 SkillHub 產生，請勿手動修改」。Claude、Codex 原生與 Antigravity Skill 以描述資訊中的名稱和版本追溯即可。
- **FR-007**: 輸出 MUST 可重現：相同來源內容在不同作業系統、不同時間轉換，所有輸出檔案的內容與檔案清單 MUST 完全相同。輸出文字檔統一用 UTF-8（無 BOM）與 LF 換行；輸出內容 MUST NOT 包含轉換時間、電腦名稱、絕對路徑等會變動的資訊。附帶腳本除外，原樣複製。
- **FR-008**: 單一 Skill 的轉換 MUST 是全有或全無：任一 CLI 的輸出失敗時，這份 Skill 本次的輸出全部不寫入（或全部還原）。原本沒有舊輸出時，失敗後輸出資料夾中 MUST NOT 有它的任何檔案；原本已有舊輸出時，舊輸出 MUST 維持轉換前原狀。轉換過程的暫存只能放在記憶體或輸出資料夾內部，結束時（不論成功或失敗）MUST 清除所有暫存檔。
- **FR-009**: 轉換器 MUST 能轉換單一 Skill，也能轉換一個資料夾內的所有 Skill。資料夾掃描規則（找哪些檔案、略過哪些資料夾、符號連結、空資料夾與路徑不存在）MUST 與 001 驗證完全相同，確保驗證和轉換看到同一組 Skill。轉換資料夾時，各 Skill 的結果分開列出；兩份以上 Skill 名稱相同時，這些同名 Skill MUST 全部失敗且不寫入該名稱的任何輸出；任一份失敗時，整體結束狀態為失敗，但其他 Skill 照常輸出。
- **FR-010**: 轉換結果 MUST 同時提供人看的文字與機器可讀格式。內容包含：每份 Skill 的來源路徑、名稱與版本（001 驗證失敗而無法取得時可留空）、每個 CLI 的輸出檔案清單（相對於輸出資料夾，路徑分隔一律用 `/`）、本次轉換之 CLI 的最低版本需求、警告、錯誤。Skill 與檔案清單 MUST 以固定順序排列，確保跨平台結果相同。001 的警告 MUST 一併列出；002 新增的警告與錯誤沿用 001 的欄位結構（位置、行號、原因、建議）。成功與失敗 MUST 回傳不同結束狀態。錯誤碼與警告碼依 `SH-Exxx`／`SH-Wxxx` 慣例，由 Developer 在 `contracts/` 定義，不得與 001 及 RFC-001 §4.6 已保留的代碼重複。
- **FR-011**: 轉換器 MUST NOT 執行附帶腳本，MUST NOT 連線到網路，MUST NOT 寫入輸出資料夾以外的任何位置（含系統暫存資料夾）。輸出資料夾在解析真實路徑後為來源（單一 Skill 或批次來源資料夾）本身或其子資料夾，或輸出路徑是既有的一般檔案時，MUST 拒絕。
- **FR-012**: 每種 CLI 的輸出 MUST 以快照測試鎖定。輸出格式有任何變更，都必須更新快照並在 PR 中被審查。
- **FR-013**: 作者 MUST 能在本機執行轉換並查看輸出，CI MUST 能以同一個功能呼叫轉換（與 001 驗證相同的使用方式）。把轉換接進 GitHub Actions 打包流程屬於 003 的範圍。
- **FR-014**: 格式說明文件 MUST 補充「各 CLI 會得到什麼」：每種 CLI 的輸出長相、Codex 與 Antigravity 是否共用同一份輸出、Codex 的 `AGENTS.md` 備援方式，並附一份完整範例的三種輸出。這份說明與範例輸出放在 002 自己的交付範圍（`specs/002-format-converter/` 底下，由 Developer 決定位置），並與 001 的格式說明互相連結；除 2026-12-08 使用者決定的 `gemini`→`antigravity` 跨功能變更外，不修改已凍結的 001 文件。

### Key Entities

- **轉換請求（Conversion Request）**：來源（單一 Skill 或資料夾）、要轉換的 CLI、輸出資料夾。
- **轉換輸出（Target Output）**：某一份 Skill 針對某一種 CLI 的產出檔案集合，以 Skill 名稱、版本、CLI 識別。
- **Codex 備援區塊（AGENTS.md Block）**：有開始、結束標記的一段文字，標記中含 Skill 名稱，供 004 附加、替換或移除。
- **轉換結果（Conversion Report）**：每份 Skill 的來源路徑、成功或失敗、各 CLI 的輸出檔案清單、最低版本需求、警告與錯誤。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 001 的完整範例與 3 份種子 Skill 測試樣本，轉換到各自宣告的 CLI，100% 成功，而且每份輸出都與核准的快照完全一致。
- **SC-002**: 同一組樣本在 Windows 與 Linux 各轉換兩次（含 CRLF、BOM 變體），所有輸出檔案的雜湊值 100% 相同。Linux 部分若本機無法執行，在 003 的 Linux CI 補測，並在 qa-report 標示「未測」。
- **SC-003**: 下列失敗案例 100% 轉換失敗，而且輸出資料夾沒有任何新增或變動的檔案（含預先放好舊輸出的情況）：001 的錯誤範例集、指定未宣告 CLI、Codex 區塊標記衝突、目標 CLI 會自動執行指令的語法、批次同名 Skill、輸出資料夾在來源內、轉換途中寫入失敗。
- **SC-004**: 同時宣告 codex 與 antigravity 的樣本，若兩者讀取相同位置與格式，兩份輸出 100% 逐位元相同；「會自動執行指令的語法」樣本 100% 被拒絕，「讀入檔案或替換參數」樣本 100% 保留原文並顯示警告。
- **SC-005**: 單一 Skill 轉換到三種 CLI，在一般開發機上 2 秒內完成。
- **SC-006**（實機指標，CLI 未安裝時標示「未測」，不阻擋 Go）: QA 在已安裝對應 CLI 的電腦上，把三種輸出放到測試專案，Claude Code、Codex CLI、Antigravity CLI 都能列出並呼叫該 Skill。

## Assumptions

- 來源格式、驗證規則與資料夾掃描規則沿用 001，不在 002 新增或修改格式欄位，也不修改已凍結的 001 文件；唯一例外是 2026-12-08 使用者決定的 `gemini`→`antigravity` 跨功能變更（已記錄於 `specs/001-skill-format/spec.md`）。
- 各 CLI 在 project 範圍讀取 Skill／指令的實際位置與檔案格式，由 Developer 在 `research.md` 依官方文件確認，寫進 `contracts/`；RFC-001 §4.4 的路徑是起點，以實際查證為準。
- 預設安裝範圍是 project（RFC-001 §9）；user 範圍的路徑差異由 004 處理。
- 套件打包（壓縮檔、sha256、index.json）屬於 003；寫進使用者專案、lock 檔、`AGENTS.md` 實際合併屬於 004。
- 各 CLI 格式改版很快，CLI 改版時由 QA 重新實測並更新快照（RFC-001 §7 風險對策）。
- 不支援 claude、codex、antigravity 以外的 CLI。Gemini CLI 已停止發展，不支援。
