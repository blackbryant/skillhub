# Contract: 004 錯誤碼、警告碼與結束碼

**Feature**: 004-cli-installer | **Owner**: Developer | **Status**: Draft（隨 spec/plan/tasks PR 送三方核准）

## 1. 編號區段

依 spec Clarification（CHK016）與 FR-018：004 的編號只定義在本文件，**不修改** 003 已凍結的共用編號表（`specs/003-registry-ci-gate/contracts/error-codes.md`）。

| 種類 | 004 使用 | 來源 |
| --- | --- | --- |
| 錯誤碼 | `SH-E001`–`SH-E006` | RFC-001 §4.6（003 共用編號表已保留給 004） |
| 錯誤碼 | `SH-E007`–`SH-E019`（本文件新增；`SH-E020`–`SH-E099` 保留給 004 日後使用） | 本文件 |
| 警告碼 | `SH-W001`–`SH-W014`（`SH-W015`–`SH-W099` 保留） | 本文件 |
| 共用碼 | `SH-E190`（參數錯誤）、`SH-E199`（非預期內部錯誤） | 001 定義，002、006 同樣沿用，意義不變 |
| 結束碼 | 1–6（RFC）、7、8、9（本文件新增）、64、70 | |

與其他功能不重複（2026-12-09 依各功能 `contracts/error-codes.md` 核對）：

| 功能 | 已用錯誤碼 | 已用警告碼 | 已用結束碼 |
| --- | --- | --- | --- |
| 001 | `SH-E101`–`SH-E120`、`SH-E190`、`SH-E199` | `SH-W101`–`SH-W103` | 10、64、70 |
| 006 | `SH-E201`–`SH-E209`、`SH-E299` | `SH-W104`–`SH-W105` | 64、69、70 |
| 002 | `SH-E210`–`SH-E219` | `SH-W210`–`SH-W219` | 20、64、70 |
| 003 | `SH-E3xx` | `SH-W3xx` | 30–33、64、70、75 |
| **004** | **`SH-E001`–`SH-E019`**（`SH-E0xx`） | **`SH-W001`–`SH-W014`**（`SH-W0xx`） | **1–9**、64、70 |

- 一經發佈不改號、不重用。新增時往後加號碼。
- 每一筆錯誤都有：碼、訊息、建議；與檔案有關的另有 `files`（相對 repo 根目錄、`/` 分隔）。**任何訊息都不得包含 Token、密碼或含簽章的網址**（轉址網址只顯示主機名稱，FR-009）。

## 2. 錯誤碼

| 碼 | 結束碼 | 觸發條件 | 訊息範例 | 建議範例 | FR |
| --- | --- | --- | --- | --- | --- |
| SH-E001 | 1 | Registry 中沒有這個 Skill；指定的版本不存在；未指定版本且沒有可安裝的正式未下架版本（只有預發布或全部下架） | 找不到 Skill「pr-chek」／pr-check 沒有 9.9.9 版／pr-check 沒有可安裝的正式版本（有預發布 1.4.0-beta.1） | 用 `skillhub search` 確認名稱；或指定版本 `pr-check@1.4.0-beta.1` | FR-004、Edge Cases |
| SH-E002 | 2 | 選定（或指定）的版本不支援某個 `--target`；整份 Skill 沒有任何版本支援 | pr-check 1.2.0 不支援 codex（支援：claude、antigravity） | 改用支援的 CLI | FR-003 |
| SH-E003 | 3 | 套件 sha256 或大小與 index.json 不符；下載超過記錄的大小；index 記錄的套件不存在（404）；套件內容越界或不合規（research R7：`..`、絕對路徑、符號連結、範圍外項目、重複、上限）；寫入位置經過符號連結；離線時快取套件 sha256 不符 | pr-check-1.2.0-claude.zip 完整性驗證失敗：sha256 不符／套件含不允許的項目「../x」 | 不要安裝這個套件，並通知 Registry 管理者 | FR-008、FR-008a |
| SH-E004 | 4 | 選用的 Registry 不在允許清單；index 或套件網址不是 `https`、不在該 Registry 的允許主機或套件前綴之下；任一次轉址到不允許的主機或非加密連線；轉址超過 5 次；lock 檔記錄的來源已不在允許清單（update）；組織或使用者設定檔無效（install／update／search，不退回預設值） | 來源不被允許：release-assets.example.net 不在 Registry「official」的允許清單 | 由使用者或組織層級設定加入 Registry（專案設定不能加入） | FR-007、FR-007a、Edge Cases |
| SH-E005 | 5 | 目標位置已有 lock 檔沒有記錄的檔案（列出全部衝突檔案）；沒有 `--force` | 3 個檔案已存在且不是由 SkillHub 安裝：.claude/skills/pr-check/SKILL.md … | 移走這些檔案，或加 `--force` 覆蓋 | FR-006 |
| SH-E006 | 6 | 連線失敗、逾時、5xx、429（index 另含 404）重試 3 次後仍失敗，且快取不能替代 | 無法連線 Registry「official」：逾時（已重試 3 次） | 檢查網路後重新執行；已快取的版本可離線安裝 | Edge Cases、FR-020 |
| SH-E007 | 1 | 指定的版本已下架（install、update 指定版本） | pr-check 1.3.0 已下架：腳本會刪除錯誤的暫存資料夾，請改用 1.3.1 | 安裝其他版本 | FR-004 |
| SH-E008 | 7 | `install` 時這個 CLI 已安裝同一 Skill 的另一個版本 | pr-check 已安裝 1.2.0 到 claude | 改用 `skillhub update pr-check@1.3.0 --target claude` | FR-003a |
| SH-E009 | 7 | 操作會讓同一 Skill 的 codex（原生）與 antigravity 版本不同；或同時更新兩者時沒有兩者都支援的版本 | codex 與 antigravity 共用 .agents/skills/pr-check/，必須同版本（codex 1.2.0，要求 antigravity 1.3.0） | 一起指定 `--target codex,antigravity`，或把 codex 改用 `--codex-mode agents-md` | FR-005a |
| SH-E010 | 5 | codex 已用一種方式安裝，又要求另一種方式；沒有 `--force` | pr-check 已用原生方式安裝到 codex | 加 `--force` 改用新方式（舊方式的檔案或區塊會被移除） | FR-005b |
| SH-E011 | 5 | update、uninstall、install（同版本補檔或加裝共用檔案的 CLI）時，SkillHub 安裝的檔案或 `AGENTS.md` 區塊被修改；沒有 `--force` | 2 個檔案在安裝後被修改：.claude/skills/pr-check/SKILL.md … | 備份修改後加 `--force` | FR-014 |
| SH-E012 | 7 | update、uninstall 指定的 Skill 沒有安裝，或指定的 CLI 沒有安裝這份 Skill | pr-check 沒有安裝到 codex（已安裝：claude） | 用 `skillhub list` 查看已安裝的 Skill | FR-013、FR-015（QA recheck 提醒 3） |
| SH-E013 | 7 | update：目前版本已下架，同 major 沒有更高的正式未下架版本 | pr-check 1.3.0 已下架（原因…），1.x 沒有可升級的未下架版本 | 指定版本（`pr-check@1.2.0`）、加 `--major` 升到 2.0.0，或移除 | FR-013 |
| SH-E014 | 8 | 目前目錄不在 Git repo 內 | 不在 Git repo 內；project 範圍安裝需要 Git repo | 到專案的 repo 中執行 | FR-002 |
| SH-E015 | 8 | lock 檔無法解析、不符合結構、`lockVersion` 主版號不支援、違反不變條件 | skillhub.lock.json 第 12 行無法解析 | 從版本控制還原 lock 檔（`git checkout -- skillhub.lock.json`）；或刪除 lock 檔與已安裝的檔案後重新安裝 | Edge Cases |
| SH-E016 | 8 | `AGENTS.md` 中這個 Skill 的區塊只有開始或結束標記、順序相反、出現多次；`AGENTS.md` 不是 UTF-8 | AGENTS.md 中 pr-check 的區塊不完整：第 40 行有開始標記，找不到結束標記 | 手動修正或刪除第 40 行起的區塊後重新執行 | Edge Cases |
| SH-E017 | 3 | index.json（下載或快取）無法解析、缺少必要欄位、型別錯誤、`schemaVersion` 主版號不支援 | Registry「official」的 index.json 格式版本 2.0 不支援 | 更新 SkillHub 安裝器；或通知 Registry 管理者 | FR-008 |
| SH-E018 | 9 | 等待寫入鎖 10 秒仍拿不到 | 這個專案正在執行另一個 SkillHub 指令 | 等另一個指令結束後重新執行 | FR-012 |
| SH-E019 | 9 | 套用變更時 I/O 失敗（權限、磁碟已滿、檔案被鎖定），已復原 | 無法寫入 .claude/skills/pr-check/SKILL.md（沒有權限），已恢復到操作前的狀態 | 確認寫入權限後重新執行 | FR-010 |
| SH-E190 | 64 | 參數錯誤：未知指令或選項、`install` 沒有 `--target`、未知的 CLI（含 `gemini`）、`--scope user`、`--codex-mode` 用在不含 codex 時、版本格式錯誤、`list`／`search` 加了寫入用的選項、`--registry` 用在 `update`／`uninstall`／`list` | 必須至少指定一個 --target（claude、codex、antigravity） | 見用法說明 | FR-003 |
| SH-E199 | 70 | 非預期內部錯誤（訊息不含例外細節；細節只在 `--verbose` 的 stderr 日誌） | 發生非預期的錯誤 | 加 `--verbose` 重新執行並回報 | — |

- SH-E190 在連線與讀取 lock 檔之前檢查，沒有任何副作用（Edge Cases「不連線」）。
- **頂層錯誤**（QA F7）：發生在任何「(Skill, CLI) 單位」成立之前、或影響整個指令的錯誤，放在 JSON 頂層 `errors[]`，`results`（install、update、uninstall）為空陣列：
  - SH-E004：Registry 選擇或設定無效（install、update、search）。
  - SH-E001：install 時 Registry 中沒有這個 Skill（版本層級的 SH-E001 屬於各單位）。
  - SH-E006、SH-E017：install、search 取得 index 失敗（install 只用一個 Registry，所有單位都無法進行）。update 依每份 Skill 的來源分別取得 index，所以 update 的 SH-E004／SH-E006／SH-E017 放在受影響的各單位。
  - SH-E012：update、uninstall 指定的 Skill 或 CLI 沒有安裝（整個指令不改動任何檔案；未帶 `--target` 時沒有可填的 `cli`）。
  - SH-E014、SH-E015、SH-E018、SH-E199：整個指令停止。
- 其餘錯誤放在各單位 `results[].errors`，該單位 `action: "failed"`。
- SH-E016 只讓涉及 `AGENTS.md` 備援的單位失敗；其他單位照常。

## 3. 結束碼

| 結束碼 | 意義 |
| --- | --- |
| 0 | 全部成功（可有警告）；含「已是最新」「已安裝」「沒有已安裝的 Skill」「搜尋沒有結果」「list 離線」 |
| 1 | 不存在（SH-E001、SH-E007） |
| 2 | 不支援（SH-E002） |
| 3 | 完整性（SH-E003、SH-E017） |
| 4 | 來源不允許（SH-E004） |
| 5 | 衝突，可用 `--force` 處理（SH-E005、SH-E010、SH-E011） |
| 6 | 網路（SH-E006） |
| 7 | 目前的安裝狀態不允許這個操作（SH-E008、SH-E009、SH-E012、SH-E013） |
| 8 | 專案狀態錯誤：非 Git repo、lock 檔、`AGENTS.md` 損毀（SH-E014、SH-E015、SH-E016） |
| 9 | 寫入鎖逾時或寫入失敗已復原（SH-E018、SH-E019） |
| 64 | 參數錯誤（SH-E190），沒有執行任何操作 |
| 70 | 非預期內部錯誤（SH-E199） |

**一次操作有多種錯誤時的固定規則**（FR-018）：取所有失敗中**優先順序最高**的結束碼：

`70` ＞ `4` ＞ `3` ＞ `9` ＞ `8` ＞ `5` ＞ `7` ＞ `2` ＞ `1` ＞ `6`

理由：來源與完整性是資安問題，最先讓 CI 看到；網路問題可以重試，放最後（與 003「`gate` 同時有 SH-E312 與其他失敗時回內容問題」相同的取向）。`64` 一定單獨出現（解析參數時就停止）。

## 4. 警告碼

| 碼 | 觸發條件 | 訊息範例 | FR |
| --- | --- | --- | --- |
| SH-W001 | codex 以 `agents-md` 方式安裝或更新，Skill 有附帶腳本 | 備援方式不包含腳本（scripts/check.ps1 不會安裝） | FR-005 |
| SH-W002 | update：有更高 major 的正式未下架版本，但沒有 `--major` | pr-check 2.0.0 是新的 major 版本，加 `--major` 才會升級 | FR-013 |
| SH-W003 | 已安裝的版本已下架（list、update；update 有可升級版本時仍顯示） | pr-check 1.3.0 已下架：<原因> | FR-013、FR-016 |
| SH-W004 | 無法連線，改用快取的 index.json | 無法連線 Registry「official」，使用 2026-12-08T10:00:00+08:00 的快取 | FR-020 |
| SH-W005 | list：無法連線且沒有快取 | 無法檢查更新（無法連線且沒有快取） | FR-016 |
| SH-W006 | 稽核紀錄寫入失敗（操作已完成，不回復） | 無法寫入稽核紀錄 ~/.skillhub/audit/audit-2026-12.jsonl | FR-019 |
| SH-W007 | 專案設定 `.skillhub/config.json` 含 `registry` 以外的鍵（例如試圖加入允許清單），已忽略 | 專案設定中的「registries」不生效：允許清單只能在使用者或組織層級設定 | FR-007、US2-AS7 |
| SH-W008 | update：較新的版本不支援要更新的 CLI，已略過 | pr-check 1.4.0 不支援 codex，已略過 | Edge Cases |
| SH-W009 | 快取的套件 sha256 不符，已丟棄並重新下載（能連線時） | 快取的 pr-check-1.2.0-claude.zip 已損毀，已重新下載 | Edge Cases |
| SH-W010 | 因 `--force` 覆蓋、刪除或改變的檔案（逐一列出） | 已用 --force 覆蓋 .claude/skills/pr-check/SKILL.md | FR-006、FR-014、FR-005b |
| SH-W011 | Skill 宣告的最低 CLI 版本（安裝器不檢查本機版本，只提醒） | claude 需要 2.0 以上 | FR-018a |
| SH-W012 | 發現上次中斷的操作，已依日誌復原 | 上次的操作沒有完成，已恢復 3 個檔案 | FR-010 |
| SH-W013 | lock 檔記錄的來源 Registry 已不在允許清單（list） | pr-check 的來源已不在允許清單，無法更新 | Edge Cases |
| SH-W014 | list：組織或使用者設定無效，無法判斷允許清單，不檢查更新（本機狀態照常顯示） | 使用者設定 ~/.skillhub/config.json 無效（registries[0].indexUrl 不是 https），不檢查更新 | FR-007、FR-016 |

- 警告不改變結束碼。
- `list` 中的「已修改／缺少」「有可用更新」是狀態欄位，不是警告。
