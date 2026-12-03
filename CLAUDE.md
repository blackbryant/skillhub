# SkillHub — AI Agent 共用規則

> 本檔內容與 `CLAUDE.md`、`GEMINI.md` 相同，三種 AI CLI 各讀一份。修改時三份一起改。

## 1. 先確認你的角色

開始任何工作前，依序：
1. 讀工作目錄下的 `ROLE.local.md`（不進版控，每個 worktree 一份），確認你是 **pm**、**developer** 或 **qa**。
   - 找不到這個檔案：停下來，詢問使用者你的角色，不要自行假設。
2. 讀 `ROLE.local.md` 指向的職務說明檔。
3. 讀 `.specify/memory/constitution.md`，它是本專案最高規則。

## 2. 開發流程（spec-kit SDD）

| # | 指令（Claude / Codex: `speckit-xxx` skill；Gemini: `/speckit.xxx`） | 誰執行 |
| --- | --- | --- |
| 1 | `speckit-specify` 寫規格 | pm |
| 2 | `speckit-clarify` 澄清 | pm |
| 3 | `speckit-checklist` 需求品質檢查 | qa |
| 4 | `speckit-plan` 技術計畫 | developer |
| 5 | `speckit-tasks` 任務拆解 | developer |
| 6 | `speckit-analyze` 一致性分析 | qa |
| 7 | `speckit-implement` 實作 | developer |
| 8 | `speckit-verify` 驗收與 QA 報告（團隊自訂） | qa |

使用者叫你執行不屬於你角色的步驟時，先提醒負責角色是誰，使用者確認後才執行。

## 3. 檔案位置

- 產品目的、KPI、範疇：`docs/product.md`
- 功能清單與優先序（F01–F14）：`docs/roadmap.md`
- 原始技術提案（作為 `speckit-plan` 的參考輸入）：`docs/rfc/RFC-001-skillhub.md`
- 每個功能：`specs/NNN-<slug>/`（spec、plan、tasks、checklists、qa-report 都在這裡）
- 程式碼：`src/`；測試：`tests/unit`、`tests/integration`（developer）、`tests/acceptance`、`tests/e2e`（qa）

## 4. 只改你負責的檔案

依 constitution 第 II 條。需要別人的檔案改動時，寫在你的回覆或 PR 意見中，不要直接改。

## 5. 回報（LINE / herdr）

任務完成後，依你的角色把結果寫到 `ROLE.local.md` 指定的 `.herdr-line/` 目錄（格式沿用既有回報：結論／已完成／阻塞點／下一步）。
長任務（可能超過 30 分鐘）要在中途主動推播進度到 LINE（`/callback` 是 LINE webhook，agent 不能用）：

```bash
TOK=$(cat "<ROLE.local.md 指定的 .herdr-line 目錄>/.notify-token")
# Windows 上中文直接放在命令列會變亂碼：先把 JSON 用 UTF-8 寫成檔案，再用 --data-binary @檔案 送出
# n.json 內容：{"role":"<你的角色>","text":"<進度，一兩句>"}，或 {"role":"<你的角色>","file":"<md 檔絕對路徑>"}
curl -s -X POST http://127.0.0.1:8787/notify -H "X-Notify-Token: $TOK"   -H "Content-Type: application/json" --data-binary @n.json
```

每完成一道 SDD 關卡（或交棒給下一個角色）時推播一次。LINE 橋接任務逾時後才寫好的結果檔，橋接程式仍會補送。

