# SkillHub：跨平台 AI Skill 彙整平台

| 項目 | 內容 |
| --- | --- |
| 專案代號 | SkillHub |
| 文件狀態 | Draft v0.1（待三方評審） |
| 負責人 | PM（規格）／Developer（架構）／QA（驗收） |
| 建立日期 | 2026-12-03 |

## 1. 專案目的

團隊已開始用 Claude Code、Codex CLI、Antigravity CLI 輔助 C# / .NET 開發，但提示詞與 Skill 散落在個人電腦，造成：

- **重複造輪子**：同類 Skill（PR 自檢、Gherkin 轉測試）各自維護，品質不一致。
- **無法跨工具共用**：三種 CLI 的指令格式不同，換工具就得重寫。
- **資安無把關**：Skill 可附帶腳本，個人版本未經審查，可能夾帶機密或危險指令。
- **無版本追溯**：出問題時不知道是哪一版 Skill 造成。

**SkillHub 的目的**：建立公司內部的 Skill 單一事實來源（Single Source of Truth），讓團隊「寫一次 SKILL.md，三種 AI CLI 都能一行指令安裝使用」，並內建 PR 審查與 CI 資安閘門。

## 2. 商業目標與成功指標（KPI）

| 指標 | 基準 | 目標（試行 1 個 Sprint 後） |
| --- | --- | --- |
| 共用 Skill 數量 | 0 | ≥ 3 個，三種 CLI 皆可用 |
| 新成員安裝團隊 Skill 時間 | 未知（手動複製） | ≤ 5 分鐘 |
| PR 退件率 | 試行前量測 | 下降 20% |
| 機密外洩事件（Skill 內含 Token／連線字串） | — | 0 件 |

## 3. 範疇

- **In Scope（MVP）**：統一格式、格式轉換器、Git Registry、.NET CLI 安裝器、CI 品質閘門、完整性驗證。
- **Out of Scope（Phase 2）**：Web 目錄頁、使用統計、數位簽章、MCP Server、Skill 相依性管理。

## 4. 文件索引

| 文件 | 說明 |
| --- | --- |
| [roadmap.md](roadmap.md) | 功能清單、MoSCoW / RICE 優先序、User Story 與 Gherkin AC |
| [rfc/RFC-001-skillhub.md](rfc/RFC-001-skillhub.md) | 技術提案（架構、格式規格、CLI 介面、資安、風險、時程） |
