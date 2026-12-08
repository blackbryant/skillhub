---
name: pr-check
version: 1.0.0
description: 提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單（格式測試樣本）
owner: "@example-org/dev-team-a"
targets: [claude, codex, antigravity]
min_cli: { claude: "2.0", codex: "0.40", antigravity: "1.2" }
scripts: [scripts/check.ps1]
---
# PR 自檢（格式測試樣本）

這份檔案只用來測試格式，不是正式的 Skill 內容。
