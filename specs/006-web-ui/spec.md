# Feature Specification: SkillHub 網頁畫面（Skill 目錄與線上驗證）

**Feature Branch**: `006-web-ui`

**Created**: 2026-12-03

**Status**: Clarified

**Input**: User description: "無法看到前端畫面，使用 react 前端可以看到畫面"（2026-12-03 LINE 指示。把 roadmap 的 F10「Web 目錄頁」從 Phase 2 提前，並先做不依賴 Registry（003）的版本）

## Clarifications

### Session 2026-12-03

- Q: 要先做什麼樣的畫面？ → A: 先做本機就能開的網頁，包含三頁：Skill 目錄、Skill 詳細、線上驗證。版本歷史、安裝數和安裝按鈕，要等 Registry（003）和安裝器（004）完成後再加。（PM 依使用者「要看到畫面」的目標決定範圍）
- Q: 前端技術？ → A: 使用者指定 React。這是技術限制，細節由 Developer 寫在 plan.md。
- Q: 誰可以使用？要不要登入？ → A: 第一版只在本機開（只聽 localhost），不需要登入。之後要放到內部伺服器時，再另外寫一份 spec 處理權限。
- Q: 驗證規則要另外寫一份嗎？ → A: 不要。畫面上的驗證結果 MUST 和 F01 的 `skillhub validate` 完全一致，兩邊共用同一份格式規則。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 瀏覽 Skill 目錄 (Priority: P1)

團隊成員打開瀏覽器，就能看到目前有哪些 Skill。每個 Skill 都會顯示名稱、版本、說明、負責人、支援的 AI CLI，以及格式驗證是否通過。成員不用打指令，也不用去翻資料夾。

**Why this priority**: 這就是使用者要的「看得到畫面」，也是其他頁面的入口。

**Independent Test**: 讓目錄指向含 3 份種子樣本和 1 份錯誤範例的資料夾，打開首頁後，確認 4 筆都有列出、欄位都正確，而且錯誤的那筆有標示「驗證失敗」。

**Acceptance Scenarios**:

1. **Given** Skill 資料夾裡有 3 份格式正確的 Skill，**When** 使用者打開首頁，**Then** 畫面列出 3 筆 Skill，每筆顯示名稱、版本、說明、負責人、支援的 CLI，以及「通過」標示。
2. **Given** 其中一份 Skill 格式錯誤，**When** 使用者打開首頁，**Then** 那筆顯示「失敗」標示和錯誤數量，其他筆照常顯示。
3. **Given** 使用者在搜尋框輸入「gherkin」，**When** 輸入完成，**Then** 只剩名稱或說明含有「gherkin」的 Skill，不分大小寫。
4. **Given** 使用者篩選「支援 Gemini」，**When** 套用篩選，**Then** 只剩支援清單含 gemini 的 Skill。
5. **Given** Skill 資料夾是空的，**When** 打開首頁，**Then** 顯示「目前沒有 Skill」的說明，以及格式說明文件的連結，不會出現空白頁或錯誤頁。

---

### User Story 2 - 查看單一 Skill 的詳細內容 (Priority: P1)

使用者在目錄點一個 Skill，就能看到它的完整描述資訊、指令內容，以及附帶腳本的清單。如果格式驗證失敗，還會看到每一筆錯誤和警告。

**Why this priority**: 光看目錄還不夠判斷要不要用這個 Skill。作者也需要在畫面上看到錯在哪裡。

**Independent Test**: 分別點一份正確的 Skill 和一份錯誤的 Skill，確認詳細頁的資訊，以及錯誤清單上的錯誤碼、欄位、行號、原因、建議，都和 `skillhub validate` 的輸出一致。

**Acceptance Scenarios**:

1. **Given** 使用者在目錄點了「pr-check」，**When** 進入詳細頁，**Then** 顯示：
   - 全部的描述資訊，包含最低版本需求和腳本清單
   - 指令內容，以排版後的 Markdown 呈現
2. **Given** 一份 Skill 驗證失敗，**When** 進入它的詳細頁，**Then** 以表格列出每筆錯誤的錯誤碼、欄位、行號、原因、建議；警告另外列一區。
3. **Given** 詳細頁有附帶腳本，**When** 顯示腳本清單，**Then** 只顯示檔名和路徑，不顯示腳本內容，也不提供執行的按鈕。
4. **Given** 使用者直接輸入一個不存在的 Skill 網址，**When** 頁面載入，**Then** 顯示「找不到這個 Skill」，並提供回到目錄的連結。

---

### User Story 3 - 線上驗證一份 SKILL.md (Priority: P2)

作者把 SKILL.md 的內容貼到網頁上，或是上傳檔案，馬上就能看到驗證結果，不用打指令。

**Why this priority**: 這能降低第一次寫 Skill 的門檻，對應 SC-004「15 分鐘寫出一份通過的 Skill」。但作者已經有 F01 的命令列可以用，所以排在 P2。

**Independent Test**: 拿 F01 的錯誤範例集，逐一貼到網頁上驗證，比對結果和 `skillhub validate --ci` 的錯誤碼、欄位、行號，一致率要達到 100%。

**Acceptance Scenarios**:

1. **Given** 使用者貼上一份正確的 SKILL.md，**When** 按下「驗證」，**Then** 顯示「通過」，並列出讀到的名稱、版本、負責人、支援的 CLI。
2. **Given** 使用者貼上缺少負責人、版本也寫錯的內容，**When** 按下「驗證」，**Then** 一次列出 2 筆錯誤，每筆都有錯誤碼、欄位、行號、原因、建議。
3. **Given** 使用者上傳一個 `.md` 檔，**When** 上傳完成，**Then** 自動驗證並顯示結果。
4. **Given** 貼上的內容超過 1 MB，或是上傳的檔案不是文字檔，**When** 按下「驗證」，**Then** 拒絕處理並說明原因，不會讓頁面當掉。
5. **Given** 貼上的 SKILL.md 列出了附帶腳本，**When** 驗證，**Then** 因為網頁上沒有 Skill 資料夾，腳本存在與否的檢查要以警告呈現，並說明「線上驗證無法確認腳本檔案」，不判定為失敗。

---

### Edge Cases

- Skill 資料夾裡有子資料夾，但子資料夾沒有 SKILL.md：略過，不列入目錄。
- 同一個名稱出現在兩個資料夾：兩筆都列出，並在兩筆上標示「名稱重複」的警告。名稱是否全域唯一，正式的判斷由 Registry（003）負責。
- SKILL.md 的內容在網頁開著的時候被修改：重新整理頁面後，要顯示最新內容和最新的驗證結果。
- 指令內容含有 HTML 或 `<script>`：只能當作文字顯示或安全排版，MUST NOT 在瀏覽器裡執行。
- 指令內容很長，例如超過 2000 行：詳細頁仍然能捲動閱讀，不會卡住。
- 後端服務沒有啟動，或連線中斷：前端顯示「無法連線到 SkillHub 服務」，並提示怎麼啟動，不會只看到空白頁。
- 用手機或較窄的螢幕開：版面可以閱讀，不要求完整的手機版設計。

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: 系統 MUST 提供一個在瀏覽器中開啟的網頁介面。介面有三頁：Skill 目錄、Skill 詳細、線上驗證。
- **FR-002**: 目錄 MUST 列出指定 Skill 資料夾中的所有 Skill。每筆顯示名稱、版本、說明、負責人、支援的 CLI，以及驗證狀態（通過或失敗，失敗時附錯誤數量）。
- **FR-003**: 目錄 MUST 支援用關鍵字搜尋名稱和說明（不分大小寫），也 MUST 支援依「支援的 CLI」和「驗證狀態」篩選。
- **FR-004**: 詳細頁 MUST 顯示完整的描述資訊、以 Markdown 排版的指令內容、腳本清單（只列名稱和路徑），以及驗證錯誤和警告的清單（錯誤碼、欄位、行號、原因、建議）。
- **FR-005**: 線上驗證 MUST 接受兩種輸入：貼上的文字，或上傳的單一 `.md` 檔。大小上限是 1 MB。
- **FR-006**: 畫面上所有的驗證結果 MUST 和 F01 `skillhub validate` 對同一份內容的結果一致，兩邊共用同一份格式規則，不能另外實作一套規則。
- **FR-007**: 線上驗證因為沒有 Skill 資料夾，不能確認腳本檔案是否存在。這類檢查 MUST 改用警告呈現，並說明原因。其他規則照常判定。
- **FR-008**: 系統 MUST NOT 執行 Skill 附帶的腳本，MUST NOT 在畫面上顯示腳本內容，也 MUST NOT 在瀏覽器中執行指令內容裡的 HTML 或程式碼。
- **FR-009**: 系統 MUST 只能透過本機存取，也就是只聽 localhost，第一版不提供登入。
- **FR-010**: Skill 資料夾的位置 MUST 可以在啟動時指定，預設是 repo 根目錄的 `skills/`。
- **FR-011**: 後端無法連線、找不到 Skill、輸入不合法時，畫面 MUST 顯示可以理解的訊息和下一步建議，不能出現空白頁或未處理的錯誤。
- **FR-012**: 使用者 MUST 能用一個指令啟動整個網頁介面，啟動後終端機會顯示要打開的網址。

### Key Entities

- **Skill 摘要（Skill Summary）**：目錄頁顯示的一筆資料，包含名稱、版本、說明、負責人、支援的 CLI、驗證狀態、錯誤數。
- **Skill 詳細（Skill Detail）**：完整的描述資訊、指令內容、腳本清單、驗證結果。
- **驗證結果（Validation Result）**：沿用 F01 的定義，包含通過或失敗、錯誤清單、警告清單。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 使用者從執行啟動指令到在瀏覽器看到 Skill 目錄，不超過 1 分鐘（不含第一次安裝相依套件）。
- **SC-002**: Skill 資料夾裡有 50 份 Skill 時，目錄頁在 2 秒內顯示完成，搜尋和篩選在 0.5 秒內反應。
- **SC-003**: 拿 F01 的錯誤範例集做線上驗證，結果和 `skillhub validate` 的錯誤碼、欄位、行號 100% 一致。
- **SC-004**: 3 位沒用過的成員不看說明，就能在 2 分鐘內從目錄找到指定的 Skill，並說出它支援哪些 CLI。
- **SC-005**: 用含有 `<script>` 的 Skill 測試，瀏覽器中執行的惡意程式碼是 0 次。

## Assumptions

- 前端採用 React，這是使用者指定的技術限制。後端服務、建置方式、元件庫，由 Developer 在 plan.md 決定，並優先沿用 F01 既有的 .NET 8 專案和驗證程式。
- 第一版只在本機使用，不部署到伺服器，所以不處理登入、權限和 HTTPS 憑證。
- 目前 repo 還沒有正式的 `skills/` 資料夾（正式種子 Skill 屬於 005）。示範和驗收時，啟動參數可以指向 F01 的種子樣本、錯誤範例或 `examples/`。
- 版本歷史、安裝數、安裝和更新按鈕不在本功能範圍，等 Registry（003）和安裝器（004）完成後，另外寫 spec。
- 介面語言是繁體中文；錯誤碼和欄位名稱維持 F01 的原樣。
- 支援目前主流的桌面瀏覽器（Chrome、Edge 最新版）。
