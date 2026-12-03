# Feature Specification: 統一 Skill 格式與格式驗證

**Feature Branch**: `001-skill-format`

**Created**: 2026-12-03

**Status**: Clarified

**Input**: User description: "F01 統一 Skill 格式（SKILL.md + frontmatter）與格式驗證。Skill 作者只維護一份來源檔，就能發佈給 Claude Code、Codex CLI、Gemini CLI 使用；格式錯誤要在送審前就被發現，並指出欄位與行號。"（來源：`docs/roadmap.md` F01、US-03 schema 部分；`docs/rfc/RFC-001-skillhub.md` §4.3、§9）

## Clarifications

### Session 2026-12-03

- Q: 負責人（owner）可以填什麼？ → A: 只能填 GitHub 團隊（`@<組織>/<團隊>`），不接受個人帳號。（PM 採建議方案，使用者已授權「跑完全開發」）
- Q: 作者什麼時候可以在本機驗證格式？ → A: F01 就提供，不等 F04。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 作者寫出一份符合格式的 Skill (Priority: P1)

Skill 作者依照統一格式，寫一份 Skill 來源檔。檔案裡要有描述資訊（名稱、版本、說明、負責人、支援的 AI CLI），也要有給 AI 看的指令內容。作者不需要為三種 AI CLI 各寫一份。

**Why this priority**: 統一格式是整個 SkillHub 的地基。轉換器（F02）、Registry 與 CI 閘門（F03／F05）、安裝器（F04）都靠這份格式運作。沒有它，後面的功能都做不出來。

**Independent Test**: 拿已決議的三個種子 Skill（PR 自檢、Gherkin 轉測試、Log 去識別化），用這份格式各寫一份。只要都能通過驗證，而且每份必填資訊都能被正確讀出，就算完成。

**Acceptance Scenarios**:

1. **Given** 作者寫的 Skill 有齊全的必填資訊和非空白的指令內容，**When** 執行格式驗證，**Then** 驗證通過，並列出讀到的名稱、版本、負責人、支援的 CLI。
2. **Given** 一份 Skill 只宣告支援 Claude 和 Gemini，**When** 執行格式驗證，**Then** 驗證通過，且支援清單只有這兩個 CLI。
3. **Given** 一份 Skill 列出附帶的腳本，而且腳本都在這個 Skill 自己的資料夾內，**When** 執行格式驗證，**Then** 驗證通過，並列出腳本清單。

---

### User Story 2 - 格式錯誤時得到明確、可直接修正的回饋 (Priority: P1)

作者的 Skill 格式不對時，驗證結果要一次列出所有問題。每個問題都要寫出是哪個欄位、在第幾行、要怎麼改。作者不用一直重送來試錯。

**Why this priority**: 這直接對應 US-03 的「缺少 owner 時指出欄位與行號」，也是降低 PR 退件率這個 KPI 的關鍵。

**Independent Test**: 準備一組故意寫錯的 Skill 範例，例如缺少負責人、版本格式錯、名稱不合規則、宣告了不認識的 CLI。逐一驗證，確認每個錯誤都被找到，訊息也有寫出欄位和行號。

**Acceptance Scenarios**:

1. **Given** Skill 的負責人填的是個人帳號 `@alice`，**When** 執行格式驗證，**Then** 驗證失敗，指出負責人必須是 GitHub 團隊，格式為 `@<組織>/<團隊>`。
2. **Given** Skill 缺少「負責人」，**When** 執行格式驗證，**Then** 驗證失敗，訊息寫出缺少的欄位是「負責人」，以及描述資訊區塊所在的行號。
3. **Given** Skill 的版本寫成 `1.2`，**When** 執行格式驗證，**Then** 驗證失敗，指出版本欄位和行號，並說明正確格式是「主版號.次版號.修訂號」。
4. **Given** Skill 同時有 3 個錯誤，**When** 執行格式驗證，**Then** 一次列出 3 個錯誤，不會只回報第一個。
5. **Given** Skill 宣告支援 `copilot`，**When** 執行格式驗證，**Then** 驗證失敗，指出這個 CLI 不在支援清單內，並列出可以用的值：claude、codex、gemini。
6. **Given** Skill 列出的腳本路徑指向自己資料夾以外的地方，或者檔案不存在，**When** 執行格式驗證，**Then** 驗證失敗，並指出是哪一個腳本。

---

### User Story 3 - 送審時用同一套規則自動把關 (Priority: P2)

作者在本機驗證時，和 Registry 在 PR 自動檢查時，用的是同一套格式規則。本機驗證通過的 Skill，送 PR 時不會因為格式規則不同而被擋下。

**Why this priority**: 這能避免「我這邊明明通過，CI 卻失敗」的情況。CI 閘門本身在 003 實作，F01 只負責提供唯一一份規則。

**Independent Test**: 拿同一組正確和錯誤的範例，分別在本機和 PR 自動檢查中跑驗證，比對兩邊的通過／失敗結果與錯誤清單是否完全一樣。

**Acceptance Scenarios**:

1. **Given** 同一份 Skill，**When** 分別在本機和 PR 自動檢查中驗證，**Then** 兩邊的結果和錯誤清單一致。
2. **Given** 格式規則有變更，**When** 變更合併後，**Then** 本機驗證和 PR 自動檢查都改用新規則，不需要分別維護。

---

### Edge Cases

- 檔案開頭沒有描述資訊區塊，或者區塊沒有正確結尾：要視為格式錯誤，並指出第 1 行。
- 描述資訊齊全，但指令內容是空白：驗證失敗。
- 檔案不是 UTF-8 編碼，或含有 BOM：UTF-8 有 BOM 時可以接受；其他編碼要判定失敗，並提示改用 UTF-8。
- 出現格式定義以外的欄位：顯示警告，但不算失敗，以保留擴充彈性。
- 名稱有大寫、空白、底線，或長度超過 64 個字元：驗證失敗。
- 版本帶有預發布標記，例如 `1.3.0-beta.1`：可以接受。
- 支援清單是空的，或有重複的值：空清單判定失敗；重複的值顯示警告，並自動去除重複。
- 指令內容含有明顯的機密樣式，例如 `Password=`：不在 F01 處理，交給 CI 閘門（F05）的機密掃描。
- 名稱和 Registry 裡已存在的 Skill 重複：F01 只檢查單一檔案，全域唯一性由 Registry（F03）檢查。

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: 系統 MUST 定義唯一一種 Skill 來源格式。內容包含兩部分：一個描述資訊區塊，以及給 AI 看的指令內容。
- **FR-002**: 描述資訊 MUST 包含以下必填項目：
  - 名稱：只能用小寫英數和連字號，長度 1 到 64 個字元。
  - 版本：遵循語意化版本。
  - 說明：1 到 200 個字元。
  - 負責人。
  - 支援的 AI CLI：至少一個，可用的值是 claude、codex、gemini。
- **FR-003**: 描述資訊 MAY 包含以下選填項目：
  - 各 AI CLI 的最低版本需求。
  - 附帶的腳本清單。
- **FR-004**: 負責人 MUST 是 GitHub 團隊（格式為 `@<組織>/<團隊>`），不接受個人帳號。團隊是否真的存在，由 Registry（F03）檢查。
- **FR-005**: 附帶的腳本 MUST 位於該 Skill 自己的資料夾內，而且檔案必須存在。格式驗證 MUST NOT 執行腳本。
- **FR-006**: 系統 MUST 提供格式驗證。結果分為「通過」和「失敗」，失敗時 MUST 一次列出所有錯誤。每個錯誤 MUST 包含：
  - 欄位名稱。
  - 行號。
  - 錯誤原因。
  - 修正建議或可用的值。
- **FR-007**: 格式以外的欄位、重複的支援值 MUST 以「警告」回報，警告不影響驗證結果。
- **FR-008**: 本機驗證與 PR 自動檢查 MUST 使用同一份格式規則，規則只在一個地方維護。
- **FR-009**: 作者 MUST 能在送出 PR 前，於本機自行驗證 Skill。此能力在 F01 就提供，不等 F04。
- **FR-010**: 系統 MUST 提供格式說明文件，以及至少一份完整範例，讓作者不用問人就能寫出正確的 Skill。
- **FR-011**: 驗證結果 MUST 同時提供人看的文字，以及機器可讀的格式，方便 CI 與後續工具使用。

### Key Entities

- **Skill**：可被安裝到 AI CLI 的一組指令。由描述資訊、指令內容、選用的附帶腳本組成，以名稱和版本識別。
- **描述資訊（Skill Metadata）**：名稱、版本、說明、負責人、支援的 CLI、最低版本需求、腳本清單。
- **格式規則（Format Rules）**：定義必填項目、選填項目、各欄位的限制，是本機驗證和 PR 檢查唯一的依據。
- **驗證結果（Validation Result）**：通過或失敗，以及錯誤清單和警告清單。每一筆都包含欄位、行號、原因、建議。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 三個種子 Skill（PR 自檢、Gherkin 轉測試、Log 去識別化）都用統一格式寫成，而且 100% 通過驗證。
- **SC-002**: 在 QA 準備的錯誤範例集中（至少涵蓋 Edge Cases 列出的每一類），100% 的錯誤都被找到，而且每筆都有欄位和行號。
- **SC-003**: 同一組範例在本機驗證和 PR 自動檢查中，結果的一致率是 100%。
- **SC-004**: 第一次寫 Skill 的作者只看格式說明和範例，就能在 15 分鐘內寫出一份通過驗證的 Skill（以 3 位試用者實測）。
- **SC-005**: 單一 Skill 的格式驗證，在一般開發機上 1 秒內就能完成並顯示結果。
- **SC-006**: 試行一個 Sprint 後，因格式問題被退回的 Skill PR 佔全部 Skill PR 的比例 ≤ 10%。

## Assumptions

- Registry 放在 GitHub，負責人會對應到 GitHub 上的 CODEOWNERS。（RFC-001 §9 決議）
- 第一批種子 Skill 是 PR 自檢、Gherkin 轉測試、Log 去識別化。（RFC-001 §9 決議）
- Codex 不支援 skills 目錄時，改寫進 `AGENTS.md`。這屬於轉換器（F02）的範圍，不影響來源格式。
- 名稱的全域唯一性、機密掃描、危險指令掃描不在 F01 範圍，分別由 F03、F05 負責。
- 格式轉換成各 CLI 專用格式不在 F01 範圍，由 F02 負責。
- 所有 Skill 來源檔都以 UTF-8 儲存，換行符號可以是 LF 或 CRLF。
- 不會出現「同時支援多種來源格式」的需求。舊的個人 Skill 由作者手動改寫成新格式。
