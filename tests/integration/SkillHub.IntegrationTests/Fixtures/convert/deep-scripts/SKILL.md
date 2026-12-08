---
name: deep-scripts
version: 1.0.0
description: 多層與特殊的附帶腳本
owner: "@example-org/dev-team-a"
targets: [claude, codex, antigravity]
scripts:
  - scripts\sub\x.sh
  - scripts/sub/x.sh
  - scripts/tool.bin
  - scripts/big5.ps1
---
# 多層腳本

依序執行 scripts/sub/x.sh。
