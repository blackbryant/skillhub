---
name: with-script
version: 1.0.0
description: 附帶腳本的樣本（確認回應不含腳本內容）
owner: "@example-org/dev-team-a"
targets: [claude, codex]
min_cli: { claude: "2.0" }
scripts: [scripts/run.ps1]
---
# 附帶腳本的樣本

腳本只列路徑，不顯示內容，也不執行。
