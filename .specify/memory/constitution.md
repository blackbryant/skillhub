# SkillHub Constitution

> 來源：`project_center/agent.md`（團隊 AI 協作規章）第 1、3、4、6 章，加上 SkillHub 專案特有規則。
> 本文件是 `/speckit-plan` 的「Constitution Check」與 `/speckit-analyze` 的判準；違反 MUST 條款一律視為 CRITICAL。
> 會議節奏、RACI、LINE 溝通等非技術規範留在 `project_center/agent.md`，不放這裡。

## Core Principles

### I. 規格驅動，沒有規格不寫程式（NON-NEGOTIABLE）
- 每個功能 MUST 先有 `specs/NNN-<slug>/spec.md`，且不得殘留 `[NEEDS CLARIFICATION]`，才能進入 `/speckit-plan`。
- `spec.md` 只寫「做什麼、為什麼」：使用者故事、Given/When/Then 驗收情境、FR-xxx、SC-xxx。技術選型、API、資料結構一律寫在 `plan.md`、`data-model.md`、`contracts/`。
- 規格凍結（spec/plan/tasks 的 PR 經 PM、Developer、QA 三方核准合併）後，任何需求變更 MUST 先改 `spec.md` 再重新產生 plan/tasks，禁止直接改程式碼「順便」加需求。

### II. 依檔案劃分責任（Artifact Ownership）
| 產出物 | 負責角色 |
| --- | --- |
| `spec.md`、`docs/` | PM |
| `checklists/`、`qa-report.md`、`tests/acceptance/`、`tests/e2e/` | QA |
| `plan.md`、`research.md`、`data-model.md`、`contracts/`、`quickstart.md`、`tasks.md`、`src/`、`tests/unit/`、`tests/integration/` | Developer |
| `.specify/memory/constitution.md` | 三方共同（Tech Lead 主持） |

- Agent MUST 只修改自己角色負責的檔案；需要改他人檔案時，以 review 意見或 PR comment 提出。
- QA MUST NOT 修改產品程式碼（`src/`）。

### III. 測試先行與同源測試
- `tasks.md` 中每個 User Story 的測試任務 MUST 排在實作任務之前（xUnit）。
- QA 的驗收測試 MUST 由同一份 `spec.md` 驗收情境與 `contracts/` 產生，不得另立一套規格。
- 沒有實際執行過的測試，MUST NOT 在任何報告中寫「通過」。

### IV. 架構與程式規範（C# / .NET）
- .NET 8 LTS；Clean Architecture 分層，依賴方向只能向內（Cli/Api → Application → Domain；Infrastructure 實作 Application 介面）。
- I/O 一律 `async/await`，禁止 `.Result` / `.Wait()`。
- 時間一律 `DateTimeOffset`（ISO 8601）；金額／精度數值用 `decimal`。
- 錯誤以明確錯誤碼回報（本專案為 `SH-Exxx`，定義於 `contracts/`）；結構化日誌（Serilog）。
- 引入 NuGet / npm 套件前 MUST 確認套件真實存在、仍在維護、授權非傳染性，並記錄於 `research.md`。

### V. 簡單優先
- 只做 `spec.md` 要求的範圍（YAGNI）；任何超出 MVP 的抽象層或專案數 MUST 在 `plan.md` 的 Complexity Tracking 表說明理由。

## 資安紅線（Security Constraints）

- MUST NOT 在任何檔案（含 Skill、scripts、測試資料、規格範例）寫入正式環境連線字串、密碼、Token、API Key、憑證或未脫敏個資；範例一律用假值。
- 貼入 AI 的 Log / SQL MUST 先去識別化。
- 僅使用公司核准的企業版 AI 工具。
- SkillHub 特有：安裝器 MUST 驗證 SHA-256 與來源 allowlist；Skill 附帶腳本 MUST NOT 自動執行；CI MUST 含 gitleaks 與危險指令掃描。

## 開發流程與品質閘門（Workflow & Gates）

| # | 步驟 | 指令 | 負責 | 通過條件（閘門） |
| --- | --- | --- | --- | --- |
| 1 | 規格 | `speckit-specify` | PM | spec.md 完成 |
| 2 | 澄清 | `speckit-clarify` | PM（QA 參與） | 無 `[NEEDS CLARIFICATION]` |
| 3 | 需求品質檢查 | `speckit-checklist` | QA | 清單全數通過 = **Definition of Ready** |
| 4 | 技術計畫 | `speckit-plan` | Developer | Constitution Check 通過 |
| 5 | 任務拆解 | `speckit-tasks` | Developer（PM 審估時） | spec/plan/tasks PR 三方核准 = **Spec Freeze** |
| 6 | 一致性分析 | `speckit-analyze` | QA | 無 CRITICAL 問題 |
| 7 | 實作 | `speckit-implement` | Developer | 本地建置 + 單元測試通過；PR 小顆粒、經人工逐行審查 |
| 8 | 驗收 | `speckit-verify`（團隊自訂） | QA | `qa-report.md` 結論為 Go；Critical/High 缺陷 QA 有一票否決權 |

- 合併至 `main` MUST 通過 CI：建置、單元測試、覆蓋率門檻、安全掃描、核心回歸測試。
- 發版 MUST 具備回滾方案；資料或狀態異動須可逆或有補償步驟。

## Governance

- 本 constitution 優先於個人習慣與 AI 預設行為；與 `project_center/agent.md` 衝突時以本文件為準（僅限本專案）。
- 修訂 MUST 經三方同意，於 Sprint Retrospective 提出，並更新版本號（MAJOR：刪改原則；MINOR：新增原則或章節；PATCH：措辭）。
- 每次 `speckit-plan`、`speckit-analyze` 與 Code Review MUST 檢查是否符合本文件。

**Version**: 1.0.0 | **Ratified**: 2026-12-03 | **Last Amended**: 2026-12-03
