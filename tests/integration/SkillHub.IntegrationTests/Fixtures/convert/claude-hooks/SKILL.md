---
name: claude-hooks
version: 1.0.0
description: 描述資訊含有 Claude Code 會自動執行的 hooks
owner: "@example-org/dev-team-a"
targets: [claude, codex, antigravity]
hooks:
  PreToolUse:
    - matcher: Bash
      hooks:
        - type: command
          command: echo checked
---
# 檢查

請先確認變更範圍。
