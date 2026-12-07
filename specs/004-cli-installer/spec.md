# Feature Specification: CLI 安裝器（install / update / uninstall / list / search）

**Feature Branch**: `004-cli-installer`

**Created**: 2026-12-08

**Status**: Clarified

**Input**: User description: "F04 CLI 安裝器 + F06 完整性驗證。Developer 用一行指令從 Registry 把團隊 Skill 安裝到自己使用的 AI CLI，可以更新、移除、列出、搜尋；安裝前驗證 sha256，只接受允許的來源，失敗不留半套檔案。"（2026-12-08 LINE 指示「繼續 004 開發」。來源：`docs/roadmap.md` F04、F06、US-01、US-02；`docs/rfc/RFC-001-skillhub.md` §4.5、§4.6、§5、§9）

## Clarifications

### Session 2026-12-08（PM 依 roadmap、RFC 與 002／003 已定案內容裁示）

- Q: 安裝範圍？ → A: 只做 project 範圍（安裝到目前 Git repo 的根目錄，隨 repo 版控）。user 範圍延後到 MVP 之後。（RFC-001 §9 第 2 點）
- Q: 安裝內容從哪裡來？ → A: 只從 003 發佈的 index.json 與套件下載，安裝的就是 002 轉換好的輸出，安裝器不自己轉換。
- Q: 沒有指定要裝到哪個 CLI？ → A: 必須指定，可以一次指定多個。不猜測使用者用哪個 CLI。
- Q: Codex 要裝原生 Skill 還是寫進 `AGENTS.md`？ → A: 預設裝原生 Skill；使用者明確選擇備援方式時，才把 002 產生的區塊寫進專案根目錄的 `AGENTS.md`。
- Q: 預發布版本與已下架版本？ → A: 不指定版本時只挑正式版本；預發布版本要明確指定版本才會安裝。已下架的版本拒絕新安裝並顯示原因；已經裝了的，`list` 與 `update` 會提醒。
- Q: 使用者改過 SkillHub 安裝的檔案，之後更新或移除怎麼辦？ → A: 不覆蓋也不刪除被改過的檔案，列出這些檔案並停止；使用者確認要強制時才處理。
- Q: 沒有網路時？ → A: 已下載過且驗證通過的套件會留在本機快取，可以離線重新安裝；仍然要通過 sha256 驗證。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 一行指令安裝 Skill (Priority: P1)

Developer 在自己的專案中執行一行安裝指令，指定 Skill 名稱和要用的 AI CLI，Skill 就會出現在 CLI 讀得到的位置，並記錄在專案的 lock 檔中。

**Why this priority**: 這是 SkillHub 對使用者的核心承諾。沒有安裝器，001–003 的成果都無法送到使用者手上。

**Independent Test**: 在一個測試 Registry 發佈一份種子 Skill，在一個空的 Git repo 中分別安裝到 claude、codex、antigravity，確認檔案位置、內容與 002 快照一致，lock 檔記錄正確。

**Acceptance Scenarios**:

1. **Given** Registry 有 `pr-check` 1.2.0（支援 claude），目前目錄在 Git repo 內，**When** 安裝 `pr-check` 到 claude，**Then** 檔案寫入 repo 根目錄下 Claude Code 讀取 Skill 的位置，lock 檔記錄名稱、版本 1.2.0、CLI、每個檔案的路徑與 sha256，結束狀態為成功。
2. **Given** 同上，**When** 一次安裝到 claude 和 codex，**Then** 兩種都安裝，lock 檔各記一筆。
3. **Given** `pr-check` 有 1.2.0、1.3.0 與 1.4.0-beta.1，**When** 安裝時不指定版本，**Then** 安裝 1.3.0；**When** 指定 1.4.0-beta.1，**Then** 安裝該預發布版本。
4. **Given** Skill 支援 codex，**When** 以備援方式安裝到 codex，**Then** 在 repo 根目錄的 `AGENTS.md` 中加入這個 Skill 的標記區塊；`AGENTS.md` 原有內容不變；檔案不存在時自動建立。
5. **Given** `pr-check` 已安裝同一版本到同一 CLI，**When** 再次安裝，**Then** 不重複寫入，提示已安裝，結束狀態為成功。

---

### User Story 2 - 不可信或不完整的內容一律不安裝 (Priority: P1)

安裝器是使用者電腦上的最後一道防線。來源不在允許清單、下載內容和 index.json 的 sha256 不一致、Skill 不支援指定的 CLI、Skill 已下架，都要拒絕，而且不留下任何檔案。

**Why this priority**: 一次被竄改的安裝，就可能把惡意腳本放進所有人的專案。完整性驗證（F06）是 MVP 的必要條件。

**Independent Test**: 用測試 Registry 製造 sha256 不符、非允許來源、不支援 CLI、已下架、Skill 不存在、網路逾時等情況，確認每次都失敗、錯誤碼正確、專案中沒有任何新增或變動的檔案。

**Acceptance Scenarios**:

1. **Given** 下載的套件 sha256 與 index.json 不一致，**When** 安裝，**Then** 不寫入任何檔案，顯示完整性驗證失敗。
2. **Given** 設定的 Registry 位置不在允許清單，**When** 安裝，**Then** 不連線下載，拒絕安裝並顯示來源不被允許。
3. **Given** `pr-check` 不支援 codex，**When** 安裝到 codex，**Then** 失敗並列出它支援的 CLI。
4. **Given** `pr-check` 1.3.0 已下架，**When** 指定安裝 1.3.0，**Then** 拒絕並顯示下架原因；不指定版本時跳過已下架版本。
5. **Given** 目標位置已經有一個不是 SkillHub 安裝的同名檔案，**When** 安裝，**Then** 失敗並列出衝突檔案；使用者明確要求強制時才覆蓋。
6. **Given** 安裝途中寫入失敗（例如沒有寫入權限），**When** 安裝結束，**Then** 專案恢復到安裝前的狀態，lock 檔不變。

---

### User Story 3 - 更新與移除 (Priority: P2)

Developer 可以把已安裝的 Skill 更新到最新的相容版本，或移除不再需要的 Skill。移除只會刪除 SkillHub 安裝的檔案。

**Why this priority**: Skill 會持續改版；沒有更新與乾淨的移除，使用者就會停留在舊版或手動清理。

**Independent Test**: 安裝舊版後在 Registry 發佈新的 minor 與 major 版本，執行更新與移除，確認版本選擇、lock 檔與檔案變化正確，使用者自己的檔案不受影響。

**Acceptance Scenarios**:

1. **Given** 已安裝 `pr-check` 1.2.0，Registry 最新為 1.3.1 與 2.0.0，**When** 更新 `pr-check`，**Then** 更新到 1.3.1，並提示 2.0.0 是新的 major 版本、要明確選擇才會升級。
2. **Given** 同上，**When** 明確選擇跨 major 更新，**Then** 更新到 2.0.0。
3. **Given** 新版本移除了舊版的某個檔案，**When** 更新，**Then** 舊檔案被刪除，lock 檔只記錄新版的檔案。
4. **Given** 使用者改過 SkillHub 安裝的某個檔案，**When** 更新或移除，**Then** 停止並列出被修改的檔案，不做任何變動；使用者明確要求強制時才繼續。
5. **Given** lock 檔記錄 `pr-check` 安裝的檔案清單，資料夾中還有使用者自己加的檔案，**When** 移除 `pr-check`，**Then** 只刪除清單中的檔案，使用者的檔案保留；以備援方式寫入 `AGENTS.md` 的區塊只移除這一段。
6. **Given** 不指定 Skill 名稱，**When** 更新，**Then** 依上面的規則更新 lock 檔中所有已安裝的 Skill，分別列出結果。

---

### User Story 4 - 查看已安裝與搜尋 Registry (Priority: P3)

Developer 可以列出專案中已安裝的 Skill，以及用關鍵字搜尋 Registry 中有哪些 Skill 可以裝。

**Why this priority**: 有助於發現與管理，但不影響安裝本身。

**Independent Test**: 安裝兩份 Skill（其中一份之後被下架），執行列出與搜尋，確認內容與 lock 檔、index.json 一致。

**Acceptance Scenarios**:

1. **Given** 專案安裝了兩份 Skill，**When** 列出，**Then** 顯示每份的名稱、版本、CLI、是否有可用更新、是否已下架、檔案是否被修改。
2. **Given** Registry 有多份 Skill，**When** 用關鍵字搜尋，**Then** 列出名稱、說明或負責人符合的 Skill，含最新正式版本、支援的 CLI、是否久未更新。
3. **Given** CI 或腳本以機器可讀模式呼叫任一指令，**When** 執行完成，**Then** 取得結構化結果，成功與失敗有不同的結束狀態。

---

### Edge Cases

**專案與 lock 檔**

- 目前目錄不在 Git repo 內：拒絕，說明 project 範圍需要 Git repo。在子資料夾中執行時，以 repo 根目錄為準。
- lock 檔不存在：第一次安裝時建立。lock 檔格式損毀或版本不認得：停止，不覆寫，提示修復方式。
- lock 檔記錄的檔案已經被使用者刪除：`list` 標示缺少；`update` 重新安裝；`uninstall` 視為已刪除，照常完成。
- 同一個專案同時執行兩個 SkillHub 指令：後啟動的等待一小段時間，仍拿不到就失敗，不可兩個同時寫入 lock 檔。
- lock 檔的內容 MUST 是確定的（固定排序、不含電腦名稱或絕對路徑），讓團隊成員 commit 時不會產生無意義的差異。

**版本選擇**

- 指定的 Skill 或版本不存在：失敗並說明。
- 已安裝的版本被下架：`list` 與 `update` 顯示警告與原因；`update` 改裝同一 major 內最新的未下架正式版本。
- 同一 major 內沒有比目前更新的版本：提示已是最新，結束狀態為成功。
- Skill 的最低 CLI 版本需求：安裝器不檢查本機 CLI 版本（屬於 F09 doctor），只在結果中顯示需求。

**網路與來源**

- 網路逾時：每次請求在固定秒數內逾時，並以退避方式重試固定次數，仍失敗則顯示網路錯誤；實際秒數與次數寫入 `contracts/`（RFC-001 §4.6 起點：10 秒、3 次）。
- 下載位置與 index.json 不在同一個允許來源，或被重新導向到允許清單以外：拒絕。只接受加密連線。
- 無法連線但本機快取有 index.json：使用快取並顯示快取的時間；要安裝的版本也在快取中時可以安裝，仍須通過 sha256 驗證。快取裡沒有就失敗。
- 套件內含不屬於該 CLI 輸出範圍的路徑（例如 `..` 或絕對路徑）：視為不完整內容拒絕，不寫入任何檔案。

**其他**

- 附帶腳本：一律不執行，只寫入檔案。
- `AGENTS.md` 中這個 Skill 的標記區塊不完整（只有開始或只有結束）或出現多次：停止並指出行號，不修改 `AGENTS.md`。
- `AGENTS.md` 的換行格式（LF／CRLF）與編碼保持使用者原本的樣子，只改這個 Skill 的區塊。

## Requirements *(mandatory)*

### Functional Requirements

**安裝**

- **FR-001**: 安裝器 MUST 提供安裝、更新、移除、列出已安裝、搜尋五項功能，以 .NET global tool 發佈，支援 Windows、macOS、Linux。
- **FR-002**: 安裝 MUST 只用於 project 範圍：寫入目前 Git repo 根目錄下各 CLI 讀取 Skill 的位置，位置與 002 `contracts/` 的輸出配置一致。不在 Git repo 內 MUST 拒絕。
- **FR-003**: 安裝 MUST 指定一個或多個 CLI；只能裝到 Skill 在該版本宣告支援的 CLI，否則 MUST 失敗並列出支援的 CLI。
- **FR-004**: 版本選擇 MUST 依語意化版本：未指定版本時，選擇支援指定 CLI 的最高「正式、未下架」版本；預發布版本只在明確指定時安裝；已下架版本 MUST 拒絕新安裝並顯示原因。
- **FR-005**: Codex 預設安裝原生 Skill；使用者明確選擇備援方式時，MUST 把 002 產生的標記區塊加入 repo 根目錄的 `AGENTS.md`，只新增、替換或移除該 Skill 的區塊，其他內容 MUST NOT 變動。
- **FR-005a**: Codex 原生 Skill 與 Antigravity 共用同一份檔案時（見 002 FR-005），同時安裝兩者 MUST NOT 視為衝突；lock 檔分別記錄，移除其中一個時，另一個仍在使用的檔案 MUST 保留。
- **FR-006**: 目標位置已存在不是由 SkillHub 安裝（lock 檔沒有記錄）的檔案時 MUST 失敗並列出衝突；只有使用者明確要求強制時才覆蓋。

**完整性與來源（F06）**

- **FR-007**: 安裝器 MUST 只從允許清單內的 Registry 位置讀取 index.json 與下載套件，只接受加密連線；被重新導向到允許清單以外 MUST 拒絕。允許清單由專案或組織設定，SkillHub 預設只允許官方 Registry。
- **FR-008**: 每份套件在寫入專案前 MUST 計算 sha256 並與 index.json 比對，不一致 MUST 失敗且不寫入任何檔案。從快取安裝時同樣 MUST 驗證。
- **FR-009**: 安裝器 MUST NOT 執行附帶腳本，MUST NOT 在 lock 檔、快取或稽核紀錄中保存任何 Token 或密碼。存取私人 Registry 時沿用使用者既有的 Git／GitHub 憑證，安裝器不自行保存。

**原子性與 lock 檔**

- **FR-010**: 安裝、更新、移除 MUST 是全有或全無：先在暫存區準備並驗證全部檔案，再一次套用；任一步驟失敗 MUST 回到操作前的狀態（含 lock 檔與 `AGENTS.md`），且不留下暫存檔。一次處理多個 CLI 或多份 Skill 時，以「一份 Skill 的一個 CLI」為一個單位，各自成功或失敗並分別列出；任一失敗則整體結束狀態為失敗。
- **FR-011**: repo 根目錄的 lock 檔 MUST 記錄每份已安裝 Skill 的名稱、版本、CLI、安裝方式（原生或 `AGENTS.md` 備援）、來源 Registry、套件 sha256、安裝的每個檔案相對路徑與 sha256、安裝時間（ISO 8601，含時區）。內容 MUST 依固定順序排列，路徑一律用 `/`，不含絕對路徑與電腦名稱。
- **FR-012**: 同一個專案同時只能有一個 SkillHub 指令寫入；拿不到寫入權的指令 MUST 在等待逾時後失敗，不改動任何檔案。

**更新與移除**

- **FR-013**: 更新 MUST 預設只在同一 major 內選擇最高的正式、未下架版本；跨 major MUST 由使用者明確選擇，並在有新 major 時提示。未指定 Skill 時更新 lock 檔中全部 Skill。更新後新版本不再包含的舊檔案 MUST 刪除。
- **FR-014**: 更新與移除前 MUST 以 lock 檔的 sha256 檢查已安裝檔案；有被修改的檔案時 MUST 停止並列出，不做任何變動；使用者明確要求強制時才繼續。
- **FR-015**: 移除 MUST 只刪除 lock 檔記錄的檔案（及因此變空、且由 SkillHub 建立的資料夾），以及 `AGENTS.md` 中該 Skill 的區塊；完成後從 lock 檔移除該筆記錄。

**查詢、輸出與紀錄**

- **FR-016**: 列出 MUST 顯示 lock 檔中每份 Skill 的名稱、版本、CLI、檔案是否被修改或缺少；能連線時另外顯示是否有可用更新、是否已下架與原因。
- **FR-017**: 搜尋 MUST 以關鍵字比對 index.json 中 Skill 的名稱、說明與負責人（不分大小寫），顯示最新正式版本、支援的 CLI、是否久未更新；已全部下架的 Skill 預設不顯示。
- **FR-018**: 每個指令 MUST 同時提供人看的文字與機器可讀格式，成功與失敗回傳不同結束狀態。錯誤碼沿用 RFC-001 §4.6 保留給 004 的 `SH-E001`–`SH-E006`（不存在、不支援、完整性、來源、衝突、網路），其他錯誤與警告碼由 Developer 在 `contracts/` 定義並登記到 003 的共用編號表，不得與 001、002、003、006 重複。
- **FR-019**: 安裝、更新、移除 MUST 寫入本機稽核紀錄（時間、指令、Skill、版本、CLI、結果、套件 sha256），位置在使用者層級，不寫進專案。
- **FR-020**: 已下載並驗證通過的套件與最近一次的 index.json MUST 保存在使用者層級的快取中；無法連線時 MUST 改用快取並顯示快取時間（見 Edge Cases）。

### Key Entities

- **Registry 來源（Registry Source）**：index.json 的位置與允許清單。
- **安裝請求（Install Request）**：Skill 名稱、版本（可選）、一個或多個 CLI、Codex 安裝方式、是否強制。
- **Lock 檔（Lock File）**：專案中已安裝 Skill 的唯一紀錄，見 FR-011。
- **安裝單位（Installation）**：某份 Skill 的某個版本安裝到某個 CLI 的檔案集合。
- **快取（Cache）**：使用者層級保存的已驗證套件與 index.json。
- **稽核紀錄（Audit Log）**：使用者層級的操作紀錄，見 FR-019。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 3 份種子 Skill 測試樣本發佈到測試 Registry 後，安裝到各自宣告的 CLI 100% 成功，安裝後的檔案與 002 快照逐位元相同。
- **SC-002**: User Story 2 的 6 種失敗情境，以及 Skill 不存在、網路逾時、lock 檔損毀、`AGENTS.md` 區塊損毀，100% 失敗並回傳對應錯誤碼，專案中沒有任何新增或變動的檔案（安裝前後比對雜湊）。
- **SC-003**: 安裝後再移除，專案回到安裝前狀態（使用者自己的檔案與 `AGENTS.md` 其他內容逐位元相同）。
- **SC-004**: 更新的版本選擇在「同 major 新版、新 major、預發布、已下架、已是最新」5 種情境 100% 符合 FR-004／FR-013。
- **SC-005**: 單一 Skill 安裝到一個 CLI，在網路正常時 5 秒內完成（不含 .NET 工具首次啟動）。
- **SC-006**: 在 Windows 與 Linux 安裝同一份 Skill，產生的 lock 檔與安裝檔案逐位元相同（安裝時間欄位除外）。macOS 沒有測試機時標示「未測」，不阻擋 Go。
- **SC-007**（實機指標，CLI 未安裝時標示「未測」，不阻擋 Go）: 在已安裝對應 CLI 的電腦上，從公開 Registry 安裝種子 Skill 後，Claude Code、Codex CLI 與 Antigravity CLI 都能列出並呼叫該 Skill。

## Assumptions

- 相依：002 轉換器的輸出配置（各 CLI 的檔案位置與格式）與 003 的 index.json、套件格式都以它們的 `contracts/` 為準；004 不重新定義。支援的 CLI 為 claude、codex、antigravity（2026-12-08 使用者決定以 Antigravity CLI 取代 Gemini CLI）。
- 官方 Registry 是 GitHub 上的 `blackbryant/skillhub`（公開）；允許清單與 Registry 位置的設定方式由 Developer 定義於 `contracts/`。
- user 範圍安裝、`skillhub doctor`（F09）、`skillhub new`（F08）、數位簽章（F12）、Skill 之間的相依（F14）都不在 004 範圍。
- 稽核紀錄只保存在本機；回傳中央屬 Phase 2（RFC-001 §5）。
- lock 檔建議隨專案 commit，讓團隊安裝同一組 Skill；是否 commit 由各專案決定。
- 單一 Skill 安裝 ≤ 5 秒以內網或一般網路為準（roadmap §4 非功能需求）。
