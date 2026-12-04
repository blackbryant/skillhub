# Feature Specification: 格式轉換器（Claude / Codex / Gemini）

**Feature Branch**: `002-format-converter`

**Created**: 2026-12-04

**Status**: Clarified

**Input**: User description: "F02 格式轉換器。作者只維護一份符合 001 格式的 Skill 來源檔，轉換器依 Skill 宣告的支援 CLI，產生 Claude Code、Codex CLI、Gemini CLI 各自可以直接讀取的輸出。輸出要穩定、可重現，供 003 CI 打包計算 sha256、004 安裝器寫入使用者專案。"（來源：`docs/roadmap.md` F02、US-01 各 target 輸出；`docs/rfc/RFC-001-skillhub.md` §4.4、§9）

## Clarifications

### Session 2026-12-04

- Q: Codex 要產生原生 Skill，還是寫進 `AGENTS.md`？ → A: 兩種都產生。原生 Skill 是主要輸出；另外產生一段可附加到 `AGENTS.md` 的標記區塊，給不支援 Skill 目錄的 Codex 版本使用。要用哪一種，由 004 安裝器在安裝時決定。（RFC-001 §9 第 4 點；PM 採建議方案，使用者已指示「繼續完成 002」）
- Q: Gemini 的指令檔無法附帶腳本，Skill 有腳本時怎麼辦？ → A: 照樣轉換，腳本一起放進輸出，並在結果中顯示警告，提醒「Gemini 不會自動知道腳本位置，指令內容要用相對路徑描述」。不因為有腳本就拒絕轉換。
- Q: 轉換器只產生檔案，還是直接安裝到使用者專案？ → A: 只把結果寫到指定的輸出資料夾。寫進使用者專案、lock 檔、更新與移除，都是 004 的範圍。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 一份來源，產生三種 CLI 的輸出 (Priority: P1)

Skill 作者寫好一份通過格式驗證的 Skill。執行轉換後，Skill 宣告支援的每一種 AI CLI，都會得到一份可以直接使用的輸出。作者不用自己研究三種 CLI 的格式。

**Why this priority**: 這是 F02 的核心價值，也是 RFC「一份格式發佈到三種 CLI」的承諾。004 安裝器和 003 CI 打包都要靠它。

**Independent Test**: 拿 001 的完整範例和 3 份種子 Skill 測試樣本執行轉換，確認每個宣告的 CLI 都有輸出，而且輸出內容和事先核准的快照完全一致。

**Acceptance Scenarios**:

1. **Given** 一份宣告支援 claude、codex、gemini 的 Skill，**When** 執行轉換到全部 CLI，**Then** 產生 3 份輸出，結果顯示每一份的 CLI 與檔案清單，結束狀態為成功。
2. **Given** 一份 Skill，**When** 只指定轉換到 Claude，**Then** 產生 Claude 的輸出：Skill 的指令內容和描述資訊完整保留，附帶的腳本也一起放進輸出。
3. **Given** 一份 Skill，**When** 轉換到 Codex，**Then** 產生 Codex 原生 Skill 輸出，同時產生一段可附加到 `AGENTS.md` 的區塊。區塊有開始和結束標記，標記中寫著 Skill 名稱，讓 004 之後可以只替換或刪除這一段。
4. **Given** 一份 Skill，**When** 轉換到 Gemini，**Then** 產生 Gemini 自訂指令檔。Skill 的說明會成為指令說明，指令內容會成為指令提示，而且這份檔案可以被正確解析。
5. **Given** 一份有附帶腳本的 Skill，**When** 轉換到 Gemini，**Then** 轉換成功，腳本放進輸出，並顯示一則警告，說明 Gemini 不會自動載入腳本。

---

### User Story 2 - 不合格或不支援時拒絕轉換，且不留下半成品 (Priority: P1)

來源格式不合格，或指定了 Skill 沒宣告的 CLI 時，轉換器要拒絕，並說清楚原因。拒絕時不能留下只寫了一半的輸出。

**Why this priority**: 錯誤的輸出一旦被 CI 打包發佈，所有人裝到的都是壞掉的 Skill。轉換器是發佈前最後一道把關。

**Independent Test**: 用 001 的錯誤範例集和「指定未宣告 CLI」的案例執行轉換，確認每次都失敗、原因清楚，而且輸出資料夾沒有新增任何檔案。

**Acceptance Scenarios**:

1. **Given** 一份格式驗證失敗的 Skill（例如缺少負責人），**When** 執行轉換，**Then** 轉換失敗，顯示和格式驗證相同的錯誤清單，不產生任何輸出。
2. **Given** 一份只宣告支援 claude 的 Skill，**When** 指定轉換到 codex，**Then** 轉換失敗，指出這個 Skill 不支援 codex，並列出它支援的 CLI。
3. **Given** 一份 Skill 在轉換途中發生錯誤（例如輸出資料夾無法寫入），**When** 轉換結束，**Then** 這份 Skill 的輸出完全不存在，不會只有部分檔案。
4. **Given** 一個資料夾裡有 3 份 Skill，其中 1 份格式錯誤，**When** 轉換整個資料夾，**Then** 另外 2 份照常產生輸出，結果分別列出每一份成功或失敗，整體結束狀態為失敗。

---

### User Story 3 - 同樣輸入永遠得到同樣輸出，CI 可直接呼叫 (Priority: P2)

同一份 Skill 不管在誰的電腦上、轉換幾次，輸出的每個檔案內容都要完全相同。CI 可以用機器可讀的方式呼叫轉換器，拿到輸出清單。

**Why this priority**: 003 要依輸出計算 sha256 並寫入 index.json；004 安裝時要比對 sha256。輸出只要有一個位元不同，安裝就會被判定為完整性失敗。

**Independent Test**: 在 Windows 和 Linux 上，各轉換同一組 Skill 兩次，比對所有輸出檔案的雜湊值，必須全部相同。來源檔的換行符號改成 CRLF 或加上 BOM，輸出也不能改變。

**Acceptance Scenarios**:

1. **Given** 同一份 Skill，**When** 連續轉換兩次，**Then** 兩次輸出的檔案清單和每個檔案的內容完全相同。
2. **Given** 兩份只差在換行符號（LF 與 CRLF）或有無 BOM 的相同 Skill，**When** 分別轉換，**Then** 輸出完全相同。
3. **Given** CI 以機器可讀模式呼叫轉換，**When** 轉換完成，**Then** 結果包含每份 Skill 的名稱、版本、每個 CLI 的輸出檔案清單、警告與錯誤，成功和失敗有不同的結束狀態。

---

### Edge Cases

- 指令內容裡出現會破壞 Gemini 指令檔語法的文字（例如三個連續引號、反斜線、`{{args}}` 這類 Gemini 會替換的字樣）：輸出仍要能被正確解析，而且解析回來的提示文字要和原本的指令內容一致。`{{args}}` 等字樣原樣保留，並顯示警告，提醒作者 Gemini 會替換它。
- 指令內容裡已經出現和 Codex 區塊標記相同的文字：轉換失敗，指出衝突的行號，避免 004 之後切錯區塊。
- Skill 的名稱在 Codex 區塊標記或 Gemini 指令名稱中需要的字元限制：001 的名稱規則（小寫英數與連字號）已足夠，不另外轉換。
- 輸出資料夾裡已經有同一份 Skill、同一個 CLI 的舊輸出：整份替換成這次的結果；輸出資料夾中其他檔案不動。
- 指定的輸出資料夾不存在：自動建立。輸出資料夾指向來源 Skill 資料夾本身或它的子資料夾：拒絕轉換，避免覆蓋來源。
- 附帶腳本是二進位檔或非 UTF-8 文字：原樣複製，不改換行、不改編碼。
- 附帶腳本不存在或位置不合法：001 格式驗證就會擋下，轉換器不重複定義規則。
- 描述資訊中的最低版本需求：轉換器不檢查使用者電腦上的 CLI 版本，只把需求帶進輸出結果，交給 004 / F09 使用。
- 格式以外的欄位（001 允許但會警告）：不寫進 Codex 與 Gemini 的輸出；Claude 輸出保留原檔內容。警告照常顯示。
- 未指定任何 CLI：預設轉換到 Skill 宣告支援的全部 CLI。

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: 轉換器 MUST 只接受通過 001 格式驗證的 Skill。驗證失敗時 MUST 停止轉換、不產生輸出，並回報與 001 相同的錯誤清單（同一套規則，不另外維護）。
- **FR-002**: 轉換器 MUST 支援 claude、codex、gemini 三種輸出，只能轉換到 Skill 宣告支援的 CLI。指定未宣告的 CLI MUST 失敗，並列出該 Skill 支援的 CLI。未指定時，轉換到全部宣告的 CLI。
- **FR-003**: Claude 輸出 MUST 是 Claude Code 在 project 範圍可以載入的 Skill，指令內容與描述資訊和來源一致，附帶腳本一起輸出並保持相對位置。
- **FR-004**: Codex 輸出 MUST 包含兩份：(a) Codex CLI 在 project 範圍可以載入的原生 Skill；(b) 一段可附加到 `AGENTS.md` 的區塊，以帶有 Skill 名稱的開始、結束標記包住，內容包含 Skill 說明與指令內容。
- **FR-005**: Gemini 輸出 MUST 是 Gemini CLI 在 project 範圍可以載入的自訂指令檔：Skill 說明對應指令說明，指令內容對應指令提示。檔案 MUST 能被標準解析器解析，解析後的提示文字 MUST 與來源指令內容一致。有附帶腳本時，腳本一起輸出並顯示警告。
- **FR-006**: 每個輸出 MUST 可追溯來源：Codex 區塊與 Gemini 指令檔中 MUST 註明 Skill 名稱、版本，以及「由 SkillHub 產生，請勿手動修改」。Claude 與 Codex 原生 Skill 以描述資訊中的名稱和版本追溯即可。
- **FR-007**: 輸出 MUST 可重現：相同來源內容在不同作業系統、不同時間轉換，所有輸出檔案的內容與檔案清單 MUST 完全相同。輸出文字檔統一用 UTF-8（無 BOM）與 LF 換行；輸出內容 MUST NOT 包含轉換時間、電腦名稱、絕對路徑等會變動的資訊。附帶腳本除外，原樣複製。
- **FR-008**: 單一 Skill 的轉換 MUST 是全有或全無：任一 CLI 的輸出失敗時，這份 Skill 本次的輸出全部不寫入（或全部還原），不留下半成品。
- **FR-009**: 轉換器 MUST 能轉換單一 Skill，也能轉換一個資料夾內的所有 Skill。轉換資料夾時，各 Skill 的結果分開列出；任一份失敗時，整體結束狀態為失敗，但其他 Skill 照常輸出。
- **FR-010**: 轉換結果 MUST 同時提供人看的文字與機器可讀格式。內容包含：每份 Skill 的名稱、版本、每個 CLI 的輸出檔案清單（相對於輸出資料夾）、最低版本需求、警告、錯誤。成功與失敗 MUST 回傳不同結束狀態。錯誤碼依 `SH-Exxx` 慣例，由 Developer 在 `contracts/` 定義，並與 001 的錯誤碼不重複。
- **FR-011**: 轉換器 MUST NOT 執行附帶腳本，MUST NOT 連線到網路，MUST NOT 寫入輸出資料夾以外的任何位置。輸出資料夾為來源資料夾本身或其子資料夾時 MUST 拒絕。
- **FR-012**: 每種 CLI 的輸出 MUST 以快照測試鎖定。輸出格式有任何變更，都必須更新快照並在 PR 中被審查。
- **FR-013**: 作者 MUST 能在本機執行轉換並查看輸出，CI MUST 能以同一個功能呼叫轉換（與 001 驗證相同的使用方式）。把轉換接進 GitHub Actions 打包流程屬於 003 的範圍。
- **FR-014**: 格式說明文件 MUST 補充「各 CLI 會得到什麼」：每種 CLI 的輸出長相、Gemini 腳本限制、Codex 的 `AGENTS.md` 備援方式，並附一份完整範例的三種輸出。

### Key Entities

- **轉換請求（Conversion Request）**：來源（單一 Skill 或資料夾）、要轉換的 CLI、輸出資料夾。
- **轉換輸出（Target Output）**：某一份 Skill 針對某一種 CLI 的產出檔案集合，以 Skill 名稱、版本、CLI 識別。
- **Codex 備援區塊（AGENTS.md Block）**：有開始、結束標記的一段文字，標記中含 Skill 名稱，供 004 附加、替換或移除。
- **轉換結果（Conversion Report）**：每份 Skill 的成功或失敗、各 CLI 的輸出檔案清單、最低版本需求、警告與錯誤。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 001 的完整範例與 3 份種子 Skill 測試樣本，轉換到各自宣告的 CLI，100% 成功，而且每份輸出都與核准的快照完全一致。
- **SC-002**: 同一組樣本在 Windows 與 Linux 各轉換兩次（含 CRLF、BOM 變體），所有輸出檔案的雜湊值 100% 相同。Linux 部分若本機無法執行，在 003 的 Linux CI 補測，並在 qa-report 標示「未測」。
- **SC-003**: 001 的錯誤範例集與「指定未宣告 CLI」案例，100% 轉換失敗，而且輸出資料夾沒有任何新增或變動的檔案。
- **SC-004**: 所有 Gemini 輸出都能被標準 TOML 解析器解析，解析後的提示文字與來源指令內容 100% 一致（含 Edge Cases 列出的特殊字元樣本）。
- **SC-005**: 單一 Skill 轉換到三種 CLI，在一般開發機上 2 秒內完成。
- **SC-006**（實機指標，CLI 未安裝時標示「未測」，不阻擋 Go）: QA 在已安裝對應 CLI 的電腦上，把三種輸出放到測試專案，Claude Code、Codex CLI、Gemini CLI 都能列出並呼叫該 Skill。

## Assumptions

- 來源格式與驗證規則沿用 001，不在 002 新增或修改格式欄位。
- 各 CLI 在 project 範圍讀取 Skill／指令的實際位置與檔案格式，由 Developer 在 `research.md` 依官方文件確認，寫進 `contracts/`；RFC-001 §4.4 的路徑是起點，以實際查證為準。
- 預設安裝範圍是 project（RFC-001 §9）；user 範圍的路徑差異由 004 處理。
- 套件打包（壓縮檔、sha256、index.json）屬於 003；寫進使用者專案、lock 檔、`AGENTS.md` 實際合併屬於 004。
- 各 CLI 格式改版很快，CLI 改版時由 QA 重新實測並更新快照（RFC-001 §7 風險對策）。
- 不支援 claude、codex、gemini 以外的 CLI。
