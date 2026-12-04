# Feature Specification: Skill Registry 與 CI 品質閘門

**Feature Branch**: `003-registry-ci-gate`

**Created**: 2026-12-04

**Status**: Clarified（QA checklist 第 1 輪修訂）

**Input**: User description: "F03 Skill Registry + F05 CI 品質閘門。Skill 作者送 PR 後自動得到格式與資安檢查結果，不合格不能合併；合併並打上版本 tag 後，CI 自動產生三種 CLI 套件、計算 sha256、更新 index.json，作為 004 安裝器唯一的下載來源。"（2026-12-04 LINE 指示「往 003 開發」。來源：`docs/roadmap.md` F03、F05、US-03；`docs/rfc/RFC-001-skillhub.md` §4.1、§5、§9）

## Clarifications

### Session 2026-12-04

- Q: 套件和 index.json 要放在哪裡？ → A: 放在 Registry repo 的 GitHub Release。每個「Skill 名稱 + 版本」一個 Release，放三種 CLI 的套件；index.json 放在一個固定位置的 Release，每次發佈後更新。不另外架套件伺服器。（RFC-001 §9 第 1 點「Registry 用 GitHub」；PM 採建議方案）
- Q: 危險指令掃描要直接擋，還是可以例外？ → A: 預設擋下。確實需要的指令，作者在 Skill 內的例外清單逐筆登記「哪個檔案、哪個指令、為什麼」，例外清單的變更要經安全負責人（CODEOWNERS 指定）核准才能合併。例外清單外出現的危險指令一律失敗。（RFC-001 §5「需白名單」）
- Q: 套件授權檢查的範圍？ → A: 只檢查 Skill 附帶腳本中宣告的 NuGet / npm 相依套件：套件必須真的存在，授權必須在核准清單內。傳染性授權（例如 GPL、AGPL）或查不到授權一律失敗。Skill 沒有宣告相依套件時，這項檢查直接通過。（constitution 第 IV 條）
- QA checklist 第 1 輪（`checklists/quality.md` @ `42ad9a5`，High 6、Medium 9、Low 2）已於 2026-12-04 修訂：
  - CHK002 補上負責人團隊存在性檢查（FR-007a），採「比對 repo 內核准團隊清單」，不依賴組織 API 權限。
  - CHK003 程式碼 CI 補上驗收測試與覆蓋率門檻（FR-022）。
  - CHK004 掃描範圍擴大為 Skill 資料夾內所有檔案，並定義二進位與非 UTF-8 檔（FR-004、FR-006、FR-008）。
  - CHK009 例外清單改為逐行精確比對，並列出必須由安全負責人保護的檔案（FR-005、FR-005a）。
  - CHK014 定義「已發佈」以正式公開並寫入 index.json 為準，未完成的草稿可以重試（FR-014、FR-015）。
  - CHK018 驗收分成「本機可驗證」與「GitHub 實機」兩層，並分 Phase A／B 交付（Success Criteria、Assumptions）。
  - Medium／Low：index.json 初始狀態與欄位來源、stale 計算基準、非 Skill tag、`+build` 版本、套件可重現、index.json 寫入序列化、下架規則、錯誤碼區段、授權檢查範圍，一併定案。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 送 PR 自動檢查，不合格不能合併 (Priority: P1)

Skill 作者新增或修改 Skill 後送出 PR。幾分鐘內，PR 上就會出現格式、機密、危險指令、套件授權的檢查結果。任何一項沒過，PR 就不能合併，而且結果會指出是哪個檔案、哪一行、什麼問題。

**Why this priority**: 這是 F05 的核心，也是 constitution 資安紅線「CI MUST 含 gitleaks 與危險指令掃描」的落實。沒有這道閘門，壞掉或危險的 Skill 會直接被所有人安裝。

**Independent Test**: 準備一組 PR 樣本（全部合格、缺少負責人、含假密碼、含未登記的危險指令、含傳染性授權套件），在 Registry repo 上逐一送出，確認合格的可以合併、其他每一個都被擋下，且結果指出檔案與行號。

**Acceptance Scenarios**:

1. **Given** PR 新增的 Skill 沒有負責人欄位，**When** CI 執行格式檢查，**Then** 檢查失敗，結果指出缺少的欄位與行號（與本機 `001` 驗證結果相同），PR 不可合併。
2. **Given** PR 中的附帶腳本含有連線字串 `Password=`（假值），**When** CI 執行機密掃描，**Then** 檢查失敗，指出檔案與行號，結果中不顯示機密原文，PR 不可合併。
3. **Given** PR 中的附帶腳本含有 `Remove-Item -Recurse`，且沒有登記在該 Skill 的例外清單，**When** CI 執行危險指令掃描，**Then** 檢查失敗，指出檔案、行號、命中的指令，並說明可以用例外清單申請。
4. **Given** 同一行危險指令已逐筆登記在例外清單（含檔案、完整指令內容、理由），**When** CI 執行危險指令掃描，**Then** 該筆檢查通過，結果中顯眼標示「使用例外，須安全負責人核准」；若本次 PR 有修改例外清單，PR 仍要等安全負責人核准後才能合併。
5. **Given** 同一個檔案除了已登記的那一行，又多了一行未登記的危險指令，**When** CI 執行危險指令掃描，**Then** 檢查失敗，指出未登記的那一行。
6. **Given** Skill 資料夾內有一個沒有在 Skill 檔中宣告的腳本，內含危險指令，**When** CI 執行掃描，**Then** 同樣被掃到並失敗。
7. **Given** Skill 的負責人寫成一個不在核准團隊清單內的團隊，**When** CI 執行檢查，**Then** 檢查失敗，指出負責人欄位與行號。
8. **Given** PR 中的附帶腳本宣告了一個授權為 GPL 的 npm 套件，**When** CI 執行授權檢查，**Then** 檢查失敗，指出套件名稱、版本與授權。
9. **Given** PR 全部檢查通過，**When** 尚未取得 CODEOWNERS 核准，**Then** PR 仍不可合併。

---

### User Story 2 - 合併並打 tag 後自動發佈 (Priority: P1)

PR 合併到 main 後，作者（或管理者）打上 `<Skill 名稱>@<版本>` 的 tag。CI 自動把這個 Skill 轉成三種 CLI 的套件，計算每份套件的 sha256，發佈出去，並更新 index.json。使用者不用等人手動處理，就能在 index.json 看到新版本。

**Why this priority**: 這是 F03 的核心。004 安裝器只讀 index.json、只信任其中的 sha256；沒有這條自動發佈線，安裝器就沒有可下載的來源。

**Independent Test**: 在 Registry repo 對一個合格 Skill 打 tag，確認發佈出現該版本的套件、index.json 新增該版本，且重新下載套件計算出的 sha256 與 index.json 記錄的一致。

**Acceptance Scenarios**:

1. **Given** `pr-check` 1.3.0 已合併到 main，**When** 打上 tag `pr-check@1.3.0`，**Then** CI 產生 Skill 宣告支援的每一種 CLI 套件、計算各自的 sha256、發佈，並在 index.json 新增 `pr-check` 1.3.0，記錄各 CLI 套件的下載位置與 sha256。
2. **Given** tag 是 `pr-check@1.3.0`，但 main 上 `pr-check` 的 Skill 檔寫的版本是 1.2.9，**When** CI 開始發佈，**Then** 發佈失敗，指出 tag 與 Skill 版本不一致，index.json 不變。
3. **Given** `pr-check` 1.3.0 已經發佈過，**When** 再次打上相同版本的 tag（或重新觸發發佈），**Then** 發佈失敗，指出已發佈的版本不可覆蓋，既有套件與 index.json 都不變。
4. **Given** 發佈途中任一步驟失敗（例如轉換失敗、上傳失敗），**When** 發佈結束，**Then** index.json 維持發佈前原狀，這個版本沒有正式公開，未完成的暫存內容被清除。
5. **Given** 上一次發佈 `pr-check@1.3.0` 在途中失敗，留下未完成的暫存內容，**When** 重新執行同一版本的發佈，**Then** 不被判定為重複發佈，覆寫暫存內容後正常完成。
6. **Given** tag 指向的 commit 不在 main 上，**When** CI 開始發佈，**Then** 發佈失敗，指出只能發佈 main 上已審查的內容。

---

### User Story 3 - index.json 是安裝器可信賴的唯一來源 (Priority: P2)

004 安裝器與 006 網頁只要讀一份 index.json，就能知道 Registry 有哪些 Skill、每個 Skill 有哪些版本、每個版本支援哪些 CLI、去哪裡下載、sha256 是多少，以及這個 Skill 是否已經很久沒人維護或已被下架。

**Why this priority**: index.json 的內容與一致性決定 004 能不能做「最新相容版本」與完整性驗證。比 US1、US2 晚一步，因為它需要先有發佈流程才有資料。

**Independent Test**: 發佈 001 的 3 份種子 Skill 測試樣本（其中一個發兩個版本）後，讀取 index.json，確認每個版本、每個 CLI 的下載位置都存在、sha256 正確、排序固定；再以機器方式驗證 index.json 符合 `contracts/` 定義的結構。

**Acceptance Scenarios**:

1. **Given** Registry 中 `pr-check` 有 1.2.0、1.3.0 兩個版本，**When** 讀取 index.json，**Then** 兩個版本都在，依語意化版本排序，每個版本列出支援的 CLI、各 CLI 套件的下載位置與 sha256、負責人、說明、最低版本需求、發佈時間。
2. **Given** 一個 Skill 所有未下架版本中，最近一次發佈時間距今超過 180 天，**When** index.json 重新產生，**Then** 該 Skill 標示為「久未更新（stale）」，並保留所有版本可供安裝。
3. **Given** Registry 管理者把 `pr-check` 1.3.0 標記為下架並寫明原因，**When** index.json 更新，**Then** 1.3.0 仍保留在 index.json 但標示為「已下架」與原因，套件本身不刪除，讓 004 可以拒絕新安裝並提示已安裝者。
4. **Given** index.json 在發佈後被重新產生兩次而 Registry 內容沒有改變，**When** 比較兩份 index.json，**Then** 內容完全相同（除了 Skill 的 stale 狀態隨日期改變以外）。

---

### User Story 4 - SkillHub 本身的程式碼也受同一套 CI 把關 (Priority: P2)

Developer 送出 SkillHub 程式碼（CLI、驗證器、轉換器、網頁）的 PR 時，CI 會在 Windows 與 Linux 兩種環境建置與執行全部測試，加上機密掃描。之前因為本機權限而略過的測試，在 CI 上要實際跑過。

**Why this priority**: constitution 規定「合併至 main MUST 通過 CI」；001、002、006 都有「Linux 部分在 003 CI 補測」的待辦（006 的 5 項符號連結測試略過）。

**Independent Test**: 送出一個只改註解的 PR，確認兩種環境都建置並跑完全部測試、略過數為 0；再送一個故意讓測試失敗的 PR，確認不可合併。

**Acceptance Scenarios**:

1. **Given** 一個 SkillHub 程式碼 PR，**When** CI 執行，**Then** Windows 與 Linux 都完成建置、單元測試、整合測試、驗收測試（`tests/acceptance/`）、前端測試，結果顯示每個環境的通過、失敗、略過數與覆蓋率。
2. **Given** 任一環境有測試失敗、建置失敗，或覆蓋率低於門檻，**When** CI 結束，**Then** PR 不可合併。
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
- Skill 資料夾內有二進位檔或非 UTF-8 文字檔（例如 UTF-16 的 `.ps1`）：無法可靠掃描，檢查失敗，說明 Registry 只接受 UTF-8 文字檔（本機 002 轉換器對二進位腳本是原樣複製，Registry 比本機嚴格）。
- Skill 的 `tests/fixtures/`（QA 基準輸入與預期輸出）：同樣接受機密、危險指令與編碼掃描，不另外排除。
- PR 只改了 Skill 資料夾內的某一個檔案（例如腳本，沒改 Skill 檔）：該 Skill 整份重新做所有檢查。
- PR 刪除一個已發佈 Skill 的來源資料夾：檢查失敗，提示改用下架流程；已發佈版本與 index.json 不受影響。
- repo 中不是 `<Skill 名稱>@<版本>` 格式的 tag（例如 SkillHub 本身的 `v0.2.0`）：不觸發 Skill 發佈，也不報錯。
- tag 的名稱在 `skills/` 中找不到對應 Skill（以 Skill 檔中的名稱比對，不以資料夾名稱）：發佈失敗。
- 版本帶有建置資訊（例如 `1.2.0+build.1`）：001 允許，但 Registry 拒絕發佈，因為建置資訊不影響版本排序，會造成同一版本號有兩份不同內容。
- Registry 還沒有任何發佈：index.json 仍存在，Skill 清單為空。
- 同一個 Skill 有多個版本時，index.json 中 Skill 層級的說明與負責人取自「最高的未下架正式版本」；全部下架時取最高版本。
- 發佈時 002 轉換器回報警告（例如 Gemini 腳本限制）：照常發佈，警告寫進發佈紀錄。
- 兩個 tag 幾乎同時被推送（不同 Skill），或發佈與每日 stale 重算、下架同時發生：所有會寫入 index.json 的動作依序執行，後完成的不可蓋掉先完成的結果；排隊逾時的動作判定失敗，index.json 維持一致，可以重新執行。
- 外部服務（套件授權查詢、GitHub 發佈）暫時無法連線：檢查或發佈失敗並明確寫出是外部服務問題，可以重新執行；不可在查不到的情況下判定通過。

## Requirements *(mandatory)*

### Functional Requirements

**PR 品質閘門（F05）**

- **FR-001**: Registry repo 的 main 分支 MUST 受保護：只能經 PR 合併，PR MUST 同時通過本功能定義的所有必要檢查，且取得 CODEOWNERS 核准。直接推送到 main MUST 被拒絕。
- **FR-002**: 格式檢查 MUST 使用 001 的同一個驗證功能（CI 呼叫模式），檢查 PR 中所有新增或修改的 Skill，結果與本機驗證一致。Skill 資料夾內任一檔案有變更，就視為這個 Skill 有修改。
- **FR-003**: 機密掃描 MUST 涵蓋 PR 中所有變更檔案（含 Skill 指令內容、附帶腳本、測試資料）。命中時 MUST 失敗，指出檔案與行號，MUST NOT 在任何結果或紀錄中顯示機密原文。
- **FR-004**: 危險指令掃描 MUST 檢查 Skill 資料夾內所有檔案（含 Skill 檔、所有子資料夾中的檔案，不限於 Skill 檔中宣告的附帶腳本）。比對 MUST 不分大小寫，並涵蓋常見別名與縮寫。危險指令清單至少包含：下載或連線外部網路的指令（例如 `Invoke-WebRequest`、`curl`、`wget`）、遞迴或強制刪除（例如 `rm -rf`、`Remove-Item -Recurse`）、執行遠端或動態程式碼（例如 `Invoke-Expression`、`iex`、管線接 shell 執行）。實際清單由 Developer 寫入 `contracts/`，清單變更需要安全負責人核准。
- **FR-005**: 每個 Skill MAY 在 Skill 資料夾內以固定檔名放一份危險指令例外清單，每筆 MUST 寫明檔案相對路徑、完整的指令內容（整行）、理由。CI 只負責比對：每一個命中都必須有完全相同的一筆登記才算通過，同一檔案中未逐筆登記的命中一律失敗；結果 MUST 列出所有被採用的例外。核准由 GitHub 分支保護與 CODEOWNERS 負責：例外清單有變更的 PR，未經安全負責人核准不可合併。
- **FR-005a**: 以下檔案 MUST 在 CODEOWNERS 中指定由安全負責人核准：所有 Skill 的例外清單、機密掃描設定與忽略清單、危險指令清單、核准授權清單、核准團隊清單、下架紀錄、CI 工作流程設定、CODEOWNERS 本身。
- **FR-006**: 授權檢查 MUST 檢查 Skill 資料夾內所有 NuGet / npm 相依宣告檔中的直接相依套件（有 lock 檔時，連同間接相依一起檢查）：版本 MUST 是確定版本，不接受範圍寫法；多重授權時，「任一」寫法只要其中一個在核准清單就通過，「同時」寫法每一個都要在核准清單；套件與版本 MUST 真實存在，授權 MUST 在核准清單內。傳染性授權或查不到授權 MUST 失敗。核准授權清單由 Developer 寫入 `contracts/`，至少包含 MIT、Apache-2.0、BSD-2-Clause、BSD-3-Clause。
- **FR-007**: Registry 內 Skill 名稱 MUST 全域唯一。PR 造成名稱重複時 MUST 失敗並列出衝突的資料夾。
- **FR-007a**: Skill 的負責人 MUST 是 repo 內「核准團隊清單」中的團隊（承接 001 FR-004 交給 Registry 的檢查）。不在清單內 MUST 失敗，指出欄位與行號。核准團隊清單由 Registry 管理者維護，與 CODEOWNERS 中使用的團隊一致。
- **FR-008**: Registry MUST NOT 接受 Skill 資料夾內的二進位檔或非 UTF-8 文字檔。判定方式：含空位元組（0x00），或無法以 UTF-8 解碼的檔案。
- **FR-009**: 每次檢查的結果 MUST 在 PR 上以人看的摘要呈現（每個 Skill、每項檢查的通過或失敗、檔案、行號、原因），同時保留機器可讀的完整結果供下載。錯誤與警告碼依 `SH-Exxx`／`SH-Wxxx` 慣例，由 Developer 在 `contracts/` 定義，使用 003 專屬區段（建議 `SH-E3xx`／`SH-W3xx`），不與 001、002、004 重複。
- **FR-010**: 任一必要檢查無法完成（工具錯誤、外部服務無法連線）MUST 判定為失敗，不可預設通過。

**發佈與 Registry（F03）**

- **FR-011**: 發佈 MUST 只由 `<Skill 名稱>@<版本>` 格式的 tag 觸發，其他格式的 tag 不觸發也不報錯。tag 指向的 commit MUST 在 main 上。以 Skill 檔中的名稱找到對應 Skill，tag 的名稱與版本 MUST 與 Skill 檔完全一致。版本帶有建置資訊（`+...`）MUST 拒絕發佈。
- **FR-012**: 發佈 MUST 先重新執行 FR-002～FR-008 的全部檢查，任一失敗就停止發佈。
- **FR-013**: 發佈 MUST 使用 002 轉換器產生 Skill 宣告支援的每一種 CLI 套件，每種 CLI 一份套件，計算每份套件的 sha256。同一份 Skill 內容在不同時間、不同作業系統打包，套件與 sha256 MUST 完全相同：套件中的檔案順序固定，不含打包時間、檔案修改時間、作業系統權限等會變動的資訊。
- **FR-014**: 「已發佈」的定義是：該版本已正式公開，且已寫入 index.json。已發佈的「Skill 名稱 + 版本」MUST 不可覆蓋或刪除；重複發佈 MUST 失敗，既有套件與 index.json 不變。
- **FR-015**: 發佈 MUST 是全有或全無：先以未公開的暫存狀態上傳所有套件並驗證 sha256，全部通過才正式公開並更新 index.json。任何一步失敗時，index.json MUST 維持發佈前原狀，未公開的暫存內容 MUST 清除；清除也失敗時，下次發佈同一版本 MUST 允許覆寫這份未公開的暫存內容，不視為重複發佈。
- **FR-016**: index.json MUST 包含每個 Skill 的名稱、說明、負責人、stale 狀態，以及每個版本的版本號、是否預發布、是否下架與原因、支援的 CLI、最低版本需求、各 CLI 套件的下載位置與 sha256、發佈時間（ISO 8601，含時區）。詳細結構由 Developer 寫入 `contracts/`，並提供可供機器驗證的結構定義。
- **FR-017**: index.json 的內容 MUST 是確定的：Skill 依名稱排序、版本依語意化版本排序；同樣的 Registry 內容在同一個 UTC 日產生的 index.json MUST 完全相同。Registry 還沒有任何發佈時，index.json 仍存在，Skill 清單為空。重新產生 index.json 所需的資料（各版本的發佈時間、sha256、下載位置、下架紀錄）MUST 保存在 Registry 中，不依賴 index.json 本身。
- **FR-018**: Skill 所有未下架版本中，最近一次發佈時間距今（UTC）超過 180 天（不含第 180 天）時，MUST 在 index.json 標示為 stale。stale 狀態每天重新計算一次。
- **FR-019**: Registry 管理者 MUST 能把某個已發佈版本標示為下架並寫明原因（不可空白）。下架紀錄經 PR 與安全負責人核准，合併到 main 後自動更新 index.json；下架不刪除套件，只在 index.json 標示。一個 Skill 的所有版本都下架時，Skill 仍留在 index.json，Skill 層級標示「全部下架」。下架不可撤銷，需要恢復時發佈新版本。
- **FR-020**: 所有會寫入 index.json 的動作（發佈、每日 stale 重算、下架）MUST 依序執行，不可互相覆蓋。排隊逾時或寫入衝突時，該動作失敗，index.json 維持一致，可以重新執行。
- **FR-021**: 每次發佈 MUST 留下紀錄：觸發的 tag、commit、執行者、各套件 sha256、轉換警告、結果，紀錄保存在該版本的發佈頁面與 CI 執行紀錄中。紀錄 MUST NOT 包含機密。

**SkillHub 程式碼 CI**

- **FR-022**: SkillHub 程式碼的 PR MUST 在 Windows 與 Linux 兩種環境建置並執行全部自動化測試（單元、整合、驗收 `tests/acceptance/`、前端），加上機密掃描與覆蓋率檢查；任一失敗，或覆蓋率低於門檻，MUST 不可合併（constitution「合併至 main MUST 通過 CI」）。覆蓋率門檻：Domain 與 Application 層行覆蓋率至少 80%，實際量測方式由 Developer 寫入 `plan.md`。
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

驗收分兩層：

- **本機可驗證（Go 的必要條件）**：所有檢查規則、例外比對、授權判定、名稱與團隊檢查、編碼判定、tag 解析、版本一致、套件可重現與 sha256、index.json 產生／排序／stale／下架／結構驗證、發佈全有或全無，MUST 能在本機以測試樣本驗證，100% 通過才能 Go。
- **GitHub 實機**（分支保護、CODEOWNERS 擋合併、Actions 實際執行時間、雙 OS runner）：真實 GitHub repo 與團隊帳號啟用前，qa-report 標示「未測（待 GitHub repo 啟用）」，可以 Conditional Go；啟用後第一週內補測，補測不通過則回到 No-Go。

- **SC-001**: QA 準備的樣本集（合格 1 份；格式錯誤、機密、未登記危險指令、同檔多出未登記命中、未宣告檔案中的危險指令、已登記例外、例外清單格式錯誤、傳染性授權、名稱重複、負責人不在核准清單、二進位或非 UTF-8 檔、外部服務無法連線各至少 1 份），在本機判定結果 100% 符合預期；在 GitHub 實機上不合格的 100% 無法合併，未經 CODEOWNERS 核准的 100% 無法合併。
- **SC-002**（GitHub 實機）: 一般大小的 PR（10 個 Skill 以內）從送出到 PR 上出現完整檢查結果，在 10 分鐘內完成。
- **SC-003**（GitHub 實機）: 001 的 3 份種子 Skill 測試樣本打 tag 後，100% 自動發佈成功，從 tag 推送到 index.json 可讀到新版本在 15 分鐘內完成。
- **SC-004**: 對 index.json 中每一份套件重新下載並計算 sha256，100% 與 index.json 記錄一致；同一 Skill 版本在兩次獨立發佈演練中產生的 sha256 100% 相同。
- **SC-005**: 版本不一致、重複發佈、tag 不在 main、帶建置資訊的版本、發佈中途失敗這 5 種情境，100% 發佈失敗，且 index.json 與既有套件 100% 不變；中途失敗後重新發佈同一版本 100% 成功；下架後 index.json 100% 標示下架與原因，套件 100% 仍存在。
- **SC-006**（GitHub 實機）: SkillHub 程式碼 CI 在 Windows 與 Linux 都執行全部測試（含驗收測試）並輸出覆蓋率，Linux 上原本略過的符號連結測試略過數為 0。
- **SC-007**（試用期指標，不阻擋 Go）: 試用期間 Skill 作者第一次送出的 PR，有 80% 以上能只看 PR 上的檢查結果就自行修正，不需要找人詢問。

## Assumptions

- Registry 與 SkillHub 程式碼目前在同一個 GitHub repo（`skills/` 與 `src/` 並存，RFC-001 §4.2）；若日後拆成兩個 repo，本規格的檢查與發佈行為不變。
- CI 使用 GitHub Actions（RFC-001 §9）。現有 `CODEOWNERS` 是 GitLab 語法，需改為 GitHub 語法並新增安全負責人；實際帳號由使用者提供，規格中以角色表示。
- 機密掃描使用 gitleaks（constitution 資安紅線）；其他工具與套件授權查詢來源由 Developer 在 `research.md` 確認。
- **分階段交付**：Phase A＝US1（PR 閘門）＋US4（程式碼 CI），只依賴 001（已完成），可以先做、先驗收。Phase B＝US2（發佈）＋US3（index.json），依賴 002 轉換器實作完成；002 目前 DoR NOT READY，Phase B 排在 002 之後。兩個 Phase 各自驗收、各自 Go/No-Go。
- 目前專案在本機開發，尚未建立連線的 GitHub repo 與真實團隊帳號；GitHub 實機驗收的處理方式見 Success Criteria 開頭說明。
- Registry 比本機 002 轉換器嚴格：本機可以轉換含二進位腳本的 Skill，但 Registry 不接受發佈。
- 本功能不包含安裝、更新、移除、lock 檔與安裝端 sha256 驗證（004），也不包含數位簽章（F12）、使用統計（F11）、中央稽核紀錄（Phase 2）。
- 006 網頁讀取 index.json 顯示版本歷史，另寫 spec，不在本功能範圍。
- 種子 Skill 的正式內容屬於 005；003 只用 001 的種子 Skill 測試樣本作為發佈演練樣本，不等待 005。
- Gemini `!{...}`、`@{...}` 這類 CLI 特殊語法的處理規則由 002 定義（002 CHK008）；003 的危險指令掃描另外把指令內容當一般文字掃描，兩者互不取代。
