# Feature Specification: Skill Registry 與 CI 品質閘門

**Feature Branch**: `003-registry-ci-gate`

**Created**: 2026-12-04

**Status**: Clarified

**Input**: User description: "F03 Skill Registry + F05 CI 品質閘門。Skill 作者送 PR 後自動得到格式與資安檢查結果，不合格不能合併；合併並打上版本 tag 後，CI 自動產生三種 CLI 套件、計算 sha256、更新 index.json，作為 004 安裝器唯一的下載來源。"（2026-12-04 LINE 指示「往 003 開發」。來源：`docs/roadmap.md` F03、F05、US-03；`docs/rfc/RFC-001-skillhub.md` §4.1、§5、§9）

## Clarifications

### Session 2026-12-04

- Q: 套件和 index.json 要放在哪裡？ → A: 放在 Registry repo 的 GitHub Release。每個「Skill 名稱 + 版本」一個 Release，放三種 CLI 的套件；index.json 放在一個固定位置的 Release，每次發佈後更新。不另外架套件伺服器。（RFC-001 §9 第 1 點「Registry 用 GitHub」；PM 採建議方案）
- Q: 危險指令掃描要直接擋，還是可以例外？ → A: 預設擋下。確實需要的指令，作者在 Skill 內的例外清單逐筆登記「哪個檔案、哪個指令、為什麼」，例外清單的變更要經安全負責人（CODEOWNERS 指定）核准才能合併。例外清單外出現的危險指令一律失敗。（RFC-001 §5「需白名單」）
- Q: 套件授權檢查的範圍？ → A: 只檢查 Skill 附帶腳本中宣告的 NuGet / npm 相依套件：套件必須真的存在，授權必須在核准清單內。傳染性授權（例如 GPL、AGPL）或查不到授權一律失敗。Skill 沒有宣告相依套件時，這項檢查直接通過。（constitution 第 IV 條）

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 送 PR 自動檢查，不合格不能合併 (Priority: P1)

Skill 作者新增或修改 Skill 後送出 PR。幾分鐘內，PR 上就會出現格式、機密、危險指令、套件授權的檢查結果。任何一項沒過，PR 就不能合併，而且結果會指出是哪個檔案、哪一行、什麼問題。

**Why this priority**: 這是 F05 的核心，也是 constitution 資安紅線「CI MUST 含 gitleaks 與危險指令掃描」的落實。沒有這道閘門，壞掉或危險的 Skill 會直接被所有人安裝。

**Independent Test**: 準備一組 PR 樣本（全部合格、缺少負責人、含假密碼、含未登記的危險指令、含傳染性授權套件），在 Registry repo 上逐一送出，確認合格的可以合併、其他每一個都被擋下，且結果指出檔案與行號。

**Acceptance Scenarios**:

1. **Given** PR 新增的 Skill 沒有負責人欄位，**When** CI 執行格式檢查，**Then** 檢查失敗，結果指出缺少的欄位與行號（與本機 `001` 驗證結果相同），PR 不可合併。
2. **Given** PR 中的附帶腳本含有連線字串 `Password=`（假值），**When** CI 執行機密掃描，**Then** 檢查失敗，指出檔案與行號，結果中不顯示機密原文，PR 不可合併。
3. **Given** PR 中的附帶腳本含有 `Remove-Item -Recurse`，且沒有登記在該 Skill 的例外清單，**When** CI 執行危險指令掃描，**Then** 檢查失敗，指出檔案、行號、命中的指令，並說明可以用例外清單申請。
4. **Given** 同一個危險指令已登記在例外清單（含理由），且例外清單已由安全負責人核准，**When** CI 執行危險指令掃描，**Then** 該筆通過，結果中列出「已核准例外」。
5. **Given** PR 中的附帶腳本宣告了一個授權為 GPL 的 npm 套件，**When** CI 執行授權檢查，**Then** 檢查失敗，指出套件名稱、版本與授權。
6. **Given** PR 全部檢查通過，**When** 尚未取得 CODEOWNERS 核准，**Then** PR 仍不可合併。

---

### User Story 2 - 合併並打 tag 後自動發佈 (Priority: P1)

PR 合併到 main 後，作者（或管理者）打上 `<Skill 名稱>@<版本>` 的 tag。CI 自動把這個 Skill 轉成三種 CLI 的套件，計算每份套件的 sha256，發佈出去，並更新 index.json。使用者不用等人手動處理，就能在 index.json 看到新版本。

**Why this priority**: 這是 F03 的核心。004 安裝器只讀 index.json、只信任其中的 sha256；沒有這條自動發佈線，安裝器就沒有可下載的來源。

**Independent Test**: 在 Registry repo 對一個合格 Skill 打 tag，確認發佈出現該版本的套件、index.json 新增該版本，且重新下載套件計算出的 sha256 與 index.json 記錄的一致。

**Acceptance Scenarios**:

1. **Given** `pr-check` 1.3.0 已合併到 main，**When** 打上 tag `pr-check@1.3.0`，**Then** CI 產生 Skill 宣告支援的每一種 CLI 套件、計算各自的 sha256、發佈，並在 index.json 新增 `pr-check` 1.3.0，記錄各 CLI 套件的下載位置與 sha256。
2. **Given** tag 是 `pr-check@1.3.0`，但 main 上 `pr-check` 的 Skill 檔寫的版本是 1.2.9，**When** CI 開始發佈，**Then** 發佈失敗，指出 tag 與 Skill 版本不一致，index.json 不變。
3. **Given** `pr-check` 1.3.0 已經發佈過，**When** 再次打上相同版本的 tag（或重新觸發發佈），**Then** 發佈失敗，指出已發佈的版本不可覆蓋，既有套件與 index.json 都不變。
4. **Given** 發佈途中任一步驟失敗（例如轉換失敗、上傳失敗），**When** 發佈結束，**Then** index.json 維持發佈前原狀，不會出現指向不存在或不完整套件的版本；已上傳的部分檔案會被移除或不被 index.json 引用。
5. **Given** tag 指向的 commit 不在 main 上，**When** CI 開始發佈，**Then** 發佈失敗，指出只能發佈 main 上已審查的內容。

---

### User Story 3 - index.json 是安裝器可信賴的唯一來源 (Priority: P2)

004 安裝器與 006 網頁只要讀一份 index.json，就能知道 Registry 有哪些 Skill、每個 Skill 有哪些版本、每個版本支援哪些 CLI、去哪裡下載、sha256 是多少，以及這個 Skill 是否已經很久沒人維護或已被下架。

**Why this priority**: index.json 的內容與一致性決定 004 能不能做「最新相容版本」與完整性驗證。比 US1、US2 晚一步，因為它需要先有發佈流程才有資料。

**Independent Test**: 發佈 3 個種子 Skill（其中一個發兩個版本）後，讀取 index.json，確認每個版本、每個 CLI 的下載位置都存在、sha256 正確、排序固定；再以機器方式驗證 index.json 符合 `contracts/` 定義的結構。

**Acceptance Scenarios**:

1. **Given** Registry 中 `pr-check` 有 1.2.0、1.3.0 兩個版本，**When** 讀取 index.json，**Then** 兩個版本都在，依語意化版本排序，每個版本列出支援的 CLI、各 CLI 套件的下載位置與 sha256、負責人、說明、最低版本需求、發佈時間。
2. **Given** 一個 Skill 最新版本的發佈時間距今超過 180 天，**When** index.json 重新產生，**Then** 該 Skill 標示為「久未更新（stale）」，並保留所有版本可供安裝。
3. **Given** Registry 管理者把 `pr-check` 1.3.0 標記為下架並寫明原因，**When** index.json 更新，**Then** 1.3.0 仍保留在 index.json 但標示為「已下架」與原因，套件本身不刪除，讓 004 可以拒絕新安裝並提示已安裝者。
4. **Given** index.json 在發佈後被重新產生兩次而 Registry 內容沒有改變，**When** 比較兩份 index.json，**Then** 內容完全相同（除了 Skill 的 stale 狀態隨日期改變以外）。

---

### User Story 4 - SkillHub 本身的程式碼也受同一套 CI 把關 (Priority: P2)

Developer 送出 SkillHub 程式碼（CLI、驗證器、轉換器、網頁）的 PR 時，CI 會在 Windows 與 Linux 兩種環境建置與執行全部測試，加上機密掃描。之前因為本機權限而略過的測試，在 CI 上要實際跑過。

**Why this priority**: constitution 規定「合併至 main MUST 通過 CI」；001、002、006 都有「Linux 部分在 003 CI 補測」的待辦（006 的 5 項符號連結測試略過）。

**Independent Test**: 送出一個只改註解的 PR，確認兩種環境都建置並跑完全部測試、略過數為 0；再送一個故意讓測試失敗的 PR，確認不可合併。

**Acceptance Scenarios**:

1. **Given** 一個 SkillHub 程式碼 PR，**When** CI 執行，**Then** Windows 與 Linux 都完成建置、單元測試、整合測試、前端測試，結果顯示每個環境的通過、失敗、略過數。
2. **Given** 任一環境有測試失敗或建置失敗，**When** CI 結束，**Then** PR 不可合併。
3. **Given** 001、002、006 的 qa-report 標示「Linux 未測」或「略過」的測試，**When** CI 在 Linux 執行，**Then** 這些測試實際執行，略過數為 0。

---

### Edge Cases

- 同一個 PR 同時改了兩個 Skill：每個 Skill 各自檢查、各自列出結果；任一個失敗，整個 PR 不可合併。
- PR 新增的 Skill 名稱與 Registry 中另一個資料夾的 Skill 名稱相同：檢查失敗，列出兩個資料夾路徑。Registry 內 Skill 名稱 MUST 全域唯一（承接 006 的「名稱重複」警告與 002 批次轉換的同名問題）。
- PR 修改了已發佈 Skill，但沒有提高版本：格式檢查通過，但結果顯示提醒「合併後要發佈須先提高版本」；不擋合併（文件修正可以不發佈）。
- 新版本比已發佈的最高版本還低（例如已有 1.3.0，又發佈 1.2.5）：允許，用於維護舊的 major／minor 線；index.json 依語意化版本排序，不依發佈時間。
- 預發布版本（例如 `1.4.0-beta.1`）：可以發佈，index.json 標示為預發布；是否預設安裝由 004 決定。
- 機密掃描命中測試用的假值：依 constitution，範例一律用假值；但掃描無法分辨真假，所以同樣擋下。確定是假值時，以掃描工具的忽略清單登記，忽略清單的變更同樣需要安全負責人核准。
- 例外清單登記的指令在檔案中已經不存在：結果顯示提醒「例外清單有過期項目」，不擋合併。
- 例外清單本身格式錯誤：檢查失敗，視同沒有例外清單。
- 危險指令出現在 Skill 的指令內容（給 AI 看的文字）而不是附帶腳本：同樣掃描、同樣擋下，因為 AI 可能照著執行。
- 附帶腳本是二進位檔：無法掃描內容，檢查失敗，說明 Registry 不接受二進位腳本。
- 發佈時 002 轉換器回報警告（例如 Gemini 腳本限制）：照常發佈，警告寫進發佈紀錄。
- 兩個 tag 幾乎同時被推送（不同 Skill）：兩次發佈都要成功反映在 index.json，後完成的不可蓋掉先完成的結果。
- 外部服務（套件授權查詢、GitHub 發佈）暫時無法連線：檢查或發佈失敗並明確寫出是外部服務問題，可以重新執行；不可在查不到的情況下判定通過。

## Requirements *(mandatory)*

### Functional Requirements

**PR 品質閘門（F05）**

- **FR-001**: Registry repo 的 main 分支 MUST 受保護：只能經 PR 合併，PR MUST 同時通過本功能定義的所有必要檢查，且取得 CODEOWNERS 核准。直接推送到 main MUST 被拒絕。
- **FR-002**: 格式檢查 MUST 使用 001 的同一個驗證功能（CI 呼叫模式），檢查 PR 中所有新增或修改的 Skill，結果與本機驗證一致。
- **FR-003**: 機密掃描 MUST 涵蓋 PR 中所有變更檔案（含 Skill 指令內容、附帶腳本、測試資料）。命中時 MUST 失敗，指出檔案與行號，MUST NOT 在任何結果或紀錄中顯示機密原文。
- **FR-004**: 危險指令掃描 MUST 檢查 Skill 指令內容與附帶腳本。危險指令清單至少包含：下載或連線外部網路的指令（例如 `Invoke-WebRequest`、`curl`、`wget`）、遞迴或強制刪除（例如 `rm -rf`、`Remove-Item -Recurse`）、執行遠端或動態程式碼（例如 `Invoke-Expression`、`iex`、管線接 shell 執行）。實際清單由 Developer 寫入 `contracts/`，清單變更需要安全負責人核准。
- **FR-005**: 每個 Skill MAY 有一份危險指令例外清單，每筆 MUST 寫明檔案、指令、理由。例外清單的新增與修改 MUST 經安全負責人核准。只有完全符合例外清單的命中才算通過，結果 MUST 列出所有被採用的例外。
- **FR-006**: 授權檢查 MUST 檢查附帶腳本宣告的 NuGet / npm 相依套件：套件與版本 MUST 真實存在，授權 MUST 在核准清單內。傳染性授權或查不到授權 MUST 失敗。核准授權清單由 Developer 寫入 `contracts/`，至少包含 MIT、Apache-2.0、BSD-2-Clause、BSD-3-Clause。
- **FR-007**: Registry 內 Skill 名稱 MUST 全域唯一。PR 造成名稱重複時 MUST 失敗並列出衝突的資料夾。
- **FR-008**: Registry MUST NOT 接受二進位附帶腳本。
- **FR-009**: 每次檢查的結果 MUST 在 PR 上以人看的摘要呈現（每個 Skill、每項檢查的通過或失敗、檔案、行號、原因），同時保留機器可讀的完整結果供下載。
- **FR-010**: 任一必要檢查無法完成（工具錯誤、外部服務無法連線）MUST 判定為失敗，不可預設通過。

**發佈與 Registry（F03）**

- **FR-011**: 發佈 MUST 只由 `<Skill 名稱>@<版本>` 格式的 tag 觸發，且 tag 指向的 commit MUST 在 main 上。tag 的名稱與版本 MUST 與該 Skill 檔中的名稱與版本完全一致。
- **FR-012**: 發佈 MUST 先重新執行 FR-002～FR-008 的全部檢查，任一失敗就停止發佈。
- **FR-013**: 發佈 MUST 使用 002 轉換器產生 Skill 宣告支援的每一種 CLI 套件，每種 CLI 一份套件，計算每份套件的 sha256。同一份 Skill 內容在不同時間發佈，套件與 sha256 MUST 完全相同。
- **FR-014**: 已發佈的「Skill 名稱 + 版本」MUST 不可覆蓋或刪除。重複發佈同一版本 MUST 失敗，既有套件與 index.json 不變。
- **FR-015**: 發佈 MUST 是全有或全無：只有在所有套件都成功上傳且 sha256 已驗證後，才更新 index.json。任何一步失敗時，index.json MUST 維持發佈前原狀，且 MUST NOT 引用不完整的套件。
- **FR-016**: index.json MUST 包含每個 Skill 的名稱、說明、負責人、stale 狀態，以及每個版本的版本號、是否預發布、是否下架與原因、支援的 CLI、最低版本需求、各 CLI 套件的下載位置與 sha256、發佈時間（ISO 8601，含時區）。詳細結構由 Developer 寫入 `contracts/`，並提供可供機器驗證的結構定義。
- **FR-017**: index.json 的內容 MUST 是確定的：Skill 依名稱排序、版本依語意化版本排序；同樣的 Registry 內容與同一天產生的 index.json MUST 完全相同。
- **FR-018**: 最新版本發佈超過 180 天的 Skill MUST 在 index.json 標示為 stale。stale 狀態至少每天重新計算一次。
- **FR-019**: Registry 管理者 MUST 能把某個已發佈版本標示為下架並寫明原因，這個動作同樣經 PR 與 CODEOWNERS 核准；下架不刪除套件，只在 index.json 標示。
- **FR-020**: 多個發佈同時進行時，index.json 的更新 MUST 依序進行，不可互相覆蓋。
- **FR-021**: 每次發佈 MUST 留下紀錄：觸發的 tag、commit、執行者、各套件 sha256、轉換警告、結果。紀錄 MUST NOT 包含機密。

**SkillHub 程式碼 CI**

- **FR-022**: SkillHub 程式碼的 PR MUST 在 Windows 與 Linux 兩種環境建置並執行全部自動化測試（單元、整合、前端），加上機密掃描；任一失敗 MUST 不可合併。
- **FR-023**: 因本機權限略過的測試（例如符號連結測試）在 CI 上 MUST 實際執行，略過數 MUST 為 0；確實無法在 CI 執行的測試 MUST 在 qa-report 列出原因。

**文件**

- **FR-024**: MUST 提供 Skill 作者發佈指南：如何送 PR、每項檢查的意義與修正方式、如何申請危險指令例外、如何打 tag 發佈、如何申請下架。

### Key Entities

- **Registry**：存放所有 Skill 來源、發佈套件與 index.json 的 GitHub repo，main 分支受保護。
- **發佈版本（Release）**：一個「Skill 名稱 + 版本」，包含每種支援 CLI 一份套件與各自的 sha256，發佈後不可變更。
- **套件（Package）**：某個 Skill 版本針對某一種 CLI 的 002 轉換輸出，打包為單一可下載檔案。
- **索引（index.json）**：Registry 所有 Skill、版本、套件位置、sha256、stale 與下架狀態的唯一清單，供 004 與 006 讀取。
- **例外清單（Exception List）**：某個 Skill 被核准使用的危險指令，每筆含檔案、指令、理由。
- **檢查結果（Gate Report）**：一次 PR 檢查中，每個 Skill、每項檢查的結果與問題位置。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: QA 準備的 PR 樣本集（合格 1 份、格式錯誤、機密、未登記危險指令、已核准例外、傳染性授權、名稱重複、二進位腳本各至少 1 份）在 Registry 上送出後，判定結果 100% 符合預期，不合格的 100% 無法合併。
- **SC-002**: 一般大小的 PR（10 個 Skill 以內）從送出到 PR 上出現完整檢查結果，在 10 分鐘內完成。
- **SC-003**: 3 個種子 Skill 打 tag 後，100% 自動發佈成功，從 tag 推送到 index.json 可讀到新版本在 15 分鐘內完成。
- **SC-004**: 對 index.json 中每一份套件重新下載並計算 sha256，100% 與 index.json 記錄一致；同一 Skill 版本在兩次獨立發佈演練中產生的 sha256 100% 相同。
- **SC-005**: 版本不一致、重複發佈、tag 不在 main、發佈中途失敗這 4 種情境，100% 發佈失敗，且 index.json 與既有套件 100% 不變。
- **SC-006**: SkillHub 程式碼 CI 在 Windows 與 Linux 都執行全部測試，Linux 上原本略過的符號連結測試略過數為 0。
- **SC-007**（試用期指標，不阻擋 Go）: 試用期間 Skill 作者第一次送出的 PR，有 80% 以上能只看 PR 上的檢查結果就自行修正，不需要找人詢問。

## Assumptions

- Registry 與 SkillHub 程式碼目前在同一個 GitHub repo（`skills/` 與 `src/` 並存，RFC-001 §4.2）；若日後拆成兩個 repo，本規格的檢查與發佈行為不變。
- CI 使用 GitHub Actions（RFC-001 §9）。現有 `CODEOWNERS` 是 GitLab 語法，需改為 GitHub 語法並新增安全負責人；實際帳號由使用者提供，規格中以角色表示。
- 機密掃描使用 gitleaks（constitution 資安紅線）；其他工具與套件授權查詢來源由 Developer 在 `research.md` 確認。
- **相依**：US1 只依賴 001（已完成）。US2、US3 依賴 002 轉換器實作完成；002 目前 DoR NOT READY，所以 003 的發佈部分要排在 002 之後實作，PR 閘門（US1）與程式碼 CI（US4）可以先做。
- 本功能不包含安裝、更新、移除、lock 檔與安裝端 sha256 驗證（004），也不包含數位簽章（F12）、使用統計（F11）、中央稽核紀錄（Phase 2）。
- 006 網頁讀取 index.json 顯示版本歷史，另寫 spec，不在本功能範圍。
- 種子 Skill 的內容屬於 005；003 只用它們作為發佈演練樣本。
