---
name: claude-placeholders
version: 1.0.0
description: 指令內容含有 Claude Code 會替換的參數與變數
owner: "@example-org/dev-team-a"
targets: [claude, codex, antigravity]
arguments: [issue]
allowed-tools: Bash(git status:*) Read
---
# 處理議題

使用者輸入：$ARGUMENTS
第一個參數：$1
價格寫成 \$1.00 不會被替換。
腳本位置：${CLAUDE_SKILL_DIR}/scripts
議題編號：$issue
複數名稱 $issues 不是參數。
