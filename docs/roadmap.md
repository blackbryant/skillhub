# SkillHub 功能規劃

## 1. 使用角色

| 角色 | 說明 | 主要需求 |
| --- | --- | --- |
| Skill 使用者 | Dev / QA / PM | 快速搜尋、安裝、更新 Skill |
| Skill 作者（Owner） | 撰寫並維護 Skill 的成員 | 一份格式發佈到三種 CLI，並得到審查回饋 |
| Registry 管理者 | Tech Lead / DevOps | 審核合併、下架有問題的 Skill、稽核 |

## 2. 功能清單與優先序

RICE 計分：Reach（1 個 Sprint 內影響人數）× Impact（0.5–3）× Confidence（%）÷ Effort（人天）。

| ID | 功能 | MoSCoW | R | I | C | E | RICE | 階段 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| F01 | 統一 Skill 格式（SKILL.md + frontmatter）與 JSON Schema 驗證 | Must | 15 | 3 | 90% | 2 | 20.3 | MVP |
| F02 | 格式轉換器（→ Claude / Codex / Antigravity） | Must | 15 | 3 | 70% | 6.75 | 4.7 | MVP（2026-12-08 PM 核准 002 tasks 估時：原 3 人天 → 6.75，含 QA 補齊需求與 gemini→antigravity 跨功能改名；Spec Freeze） |
| F03 | Skill Registry（內部 Git repo + semver tag + index.json） | Must | 15 | 2 | 90% | 6 | 4.5 | MVP（2026-12-04 依 003 plan 重估：原 1 人天 → 6，Phase B 發佈＋index.json） |
| F04 | CLI 安裝器：install / update / uninstall / list / search | Must | 15 | 3 | 80% | 10 | 3.6 | MVP（2026-12-09 使用者核准 004 tasks 估時：F04＋F06 原 6 人天 → 11，增加來自 QA 第 1 輪後明確化的三層允許清單、逐次轉址檢查、交易日誌與中斷復原、AGENTS.md 區塊合併、共用檔參照計數、離線快取；F06 維持 1） |
| F05 | CI 品質閘門：Schema、gitleaks、危險指令、套件授權檢查 | Must | 15 | 3 | 80% | 7 | 5.1 | MVP（2026-12-04 依 003 plan 重估：原 3 人天 → 7，含 PR 閘門與雙 OS 程式碼 CI；增加來自 QA 補上的 lock 檔授權、逐行例外、可重現套件、並發寫入、覆蓋率合併） |
| F06 | 安裝時 SHA-256 完整性驗證、僅允許內部來源 | Must | 15 | 2 | 90% | 1 | 27.0 | MVP |
| F07 | 3 個種子 Skill（PR 自檢、Gherkin 轉測試、Log 去識別化） | Must | 15 | 2 | 80% | 3 | 8.0 | MVP |
| F08 | `skillhub new` 樣板產生器（Skill 作者用） | Should | 5 | 1 | 80% | 1 | 4.0 | MVP+ |
| F09 | `skillhub doctor`：偵測本機 CLI 版本與安裝狀態 | Should | 15 | 1 | 70% | 1 | 10.5 | MVP+ |
| F10 | Web 目錄頁（React；目錄、詳細、線上驗證；版本歷史待 003） | Should | 15 | 2 | 80% | 10.5 | 2.3 | MVP+（2026-12-03 使用者指示提前；Dev 估 10.5 人天，只做目錄畫面約 5.5 人天，PM 已接受） |
| F11 | 使用統計（安裝數、版本分佈） | Could | 3 | 1 | 50% | 3 | 0.5 | Phase 2 |
| F12 | 數位簽章（Sigstore / 內部憑證） | Could | 15 | 2 | 50% | 4 | 3.8 | Phase 2 |
| F13 | MCP Server 提供 Skill 搜尋與載入 | Could | 15 | 2 | 40% | 5 | 2.4 | Phase 2 |
| F14 | Skill 相依性管理 | Won't (now) | — | — | — | — | — | 暫不做 |

## 3. User Story 與驗收條件（MVP）

### US-01 安裝 Skill（F04、F02、F06）
> 身為 Developer，我想用一行指令把團隊 Skill 安裝到我使用的 AI CLI，以免手動複製與改格式。

```gherkin
Feature: 安裝 Skill

  Scenario: 安裝到 Claude Code（project 範圍）
    Given Registry 中存在 skill "pr-check" 版本 "1.2.0"
    And 目前目錄是 Git repo
    When 執行 "skillhub install pr-check --target claude"
    Then 檔案寫入 ".claude/skills/pr-check/SKILL.md"
    And 本機 skillhub.lock.json 記錄 name、version "1.2.0"、target、sha256
    And 結束碼為 0

  Scenario: 安裝到 Antigravity CLI
    When 執行 "skillhub install pr-check --target antigravity"
    Then 檔案寫入 ".agents/skills/pr-check/SKILL.md"（與 Codex 原生共用）
    And 結束碼為 0

  Scenario: 完整性驗證失敗
    Given 下載檔案的 SHA-256 與 index.json 不一致
    When 執行安裝
    Then 不寫入任何檔案
    And 顯示錯誤碼 "SH-E003 Integrity check failed"，結束碼為 3

  Scenario: 非允許來源
    Given 設定的 registry URL 不在 allowlist
    When 執行安裝
    Then 拒絕安裝，錯誤碼 "SH-E004 Untrusted source"，結束碼為 4

  Scenario: Skill 不支援指定 target
    Given "pr-check" 的 frontmatter targets 不含 "codex"
    When 執行 "skillhub install pr-check --target codex"
    Then 錯誤碼 "SH-E002 Target not supported"，結束碼為 2
```

### US-02 更新與移除（F04）
```gherkin
  Scenario: 更新至最新相容版本
    Given 已安裝 "pr-check" 1.2.0，Registry 最新為 1.3.1 與 2.0.0
    When 執行 "skillhub update pr-check"
    Then 安裝 1.3.1（預設不跨 major）
    And 提示 "2.0.0 為 major 版本，請用 --major 升級"

  Scenario: 移除只刪除 SkillHub 管理的檔案
    Given lock 檔記錄 "pr-check" 安裝的檔案清單
    When 執行 "skillhub uninstall pr-check"
    Then 只刪除清單中的檔案，使用者自建檔案不受影響
```

### US-03 發佈 Skill（F01、F05）
> 身為 Skill 作者，我想送出 PR 後自動得到格式與資安檢查結果。

```gherkin
  Scenario: frontmatter 缺少 owner
    Given PR 新增的 SKILL.md 沒有 "owner" 欄位
    When CI 執行 schema 驗證
    Then Pipeline 失敗並指出缺少欄位與行號

  Scenario: Skill 內含機密
    Given scripts/run.ps1 含有連線字串 "Password="
    When CI 執行 gitleaks
    Then Pipeline 失敗，PR 不可合併

  Scenario: 合併後自動發佈
    Given PR 通過 CI 且 CODEOWNERS 核准
    When 合併到 main 並打上 tag "pr-check@1.3.0"
    Then CI 產生三種格式套件、計算 sha256 並更新 index.json
```

## 4. 非功能需求

| 類別 | 要求 |
| --- | --- |
| 平台 | Windows 11 / macOS / Linux；.NET 8 global tool |
| 效能 | 單一 Skill 安裝 ≤ 5 秒（內網） |
| 離線 | 已快取版本可離線重新安裝 |
| 資安 | 不在 Skill 中儲存 Token；Registry 認證沿用 Git 憑證；所有安裝寫入稽核 log |
| 可維護性 | 每個 Skill 必須有 owner；180 天未更新自動標示 stale |

## 5. 拆分為 spec-kit 功能規格

MVP 的 Must 項目依下表各跑一次 `speckit-specify`（PM），把上方對應的 User Story 與 Gherkin AC 當作輸入。第 3 節的 Gherkin 會轉為 `spec.md` 的 Acceptance Scenarios；指令名稱、錯誤碼、檔案路徑屬於介面契約，由 Developer 在 `speckit-plan` 階段移到 `contracts/`。

| 建議順序 | 功能目錄 | 涵蓋 | 對應 US | 相依 |
| --- | --- | --- | --- | --- |
| 1 | `001-skill-format` | F01 | US-03（schema 部分） | — |
| 2 | `002-format-converter` | F02 | US-01（各 target 輸出） | 001 |
| 3 | `003-registry-ci-gate` | F03、F05 | US-03 | 001 |
| 4 | `004-cli-installer` | F04、F06 | US-01、US-02 | 002、003 |
| 5 | `005-seed-skills` | F07 | — | 004 |
| 插隊 | `006-web-ui` | F10（第一版：本機目錄、詳細、線上驗證） | — | 001 |

RFC-001 第 9 節決議已於 2026-12-03 確認（GitHub、project 範圍、三個種子 Skill、Codex fallback 至 AGENTS.md），`speckit-specify` / `speckit-clarify` 直接採用。
