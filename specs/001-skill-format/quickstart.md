# Quickstart: 001-skill-format 驗證指南

**Plan**: [plan.md](./plan.md) | **Contracts**: [contracts/](./contracts/)

這份文件說明怎麼證明 F01 從頭到尾能動。實作完成後，Developer 自測和 QA 驗收都可以照著跑。程式碼細節見 tasks.md，這裡不重複。

## 前置條件

- .NET SDK 8.0.4xx（repo 根目錄的 `global.json` 會鎖定）。確認：`dotnet --version` 應顯示 `8.0.4xx`。
- 在 repo 根目錄執行以下指令。範例使用 **Git Bash**（或 Linux/macOS 的 bash）。用 Windows PowerShell 時請照下表替換：

  | bash | PowerShell 5.1 |
  | --- | --- |
  | `echo "exit=$?"` | `"exit=$LASTEXITCODE"` |
  | `cmd > normal.json` | `cmd \| Out-File -Encoding utf8 normal.json`（PowerShell 5.1 的 `>` 會寫成 UTF-16LE，無法逐位元組比對；Out-File 的 utf8 會加 BOM，兩份都加，比對結果不受影響） |
  | `time cmd` | `Measure-Command { cmd } \| Select-Object TotalMilliseconds` |
- Windows 上測試符號連結需要「開發人員模式」或系統管理員權限；沒有時，相關整合測試會標示為略過（Skip），並在測試輸出說明原因。

## 1. 建置與測試

```bash
dotnet build SkillHub.sln -c Release
dotnet test  SkillHub.sln -c Release --collect:"XPlat Code Coverage"
```

**預期**：建置 0 警告 0 錯誤；`SkillHub.UnitTests` 與 `SkillHub.IntegrationTests` 全部通過（Constitution 第 7 步閘門）。

## 2. 種子 Skill 樣本全部通過（US1、SC-001）

```bash
dotnet run --project src/SkillHub.Cli -c Release -- validate tests/integration/SkillHub.IntegrationTests/Fixtures/seed
echo "exit=$?"
```

**預期**：3 份（`pr-check`、`gherkin-to-tests`、`log-redact`）都是 `PASS`，並列出名稱、版本、負責人、支援的 CLI、腳本；`exit=0`。

## 3. 完整範例通過（FR-010）

```bash
dotnet run --project src/SkillHub.Cli -c Release -- validate examples/skill-format/full-example
```

**預期**：`PASS`，`min_cli` 與 `scripts` 都有讀到；`exit=0`。

## 4. 錯誤一次全部列出（US2）

```bash
dotnet run --project src/SkillHub.Cli -c Release -- validate tests/integration/SkillHub.IntegrationTests/Fixtures/invalid/three-errors
echo "exit=$?"
```

**預期**：`FAIL`，一次列出 3 筆錯誤，每筆都有錯誤碼、欄位、行號、原因、建議；`exit=10`。錯誤碼對照 [contracts/error-codes.md](./contracts/error-codes.md)。

其他錯誤範例（`Fixtures/invalid/` 底下，每一類 Edge Case 一個資料夾）可逐一驗證，對照 error-codes.md 的「觸發條件」。

## 5. 一般模式與 CI 模式一致（US3、SC-003）

```bash
dotnet run --project src/SkillHub.Cli -c Release -- validate tests/integration/SkillHub.IntegrationTests/Fixtures --format json > normal.json
dotnet run --project src/SkillHub.Cli -c Release -- validate tests/integration/SkillHub.IntegrationTests/Fixtures --ci          > ci.json
```

**預期**：兩份 JSON 只差 `"mode"` 一個欄位，其他逐位元組相同；兩次的結束碼都是 `10`（Fixtures 內含錯誤範例）。整合測試 `ModeConsistencyTests` 會自動比對。

輸出結構可用 [contracts/validation-result.schema.json](./contracts/validation-result.schema.json) 檢查。

## 6. 參數錯誤

```bash
dotnet run --project src/SkillHub.Cli -c Release -- validate
echo "exit=$?"
```

**預期**：stderr 出現 `SH-E190` 與用法說明，stdout 沒有輸出；`exit=64`。

## 7. 效能（SC-005）

```bash
time dotnet src/SkillHub.Cli/bin/Release/net8.0/skillhub.dll validate examples/skill-format/full-example
```

**預期**：`real` 小於 1 秒（整合測試 `PerformanceTests` 也會量測單檔驗證耗時）。

## 不在本指南範圍

- 在 GitHub PR 上自動執行（003）。
- QA 的驗收測試（`tests/acceptance/`）由 QA 依 spec.md 驗收情境與 contracts/ 產生（Constitution III）。
