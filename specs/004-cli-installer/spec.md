# Feature Specification: CLI 安裝器（install / update / uninstall / list / search）

**Feature Branch**: `004-cli-installer`

**Created**: 2026-12-08

**Status**: Clarified（2026-12-08 依 QA checklist 第 1 輪修訂：High 7、Medium 9、Low 2）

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

### Session 2026-12-08（QA checklist 第 1 輪，PM 裁示）

- Q: Codex 套件同時含原生 Skill 與 `AGENTS.md` 區塊，兩種方式各裝什麼？附帶腳本怎麼辦？（CHK002）→ A: 原生方式只裝原生 Skill 目錄（含腳本）；備援方式只把區塊合併進 `AGENTS.md`，**不安裝腳本**，有腳本時顯示警告（與 002 的腳本警告一致）。
- Q: 同一份 Skill 的 Codex 想從原生改成備援（或反過來）？（CHK002）→ A: 預設拒絕並說明已用另一種方式安裝；使用者明確要求強制時改用新方式，並移除舊方式的檔案或區塊，不讓兩種方式並存。`update` 沿用 lock 檔記錄的方式。
- Q: 同一 CLI 已裝別的版本，又執行 `install`？要降版怎麼辦？（CHK003）→ A: `install` 拒絕並提示改用 `update`；`update` 可以明確指定版本（升版、降版或預發布版都可以），規則同 FR-004。
- Q: `update`、`uninstall` 能只處理某個 CLI 嗎？（CHK003）→ A: 可以指定一個或多個 CLI；沒指定時處理該 Skill 已安裝的全部 CLI。指定的 Skill 或 CLI 沒有安裝時失敗，不改任何檔案。
- Q: `AGENTS.md` 是使用者與多份 Skill 共用的檔案，怎麼判斷「被修改」？（CHK009）→ A: 只看這份 Skill 自己的區塊。lock 檔記錄區塊內容的 sha256；區塊外的內容怎麼改都不算修改。移除時只移除區塊與安裝時加的分隔空行；`AGENTS.md` 是 SkillHub 建立的、且移除後沒有任何內容時，刪除這個檔案。
- Q: 允許清單可以由專案自己設定嗎？（CHK010）→ A: 不行。專案裡的檔案可以被任何送 PR 的人修改，若能擴增允許清單就等於繞過資安紅線。允許清單只能在使用者層級或組織層級（專案以外）設定；專案只能從允許清單中選擇要用哪個 Registry。
- Q: GitHub Releases 下載會被重新導向到其他網域？（CHK010）→ A: 每一次重新導向都要是加密連線且在允許清單內。官方 Registry 的預設允許清單包含 GitHub 正式的套件下載網域（實際主機由 Developer 查證後鎖定在 `contracts/`）。換到不同主機時 MUST NOT 帶上認證資訊。
- Q: 已安裝的版本被下架，但同 major 只有更舊的版本或沒有任何可用版本？（CHK014）→ A: 不自動降版。顯示警告與下架原因、說明沒有可升級的未下架版本，並提示可指定版本、跨 major 更新或移除；該 Skill 的結果為失敗，不能說「已是最新」。
- Q: 已安裝預發布版本時 `update`？（CHK014）→ A: 同 major 有更高的正式版就升級；沒有就維持原版本並提示已是最新，不降版，也不自動換到另一個預發布版本。
- Q: 錯誤碼要登記到 003 的共用編號表嗎？（CHK016）→ A: 不。003 契約已凍結，004 的錯誤碼、警告碼與結束碼寫在 004 自己的 `contracts/`，避開其他功能已用的編號。
- Q: Codex 原生與 Antigravity 共用同一份檔案，兩者可以裝不同版本嗎？（CHK027）→ A: 不行，兩者 MUST 同版本。會造成版本不同的安裝或更新一律拒絕，提示一起安裝／更新兩個 CLI，或把 Codex 改用備援方式。
- Q: 稽核紀錄寫不進去怎麼辦？（CHK023）→ A: 顯示警告，不回復已完成的操作。
- Q: 移除最後一份 Skill 後，lock 檔怎麼辦？（CHK021）→ A: 刪除 lock 檔，讓專案回到安裝前的狀態。

## User Scenarios & Testing *(mandatory)*

### User Story 1 - 一行指令安裝 Skill (Priority: P1)

Developer 在自己的專案中執行一行安裝指令，指定 Skill 名稱和要用的 AI CLI，Skill 就會出現在 CLI 讀得到的位置，並記錄在專案的 lock 檔中。

**Why this priority**: 這是 SkillHub 對使用者的核心承諾。沒有安裝器，001–003 的成果都無法送到使用者手上。

**Independent Test**: 在一個測試 Registry 發佈一份種子 Skill，在一個空的 Git repo 中分別安裝到 claude、codex（原生與備援）、antigravity，確認檔案位置、內容與 002 快照一致，lock 檔記錄正確。

**Acceptance Scenarios**:

1. **Given** Registry 有 `pr-check` 1.2.0（支援 claude），目前目錄在 Git repo 內，**When** 安裝 `pr-check` 到 claude，**Then** 檔案寫入 repo 根目錄下 Claude Code 讀取 Skill 的位置，lock 檔記錄名稱、版本 1.2.0、CLI、每個檔案的路徑與 sha256，結束狀態為成功。
2. **Given** 同上，**When** 一次安裝到 claude 和 codex，**Then** 兩種都安裝，lock 檔各記一筆。
3. **Given** `pr-check` 有 1.2.0、1.3.0 與 1.4.0-beta.1，**When** 安裝時不指定版本，**Then** 安裝 1.3.0；**When** 指定 1.4.0-beta.1，**Then** 安裝該預發布版本。
4. **Given** Skill 支援 codex 且附帶腳本，**When** 以備援方式安裝到 codex，**Then** 只在 repo 根目錄的 `AGENTS.md` 中加入這個 Skill 的標記區塊，不寫入原生 Skill 目錄與腳本，並顯示「備援方式不包含腳本」的警告；`AGENTS.md` 原有內容不變；檔案不存在時自動建立。
5. **Given** `pr-check` 1.2.0 已安裝到 claude 且檔案完整，**When** 再次安裝 1.2.0 到 claude，**Then** 不重複寫入，提示已安裝，結束狀態為成功。
6. **Given** `pr-check` 1.2.0 已安裝到 claude，**When** 安裝 1.3.0 到 claude，**Then** 失敗並提示已安裝其他版本、請改用更新，不改動任何檔案。
7. **Given** `pr-check` 1.2.0 支援 codex 與 antigravity，**When** 一次安裝到 codex（原生）和 antigravity，**Then** 共用的檔案只寫一次，lock 檔各記一筆，不視為衝突。
8. **Given** `pr-check` 1.2.0 已用原生方式安裝到 codex，**When** 安裝 1.3.0 到 antigravity，**Then** 失敗並提示 Codex 與 Antigravity 共用檔案必須同版本，請一起更新兩個 CLI 或把 Codex 改用備援方式。

---

### User Story 2 - 不可信或不完整的內容一律不安裝 (Priority: P1)

安裝器是使用者電腦上的最後一道防線。來源不在允許清單、下載內容和 index.json 的 sha256 不一致、Skill 不支援指定的 CLI、Skill 已下架、套件內容越界，都要拒絕，而且不留下任何檔案。

**Why this priority**: 一次被竄改的安裝，就可能把惡意腳本放進所有人的專案。完整性驗證（F06）是 MVP 的必要條件。

**Independent Test**: 用測試 Registry 製造 sha256 不符、非允許來源、不支援 CLI、已下架、Skill 不存在、網路逾時、套件路徑越界等情況，確認每次都失敗、錯誤碼正確、專案中沒有任何新增或變動的檔案。

**Acceptance Scenarios**:

1. **Given** 下載的套件 sha256 與 index.json 不一致，**When** 安裝，**Then** 不寫入任何檔案，顯示完整性驗證失敗。
2. **Given** 設定的 Registry 位置不在允許清單，**When** 安裝，**Then** 不連線下載，拒絕安裝並顯示來源不被允許。
3. **Given** `pr-check` 不支援 codex，**When** 安裝到 codex，**Then** 失敗並列出它支援的 CLI。
4. **Given** `pr-check` 1.3.0 已下架，**When** 指定安裝 1.3.0，**Then** 拒絕並顯示下架原因；不指定版本時跳過已下架版本。
5. **Given** 目標位置已經有一個不是 SkillHub 安裝的同名檔案，**When** 安裝，**Then** 失敗並列出衝突檔案；使用者明確要求強制時才覆蓋。
6. **Given** 安裝途中寫入失敗（例如沒有寫入權限），**When** 安裝結束，**Then** 專案恢復到安裝前的狀態，lock 檔不變。
7. **Given** 專案內的設定檔把一個外部網址加進允許清單，**When** 安裝，**Then** 這個設定不生效，該網址仍被視為不允許的來源。
8. **Given** 套件內含 `..`、絕對路徑、符號連結，或大小與 index.json 記錄不符，**When** 安裝，**Then** 視為不完整內容拒絕，不寫入任何檔案。

---

### User Story 3 - 更新與移除 (Priority: P2)

Developer 可以把已安裝的 Skill 更新到最新的相容版本，或移除不再需要的 Skill。移除只會刪除 SkillHub 安裝的檔案。

**Why this priority**: Skill 會持續改版；沒有更新與乾淨的移除，使用者就會停留在舊版或手動清理。

**Independent Test**: 安裝舊版後在 Registry 發佈新的 minor、major、預發布版本並下架部分版本，執行更新與移除，確認版本選擇、lock 檔與檔案變化正確，使用者自己的檔案不受影響。

**Acceptance Scenarios**:

1. **Given** 已安裝 `pr-check` 1.2.0，Registry 最新為 1.3.1 與 2.0.0，**When** 更新 `pr-check`，**Then** 更新到 1.3.1，並提示 2.0.0 是新的 major 版本、要明確選擇才會升級。
2. **Given** 同上，**When** 明確選擇跨 major 更新，**Then** 更新到 2.0.0。
3. **Given** 新版本移除了舊版的某個檔案，**When** 更新，**Then** 舊檔案被刪除，lock 檔只記錄新版的檔案。
4. **Given** 使用者改過 SkillHub 安裝的某個檔案，**When** 更新或移除，**Then** 停止並列出被修改的檔案，不做任何變動；使用者明確要求強制時才繼續。
5. **Given** lock 檔記錄 `pr-check` 安裝的檔案清單，資料夾中還有使用者自己加的檔案，**When** 移除 `pr-check`，**Then** 只刪除清單中的檔案，使用者的檔案保留；以備援方式寫入 `AGENTS.md` 的區塊只移除這一段。
6. **Given** 不指定 Skill 名稱，**When** 更新，**Then** 依上面的規則更新 lock 檔中所有已安裝的 Skill，分別列出結果。
7. **Given** 已安裝 `pr-check` 1.3.0，1.3.0 已下架，同 major 只有 1.2.0，另有 2.0.0，**When** 更新，**Then** 不降版，顯示下架原因、說明沒有可升級的未下架版本並提示可指定版本或跨 major 更新，該 Skill 結果為失敗。
8. **Given** 已安裝 `pr-check` 1.4.0-beta.1，**When** Registry 有 1.4.0 時更新，**Then** 升級到 1.4.0；**When** Registry 只有 1.3.0 與 1.4.0-beta.2 時更新，**Then** 維持 1.4.0-beta.1，提示已是最新。
9. **Given** `pr-check` 已安裝到 claude 和 codex，**When** 只移除 codex，**Then** claude 的檔案與 lock 記錄不變。
10. **Given** `pr-check` 1.2.0 同時安裝到 codex（原生）和 antigravity，**When** 移除 antigravity，**Then** 共用檔案保留、lock 檔只剩 codex 一筆；**When** 再移除 codex，**Then** 共用檔案全部刪除。
11. **Given** `pr-check` 1.2.0 同時安裝到 codex（原生）和 antigravity，**When** 只更新 antigravity，**Then** 失敗並提示兩者必須同版本；**When** 一起更新兩個 CLI，**Then** 兩者都更新到同一版本。

---

### User Story 4 - 查看已安裝與搜尋 Registry (Priority: P3)

Developer 可以列出專案中已安裝的 Skill，以及用關鍵字搜尋 Registry 中有哪些 Skill 可以裝。

**Why this priority**: 有助於發現與管理，但不影響安裝本身。

**Independent Test**: 安裝兩份 Skill（其中一份之後被下架），執行列出與搜尋（含離線），確認內容與 lock 檔、index.json 一致。

**Acceptance Scenarios**:

1. **Given** 專案安裝了兩份 Skill，**When** 列出，**Then** 顯示每份的名稱、版本、CLI、安裝方式、是否有可用更新、是否已下架、檔案是否被修改或缺少。
2. **Given** Registry 有多份 Skill，**When** 用關鍵字搜尋，**Then** 列出名稱、說明或負責人符合的 Skill，含最新正式版本、支援的 CLI、是否久未更新。
3. **Given** CI 或腳本以機器可讀模式呼叫任一指令，**When** 執行完成，**Then** 取得結構化結果，成功與失敗有不同的結束狀態。
4. **Given** 無法連線且本機沒有快取，**When** 列出，**Then** 仍顯示 lock 檔中的本機狀態並註明無法檢查更新，結束狀態為成功。

---

### Edge Cases

**專案與 lock 檔**

- 目前目錄不在 Git repo 內：拒絕，說明 project 範圍需要 Git repo。在子資料夾中執行時，以 repo 根目錄為準。
- lock 檔不存在：第一次安裝時建立。lock 檔格式損毀或格式版本不認得：停止，不覆寫，提示修復方式。
- 專案沒有 lock 檔或沒有安裝任何 Skill：`list` 顯示空清單、`update`（未指定 Skill）提示沒有已安裝的 Skill，結束狀態皆為成功；指定 Skill 的 `update`／`uninstall` 失敗（未安裝）。
- 移除最後一份 Skill 後：刪除 lock 檔。
- lock 檔記錄的檔案已經被使用者刪除：`list` 標示缺少；`update` 重新安裝缺少的檔案（即使已是最新版也修復）；`uninstall` 視為已刪除，照常完成。
- 同一份 Skill 同時有檔案被修改又有檔案被刪除：依 FR-014 停止（修改優先於缺檔修復）。
- 同一個專案同時執行兩個 SkillHub 指令：會寫入的指令，後啟動的等待一小段時間，仍拿不到就失敗，不可兩個同時寫入 lock 檔。`list`、`search` 只讀取，不受影響。
- lock 檔的內容 MUST 是確定的（固定排序、不含電腦名稱或絕對路徑），讓團隊成員 commit 時不會產生無意義的差異。

**版本選擇**

- 指定的 Skill 或版本不存在：失敗並說明。
- 指定的 CLI 名稱不在支援清單（claude、codex、antigravity）內，或沒有指定 CLI：參數錯誤，立即失敗，不連線。重複指定同一 CLI 視為一次。
- 已安裝的版本被下架：`list` 與 `update` 顯示警告與原因；`update` 依 FR-013 的規則處理，不自動降版。
- 同一 major 內沒有比目前更新的版本、且目前版本未下架：提示已是最新，結束狀態為成功。
- 新版本不再支援某個已安裝的 CLI：更新該 CLI 時略過這些版本，並在結果中提醒。
- Skill 的最低 CLI 版本需求：安裝器不檢查本機 CLI 版本（屬於 F09 doctor），只在結果中顯示需求（見 FR-018a）。

**網路、來源與快取**

- 網路暫時失敗：每次請求在固定秒數內逾時，連線失敗、逾時、伺服器暫時錯誤，以及讀取 index.json 時因 003 替換檔案而短暫找不到，都以退避方式重試固定次數，仍失敗則顯示網路錯誤；實際秒數、次數與可重試的狀況寫入 `contracts/`（RFC-001 §4.6 起點：10 秒、3 次）。
- 下載位置不屬於 index.json 所在的同一個允許 Registry，或任何一次重新導向到允許清單以外或非加密連線：拒絕。
- 無法連線但本機快取有該 Registry 的 index.json：使用快取並顯示快取的時間；`install`、`update` 要用的版本也在快取中時可以進行，仍須通過 sha256 驗證；快取裡沒有就失敗。`search` 沒有快取時失敗。
- 快取中的套件 sha256 驗證失敗：離線時視為完整性錯誤拒絕；能連線時丟棄該快取、重新下載一次，仍不符則完整性錯誤。
- index.json 無法解析、缺少必要欄位或格式版本不支援：拒絕操作並說明，MUST NOT 覆寫本機既有的有效快取。
- lock 檔記錄的來源 Registry 已不在允許清單內：對該 Skill 的 `update` 以來源不被允許拒絕；`list` 標示來源不被允許。

**其他**

- 附帶腳本：一律不執行，只寫入檔案；Codex 備援方式不安裝腳本（見 FR-005）。
- `AGENTS.md` 中這個 Skill 的標記區塊不完整（只有開始或只有結束）或出現多次：停止並指出行號，不修改 `AGENTS.md`。
- `AGENTS.md` 的換行格式（LF／CRLF）與編碼保持使用者原本的樣子，只改這個 Skill 的區塊。
- `AGENTS.md` 不存在或找不到這個 Skill 的區塊：視為缺少（同上方「檔案已經被使用者刪除」的處理）。

## Requirements *(mandatory)*

### Functional Requirements

**安裝**

- **FR-001**: 安裝器 MUST 提供安裝、更新、移除、列出已安裝、搜尋五項功能，以 .NET global tool 發佈，支援 Windows、macOS、Linux。
- **FR-002**: 安裝 MUST 只用於 project 範圍：寫入目前 Git repo 根目錄下各 CLI 讀取 Skill 的位置，位置與 002 `contracts/` 的輸出配置一致。不在 Git repo 內 MUST 拒絕。
- **FR-003**: 安裝 MUST 指定一個或多個 CLI（claude、codex、antigravity）；沒有指定或指定未知的 CLI MUST 視為參數錯誤立即失敗，不連線；重複指定同一 CLI 視為一次。只能裝到 Skill 在該版本宣告支援的 CLI，否則 MUST 失敗並列出支援的 CLI。
- **FR-003a**: 同一份 Skill 已安裝到某個 CLI 時再次安裝到同一 CLI：同版本且檔案完整 MUST 提示已安裝並成功；同版本但有檔案缺少 MUST 補回缺少的檔案；同版本但有檔案被修改 MUST 依 FR-014 停止；不同版本 MUST 失敗並提示改用更新，不改動任何檔案。
- **FR-004**: 版本選擇 MUST 依語意化版本：未指定版本時，選擇支援指定 CLI 的最高「正式、未下架」版本；預發布版本只在明確指定時安裝；已下架版本 MUST 拒絕新安裝並顯示原因。
- **FR-005**: Codex 預設安裝原生 Skill，只寫入原生 Skill 目錄（含腳本），不寫入 `AGENTS.md`。使用者明確選擇備援方式時，MUST 只把 002 產生的標記區塊加入 repo 根目錄的 `AGENTS.md`，不寫入原生 Skill 目錄與腳本；Skill 附帶腳本時 MUST 顯示「備援方式不包含腳本」的警告。只新增、替換或移除該 Skill 的區塊，其他內容 MUST NOT 變動。
- **FR-005b**: 同一份 Skill 的 Codex 已用一種方式安裝，又要以另一種方式安裝時 MUST 失敗並說明；使用者明確要求強制時改用新方式，並 MUST 在同一次操作中移除舊方式的檔案或區塊，兩種方式不可並存。更新 MUST 沿用 lock 檔記錄的安裝方式。
- **FR-005a**: Codex 原生 Skill 與 Antigravity 共用同一份檔案時（見 002 FR-005），同時安裝兩者 MUST NOT 視為衝突，共用檔案只寫一次，lock 檔分別記錄。兩者 MUST 維持同一版本：任何會讓兩者版本不同的安裝或更新 MUST 失敗，並提示一起安裝／更新兩個 CLI 或把 Codex 改用備援方式。刪除共用檔案前（含更新清除舊檔、移除與失敗回復）MUST 確認 lock 檔中沒有其他 CLI 仍在使用，仍在使用的 MUST 保留。
- **FR-006**: 目標位置已存在不是由 SkillHub 安裝（lock 檔沒有記錄）的檔案時 MUST 失敗並列出衝突；只有使用者明確要求強制時才覆蓋。

**完整性與來源（F06）**

- **FR-007**: 安裝器 MUST 只從允許清單內的 Registry 讀取 index.json 與下載套件，只接受加密連線。允許清單 MUST 只能在使用者層級或組織層級（專案以外）設定，SkillHub 預設只允許官方 Registry；專案中的設定最多只能從允許清單中選擇要使用的 Registry，MUST NOT 擴增或覆寫允許清單。
- **FR-007a**: 套件的下載位置 MUST 屬於 index.json 所在的同一個允許 Registry。遇到重新導向時，每一次都 MUST 是加密連線且在允許清單內；官方 Registry 的預設允許清單包含其正式的套件下載網域（實際主機由 Developer 查證後鎖定在 `contracts/`）。重新導向到不同主機時 MUST NOT 帶上任何認證資訊。
- **FR-008**: 每份套件在寫入專案前 MUST 計算 sha256 並與 index.json 比對，不一致 MUST 失敗且不寫入任何檔案。從快取安裝時同樣 MUST 驗證。index.json 無法解析、缺少必要欄位或格式版本不支援時 MUST 拒絕操作，且 MUST NOT 覆寫本機既有的有效快取。
- **FR-008a**: 套件內容 MUST 在寫入前檢查：大小 MUST 與 index.json 記錄一致；解壓縮後的總大小與檔案數 MUST 有上限（數值由 `contracts/` 定義）；每個項目 MUST 位於該 CLI 該 Skill 的輸出範圍內，含 `..`、絕對路徑或符號連結 MUST 拒絕；實際寫入位置（解析符號連結後）MUST 仍在 repo 根目錄內。任一項不符 MUST 視為不完整內容，不寫入任何檔案。
- **FR-009**: 安裝器 MUST NOT 執行附帶腳本，MUST NOT 在 lock 檔、快取、稽核紀錄、畫面輸出、錯誤訊息或機器可讀結果中出現任何 Token 或密碼。存取私人 Registry 時沿用使用者既有的 Git／GitHub 憑證，安裝器不自行保存。

**原子性與 lock 檔**

- **FR-010**: 安裝、更新、移除 MUST 是全有或全無：先在暫存區準備並驗證全部檔案，再一次套用；任一步驟失敗 MUST 回到操作前的狀態（含 lock 檔與 `AGENTS.md`），且不留下暫存檔。一次處理多個 CLI 或多份 Skill 時，以「一份 Skill 的一個 CLI」為一個單位，各自成功或失敗並分別列出；任一失敗則整體結束狀態為失敗。例外：同一份 Skill 的 Codex 原生與 Antigravity 在同一次操作中 MUST 一起成功或一起失敗（FR-005a 的同版本要求）。
- **FR-011**: repo 根目錄的 lock 檔 MUST 記錄 lock 檔格式版本，以及每份已安裝 Skill 的名稱、版本、CLI、安裝方式（原生或 `AGENTS.md` 備援）、來源 Registry、套件 sha256、安裝的每個檔案相對路徑與 sha256、安裝時新建的資料夾、安裝時間（ISO 8601，含時區）。備援方式記錄的是該 Skill 區塊內容的 sha256（不是整份 `AGENTS.md`），以及 `AGENTS.md` 是否由 SkillHub 建立。內容 MUST 依固定順序排列，使用 UTF-8（無 BOM）與 LF 換行，路徑一律用 `/`，不含絕對路徑與電腦名稱。
- **FR-012**: 同一個專案同時只能有一個 SkillHub 指令寫入；拿不到寫入權的指令 MUST 在等待逾時後失敗，不改動任何檔案。只讀取的指令（列出、搜尋）不受此限制。

**更新與移除**

- **FR-013**: 更新 MUST 可指定 Skill 與一個或多個 CLI；未指定 Skill 時更新 lock 檔中全部 Skill，未指定 CLI 時更新該 Skill 已安裝的全部 CLI；指定的 Skill 或 CLI 沒有安裝 MUST 失敗且不改動任何檔案。版本選擇（只考慮支援該 CLI 的版本）：
  - 使用者明確指定版本時（升版、降版或預發布版），依 FR-004 驗證後安裝該版本。
  - 目前版本未下架：只在同一 major 內選擇比目前版本高的最高「正式、未下架」版本；沒有時提示已是最新，結果為成功。目前是預發布版時同樣只升到更高的正式版，不降版，也不自動換到另一個預發布版本。
  - 目前版本已下架：顯示警告與下架原因；同一 major 內有比目前版本高的正式、未下架版本就升級；沒有時 MUST NOT 自動降版、MUST NOT 提示已是最新，該 Skill 結果為失敗，並提示可指定版本、跨 major 更新或移除。
  - 跨 major MUST 由使用者明確選擇，並在有新 major 時提示。
  - 更新後新版本不再包含的舊檔案 MUST 刪除（受 FR-005a 保護）。
- **FR-014**: 更新與移除前 MUST 以 lock 檔的 sha256 檢查已安裝檔案（備援方式只檢查該 Skill 的區塊，區塊外的內容不算修改）；有被修改的檔案時 MUST 停止並列出，不做任何變動；使用者明確要求強制時才繼續。只移除共用檔案的其中一個 CLI 時（不改動磁碟上的檔案）不需檢查；加裝同版本的另一個 CLI 而共用檔案已被修改時 MUST 停止，強制時才覆寫。
- **FR-015**: 移除 MUST 可指定一個或多個 CLI，未指定時移除該 Skill 已安裝的全部 CLI。移除 MUST 只刪除 lock 檔記錄的檔案（受 FR-005a 保護）、lock 檔記錄為安裝時新建且因此變空的資料夾，以及 `AGENTS.md` 中該 Skill 的區塊與安裝時加入的分隔空行；`AGENTS.md` 由 SkillHub 建立且移除後沒有任何內容時刪除該檔。完成後從 lock 檔移除該筆記錄；沒有任何記錄時刪除 lock 檔。

**查詢、輸出與紀錄**

- **FR-016**: 列出 MUST 顯示 lock 檔中每份 Skill 的名稱、版本、CLI、安裝方式、檔案是否被修改或缺少；能連線時另外顯示是否有可用更新、是否已下架與原因。無法連線時有快取就依快取顯示並註明快取時間，沒有快取就只顯示本機狀態並註明無法檢查更新，兩者結束狀態都是成功。
- **FR-017**: 搜尋 MUST 以關鍵字比對 index.json 中 Skill 的名稱、說明與負責人（不分大小寫）；沒有關鍵字時列出全部。每份 Skill 顯示一個代表版本（最新正式、未下架版本；只有預發布版本時顯示最新預發布版本並標示為預發布）、該版本支援的 CLI、是否久未更新。已全部下架的 Skill 不顯示。沒有符合的結果時顯示空清單，結束狀態為成功。
- **FR-018**: 每個指令 MUST 同時提供人看的文字與機器可讀格式，成功與失敗回傳不同結束狀態。錯誤碼沿用 RFC-001 §4.6 保留給 004 的 `SH-E001`–`SH-E006`（不存在、不支援、完整性、來源、衝突、網路）與對應的結束碼 1–6；其他錯誤碼、警告碼與結束碼由 Developer 在 004 自己的 `contracts/` 定義，不得與 001、002、003、006 已用的編號重複；一次操作出現多種錯誤時，結束碼 MUST 依 `contracts/` 定義的固定規則選擇。
- **FR-018a**: 安裝與更新的結果 MUST 顯示 Skill 宣告的最低 CLI 版本需求；安裝器不檢查本機 CLI 版本。
- **FR-019**: 安裝、更新、移除不論成功或失敗（含來源不允許、完整性驗證失敗等拒絕）MUST 寫入本機稽核紀錄（時間、指令、Skill、更新前後版本、CLI、結果與錯誤碼、套件 sha256），位置在使用者層級，不寫進專案。稽核紀錄無法寫入時 MUST 顯示警告，不回復已完成的操作。
- **FR-020**: 已下載並驗證通過的套件與最近一次的 index.json MUST 依來源 Registry 分開保存在使用者層級的快取中；無法連線時 MUST 改用快取並顯示快取時間（見 Edge Cases）。查詢已安裝 Skill 的更新時 MUST 以 lock 檔記錄的來源 Registry 為準。

### Key Entities

- **Registry 來源（Registry Source）**：index.json 的位置與允許清單（只能在使用者或組織層級設定）。
- **安裝請求（Install Request）**：Skill 名稱、版本（可選）、一個或多個 CLI、Codex 安裝方式、是否強制。
- **Lock 檔（Lock File）**：專案中已安裝 Skill 的唯一紀錄，見 FR-011。
- **安裝單位（Installation）**：某份 Skill 的某個版本安裝到某個 CLI 的檔案集合；Codex 原生與 Antigravity 的安裝單位可以共用檔案。
- **快取（Cache）**：使用者層級、依來源 Registry 分開保存的已驗證套件與 index.json。
- **稽核紀錄（Audit Log）**：使用者層級的操作紀錄，見 FR-019。

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 3 份種子 Skill 測試樣本發佈到測試 Registry 後，安裝到各自宣告的 CLI（含 Codex 原生與備援兩種方式、Codex 原生與 Antigravity 同時安裝）100% 成功，安裝後的檔案與 002 快照逐位元相同。
- **SC-002**: User Story 2 的 8 種失敗情境，以及 Skill 不存在、網路逾時、非 Git repo、寫入鎖等待逾時、lock 檔損毀、index.json 損毀或格式版本不支援、`AGENTS.md` 區塊損毀、更新或移除時檔案被修改，100% 失敗並回傳對應錯誤碼，專案中沒有任何新增或變動的檔案（操作前後比對雜湊）。
- **SC-003**: 安裝後再移除，專案回到安裝前狀態（使用者自己的檔案與 `AGENTS.md` 其他內容逐位元相同，SkillHub 建立的資料夾、`AGENTS.md` 與 lock 檔都不留下）；Codex 原生與 Antigravity 同時安裝時，只移除一個保留共用檔案，兩個都移除後回到安裝前狀態。
- **SC-004**: 更新的版本選擇在「同 major 新版、新 major、預發布（已裝預發布有／無更高正式版）、已下架（有更高版本／只剩舊版／整個 major 無可用版本）、已是最新、新版本不支援該 CLI」情境 100% 符合 FR-004／FR-013。
- **SC-005**: 單一 Skill 安裝到一個 CLI，使用本機測試 Registry 或內網時 5 秒內完成（不含 .NET 工具首次啟動）。
- **SC-006**: 在 Windows 與 Linux 安裝同一份 Skill，產生的 lock 檔與安裝檔案逐位元相同（安裝時間欄位除外）。本機只有 Windows 時，Linux 部分由 003 的雙 OS CI 補測，未測時在 qa-report 標示；macOS 沒有測試機時標示「未測」，不阻擋 Go。
- **SC-007**（實機指標，CLI 未安裝時標示「未測」，不阻擋 Go）: 在已安裝對應 CLI 的電腦上，從公開 Registry 安裝種子 Skill 後，Claude Code、Codex CLI 與 Antigravity CLI 都能列出並呼叫該 Skill。
- **SC-008**: 離線時，已快取的版本 100% 能重新安裝且通過 sha256 驗證；快取被竄改時 100% 失敗。
- **SC-009**: 每次安裝、更新、移除（成功或失敗）100% 寫入使用者層級稽核紀錄，專案中與所有輸出都找不到測試用的 Token。
- **SC-010**: `list`、`search` 的結果與 lock 檔、index.json 100% 一致；所有指令的機器可讀輸出 100% 符合 `contracts/` 定義的結構與結束碼。

## Assumptions

- 相依：002 轉換器的輸出配置（各 CLI 的檔案位置與格式）與 003 的 index.json、套件格式都以它們的 `contracts/` 為準；004 不重新定義，也不修改 002、003 已凍結的契約。支援的 CLI 為 claude、codex、antigravity（2026-12-08 使用者決定以 Antigravity CLI 取代 Gemini CLI）；003 `index.schema.json` 中舊的 `gemini` 由 002 的跨功能改名任務處理。
- 官方 Registry 是 GitHub 上的 `blackbryant/skillhub`（公開）；允許清單與 Registry 位置的設定方式（限使用者與組織層級）由 Developer 定義於 `contracts/`。
- user 範圍安裝、`skillhub doctor`（F09）、`skillhub new`（F08）、數位簽章（F12）、Skill 之間的相依（F14）都不在 004 範圍。
- 稽核紀錄只保存在本機；回傳中央屬 Phase 2（RFC-001 §5）。
- lock 檔建議隨專案 commit，讓團隊安裝同一組 Skill；是否 commit 由各專案決定。
- 單一 Skill 安裝 ≤ 5 秒以內網或本機測試 Registry 為準（roadmap §4 非功能需求）。
