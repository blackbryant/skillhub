# Quickstart: CLI 安裝器驗證指南（004-cli-installer）

**Feature**: 004-cli-installer | **Owner**: Developer

用來證明功能端到端可用的演練步驟。指令語法見 [contracts/cli-installer.md](./contracts/cli-installer.md)，錯誤碼見 [contracts/error-codes.md](./contracts/error-codes.md)。

## 0. 前置條件

- .NET 8 SDK（`global.json`）、Git。
- §1–§6 不需要網路與真實 Registry：整合測試以假的 HTTP handler 提供 index.json 與套件（research R15）。
- §7 需要 003 Phase B 已發佈的 Registry；§8 需要已安裝 Claude Code、Codex CLI、Antigravity CLI。

## 1. 建置與自動化測試

```powershell
dotnet build SkillHub.sln -c Release
dotnet test SkillHub.sln -c Release

# global tool（FR-001，plan「對既有程式的修改」）：打包、安裝到暫存資料夾、執行
dotnet pack src/SkillHub.Cli -c Release -o artifacts/nupkg
dotnet tool install SkillHub.Cli --add-source artifacts/nupkg --tool-path artifacts/tool
artifacts/tool/skillhub --version
```

預期：`SkillHub.UnitTests` 與 `SkillHub.Installer.IntegrationTests` 全部通過；既有 001／002／003／006 測試不受影響；`skillhub --version` 結束碼 0。

## 2. 安裝情境（US1，SC-001）

由 `InstallScenarioTests` 執行，每一列一個測試：

| 情境 | 預期 |
| --- | --- |
| `install pr-check --target claude` | 結束碼 0；`.claude/skills/pr-check/` 與 002 快照逐位元相同；lock 檔符合 [lock-file.md](./contracts/lock-file.md) |
| `--target claude,codex` | 兩筆 `installed` |
| 1.2.0、1.3.0、1.4.0-beta.1，不指定版本 | 安裝 1.3.0；指定 `@1.4.0-beta.1` 安裝預發布 |
| `--target codex --codex-mode agents-md`（有腳本） | 只改 `AGENTS.md`（原有內容不變；不存在時建立）；SH-W001 |
| 再次安裝同版本 | `unchanged`，結束碼 0，檔案時間不變 |
| 已裝 1.2.0，`install @1.3.0` | SH-E008，結束碼 7，專案雜湊不變 |
| `--target codex,antigravity` | `.agents/skills/pr-check/` 只寫一次，lock 檔兩筆 |
| 已裝 codex 1.2.0，`install @1.3.0 --target antigravity` | SH-E009 |

## 3. 拒絕情境（US2、SC-002）

由 `RejectionScenarioTests` 執行。每個情境前後計算整個測試 repo（不含 `.git/`）所有檔案的 sha256，必須相同，且 `.git/skillhub/` 中沒有殘留 `tx-*`：

sha256 不符、大小不符、來源不在允許清單、專案設定試圖加入允許清單（SH-W007＋SH-E004）、轉址到不允許的主機、轉址到 `http`、不支援的 CLI、已下架版本、同名非 SkillHub 檔案（SH-E005）、寫入中途失敗（SH-E019）、套件含 `..`／絕對路徑／符號連結／範圍外項目、Skill 不存在、網路逾時（SH-E006）、非 Git repo（SH-E014）、寫入鎖逾時（SH-E018）、lock 檔損毀（SH-E015）、index.json 損毀或 `schemaVersion: "2.0"`（SH-E017，且快取不被覆寫）、`AGENTS.md` 區塊損毀（SH-E016）、更新或移除時檔案被修改（SH-E011）。

## 4. 更新與移除（US3、SC-003、SC-004）

- `VersionSelectorTests`（單元）：data-model §4 決策表每一列至少一個案例。
- `UpdateScenarioTests`、`UninstallScenarioTests`（整合）：US3-AS1～AS11。
- 「安裝 → 移除」往返：使用者自己的檔案與 `AGENTS.md` 其他內容逐位元相同，`createdDirectories`、SkillHub 建立的 `AGENTS.md`、lock 檔都不留下。含 QA recheck 提醒 1 的情境（A、B 共用 `.claude/skills/`，先移除 A 再移除 B）。

## 5. 查詢與機器可讀輸出（US4、SC-010）

- `list` 兩份 Skill（一份已下架、一份檔案被修改）→ 狀態與 lock 檔一致。
- 離線（假 handler 一律逾時）：有快取 → SH-W004；沒有快取 → SH-W005，結束碼 0。
- `search` 關鍵字比對名稱、說明、負責人；只有預發布的 Skill 顯示預發布；全部下架的不顯示。
- 每個情境都以 `--format json` 再跑一次，輸出以 [installer-result.schema.json](./contracts/installer-result.schema.json) 驗證。

## 6. 離線、稽核與機密（SC-008、SC-009）

- 安裝一次（建立快取）→ 切斷網路 → 移除後重新安裝：成功、通過 sha256；把快取套件改一個位元組 → SH-E003。
- `SKILLHUB_HOME` 指向暫存資料夾，執行全部情境後：`audit/*.jsonl` 每次安裝、更新、移除都有一筆（含失敗）。
- 測試設定假 Token `GH_TOKEN=skillhub-test-token-not-real`（刻意不用 `ghp_` 格式，避免被 gitleaks 誤判）：專案、快取、稽核、stdout、stderr（`--verbose`）中都找不到這個字串；轉址到 `release-assets.githubusercontent.com` 的請求沒有 `Authorization` 標頭。

## 7. 與 003 Registry 端到端（等 003 Phase B）

```powershell
# 用 003 的 FileReleaseStore/FileIndexStore 發佈 3 份種子 Skill 到暫存 Registry 後
skillhub install pr-check --target claude,codex,antigravity
skillhub install log-redact --target claude,antigravity
skillhub install gherkin-to-tests --target claude,codex --codex-mode agents-md
skillhub list --format json
```

預期：SC-001——三份種子 Skill 安裝到各自宣告的 CLI 全部成功（`pr-check`、`gherkin-to-tests` 宣告 claude、codex、antigravity；`log-redact` 只宣告 claude、antigravity），安裝後檔案與 002 快照逐位元相同；`gherkin-to-tests` 以備援方式寫入 `AGENTS.md`（沒有附帶腳本，所以沒有 SH-W001）。另以 `skillhub install log-redact --target codex` 確認 SH-E002（結束碼 2），專案沒有變動。

## 8. 實機（SC-007，未安裝 CLI 時標示「未測」）

在已安裝 Claude Code、Codex CLI、Antigravity CLI 的電腦，從公開 Registry 安裝種子 Skill，確認三個 CLI 都能列出並呼叫該 Skill。

## 9. 效能與跨 OS（SC-005、SC-006）

- `InstallPerformanceTests`：本機假 Registry，單一 Skill 安裝到一個 CLI ≤ 5 秒（量 `CliApp.RunAsync`，不含程序啟動）。
- 雙 OS CI（003 `ci.yml`）執行整合測試：lock 檔（去掉 `installedAt`）與安裝檔案的 sha256 等於寫死的期望值。macOS 沒有測試機時標示「未測」。
