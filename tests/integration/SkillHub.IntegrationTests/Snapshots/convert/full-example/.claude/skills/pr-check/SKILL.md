---
name: pr-check
version: 1.2.0
description: 提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單
owner: "@example-org/dev-team-a"
targets: [claude, codex, antigravity]
min_cli: { claude: "2.0", codex: "0.40", antigravity: "1.2" }
scripts: [scripts/check.ps1]
---
# PR 自檢

提交 PR 前，請依序執行：
1. `dotnet build`，確認沒有警告。
2. `dotnet test`，確認全部通過。
3. 對照 OWASP Top 10 檢查清單，逐項確認本次變更。
