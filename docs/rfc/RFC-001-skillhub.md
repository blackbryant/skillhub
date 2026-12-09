# RFC-001：SkillHub 跨平台 Skill 平台

| 項目 | 內容 |
| --- | --- |
| 狀態 | Draft（待三方評審） |
| 作者 | PM |
| 審查者 | Developer、QA、Tech Lead |
| 日期 | 2026-12-03 |
| 相關文件 | [product.md](../product.md)、[roadmap.md](../roadmap.md) |

## 1. 摘要

建立公司內部 Skill Registry 與 .NET CLI 安裝器。作者只維護一份 `SKILL.md`，CI 自動轉換為 Claude Code、Codex CLI、Antigravity CLI 的格式（2026-12-08 決議以 Antigravity CLI 取代 Gemini CLI）並發佈；使用者以 `skillhub install <name> --target <cli>` 安裝，安裝時驗證 SHA-256。

## 2. 動機

見 README「專案目的」。核心痛點：Skill 散落、無法跨工具、未經資安審查、無版本追溯。

## 3. 目標與非目標

**目標**
- G1：一份來源格式，三種 CLI 可用。
- G2：install / update / uninstall 一行指令完成。
- G3：所有 Skill 經 PR 審查與 CI 資安掃描，版本可追溯。

**非目標（本 RFC 不處理）**
- Web UI、使用統計、數位簽章、MCP Server、Skill 相依性。
- 對外公開發佈（僅限內部網路）。

## 4. 方案設計

### 4.1 架構

```mermaid
flowchart LR
  A[Skill 作者] -->|PR| B[(skills repo\nGitLab/Azure DevOps)]
  B --> C{CI 品質閘門}
  C -->|失敗| A
  C -->|通過 + CODEOWNERS 核准| D[合併 + tag]
  D --> E[CI 打包：轉換三種格式\n計算 sha256 更新 index.json]
  E --> F[(Artifact / Package Feed)]
  G[使用者] -->|skillhub install| H[SkillHub CLI .NET 8]
  H -->|讀 index.json 下載| F
  H -->|驗證 sha256| H
  H --> I[.claude/skills]
  H --> J[.agents/skills 或 AGENTS.md（Codex）]
  H --> K[.agents/skills（Antigravity，與 Codex 共用）]
```

### 4.2 Repo 結構

```
skills/
  pr-check/
    SKILL.md
    scripts/            # 選用，須經 Code Review
    tests/fixtures/     # QA 基準輸入與預期輸出
  gherkin-to-tests/
  log-redact/
schema/skill.schema.json   # 註：F01 決議不另產出 JSON Schema 規則檔，格式規則只在驗證器 Domain 層維護（見 specs/001-skill-format/research.md R1）
CODEOWNERS
```

### 4.3 SKILL.md 格式

```yaml
---
name: pr-check              # kebab-case，全域唯一
version: 1.2.0              # semver
description: 提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單
owner: dev-team-a           # 必填，對應 CODEOWNERS
targets: [claude, codex, antigravity]
min_cli: { claude: "2.0", codex: "0.40", antigravity: "1.2" }
scripts: [scripts/check.ps1]
---
（Markdown 指令內容）
```

### 4.4 格式轉換規則

| Target | 輸出位置 | 轉換方式 |
| --- | --- | --- |
| claude | `.claude/skills/<name>/SKILL.md` | 原檔複製，保留 scripts |
| codex | `.agents/skills/<name>/SKILL.md`（不支援時 fallback 附加至 `AGENTS.md` 區塊） | 原檔複製；fallback 以 `<!-- skillhub:<name> -->` 標記區塊 |
| antigravity | `.agents/skills/<name>/SKILL.md`（與 codex 共用同一批檔案） | 原檔複製，保留 scripts；詳細規則見 `specs/002-format-converter/contracts/cli-convert.md` |

> 各 CLI 格式變動快，轉換器以快照測試鎖定輸出，CLI 改版時由 QA 重新實測。

### 4.5 CLI 介面

| 指令 | 說明 |
| --- | --- |
| `skillhub search <keyword>` | 搜尋 index.json |
| `skillhub install <name>[@ver] --target <t> [--scope project\|user]` | 安裝 |
| `skillhub update [<name>] [--major]` | 更新，預設不跨 major |
| `skillhub uninstall <name>` | 依 lock 檔移除 |
| `skillhub list` | 列出已安裝 |
| `skillhub doctor` | 檢查 CLI 版本與安裝狀態 |

本機狀態存於 `skillhub.lock.json`（name、version、target、scope、sha256、files[]、installedAt：`DateTimeOffset` ISO 8601）。

### 4.6 錯誤碼

| 碼 | 結束碼 | 說明 |
| --- | --- | --- |
| SH-E001 | 1 | Skill 或版本不存在 |
| SH-E002 | 2 | Target 不支援 |
| SH-E003 | 3 | 完整性驗證失敗 |
| SH-E004 | 4 | 非允許來源 |
| SH-E005 | 5 | 檔案衝突（目標已存在非 SkillHub 管理檔案，需 `--force`） |
| SH-E006 | 6 | 網路逾時（10 秒，重試 3 次，指數退避） |

安裝採「暫存目錄 → 驗證 → 原子搬移」，任何步驟失敗即回滾，不留半套檔案。

## 5. 資安設計

- 合併必須 PR + CODEOWNERS 核准，main 分支保護。
- CI：JSON Schema 驗證、gitleaks、危險指令掃描（`Invoke-WebRequest`、`curl`、`rm -rf`、`Remove-Item -Recurse` 等需白名單）、NuGet/npm 套件存在性與授權檢查。
- 安裝端：registry allowlist、SHA-256 驗證、腳本不自動執行。
- 稽核：安裝／更新寫入本機 log；Phase 2 回傳中央。

## 6. 替代方案

| 方案 | 不採用原因 |
| --- | --- |
| 各工具各自維護 Skill | 三倍維護成本，版本不同步 |
| 直接 git clone / submodule | 無格式轉換、無完整性驗證、更新體驗差 |
| 先做 MCP Server | 三種 CLI 對 MCP prompts 支援不一，風險高，列入 Phase 2 |

## 7. 風險與緩解

| 風險 | 機率 | 影響 | 緩解 |
| --- | --- | --- | --- |
| CLI 格式改版導致轉換失效 | 高 | 中 | 快照測試 + `min_cli` + 每次改版實測 |
| 同一 Skill 在不同 AI 表現不一 | 中 | 中 | QA 建立跨工具回歸基準（tests/fixtures） |
| Skill 無人維護 | 中 | 中 | owner 必填，180 天 stale 標示 |
| 惡意或錯誤腳本 | 低 | 高 | Code Review + CI 掃描 + 不自動執行 |

## 8. WBS 與時程（1 名 Dev）

| # | 工作項目 | 人天 | 相依 |
| --- | --- | --- | --- |
| 1 | SKILL.md Schema + 驗證器 | 2 | — |
| 2 | 格式轉換器 + 快照測試 | 3 | 1 |
| 3 | CLI 安裝器（install/update/uninstall/list/search、lock、回滾） | 5 | 2 |
| 4 | CI 品質閘門與發佈流程 | 3 | 1 |
| 5 | 3 個種子 Skill + 三工具實測 | 3 | 3、4 |
| | **合計** | **16 人天（約 3–4 週）** | |

里程碑：M1 格式與轉換器（W1）→ M2 CLI 可安裝（W2–3）→ M3 CI 與種子 Skill、UAT（W4）。

## 9. 決議事項（2026-12-03 使用者裁示）

1. Registry：**GitHub**（CI 改用 GitHub Actions）。
2. 預設安裝範圍：**project**（隨 repo 版控）。
3. 第一批 Skill：**PR 自檢、Gherkin 轉測試、Log 去識別化**。
4. Codex 不支援 skills 目錄時：**可以** fallback 寫入 `AGENTS.md`（以 `<!-- skillhub:<name> -->` 標記區塊）。
