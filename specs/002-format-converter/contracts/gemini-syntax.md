# Contract: Gemini 指令檔特殊語法的處理

**Feature**: 002-format-converter | **Owner**: Developer（清單變更需安全負責人核准） | **Status**: Draft

- 來源：Gemini CLI 官方文件 <https://geminicli.com/docs/cli/custom-commands/>（Last updated: Apr 30, 2026；查證 2026-12-07，research R4）。
- 範圍：只檢查會成為 `prompt` 的**指令內容**（`description` 不經過語法處理）。只有轉換目標包含 `gemini` 時檢查；只轉 claude／codex 不受影響（US1-AS6）。
- 比對以「行」為單位，行號＝來源 `SKILL.md` 的行號（與 001 相同：從 1 起算，BOM 不算一行；指令內容第 1 行＝結尾 `---` 的下一行）。同一行多處命中只列一次。
- 不分辨 Markdown 程式碼區塊或註解：Gemini 不區分，寧可誤擋。

| 語法 | Gemini 的行為 | 比對方式（序數、區分大小寫） | 002 的處理 | 碼 |
| --- | --- | --- | --- | --- |
| `!{...}` | 執行 shell 指令，以輸出取代 | 子字串 `!{` | **拒絕轉換**：列出所有行號，這份 Skill 的所有輸出都不寫入 | SH-E212 |
| `@{...}` | 把檔案或資料夾內容注入 prompt | 子字串 `@{` | 原樣保留＋警告（一則，列出所有行號） | SH-W212 |
| `{{args}}` | 以使用者輸入的參數取代 | 子字串 `{{args}}` | 原樣保留＋警告（一則，列出所有行號） | SH-W211 |

- 官方文件中沒有其他會執行指令的語法或鍵。Gemini CLI 文件新增會執行指令的語法時，Developer 更新本表與 `GeminiSyntaxScannerTests`，PR 需安全負責人核准。
- 沒有 `{{args}}` 時，使用者輸入的參數會被附加到 prompt 結尾——這是 Gemini 的預設行為，不警告。
- 安全提醒（給 PM／安全負責人，research R4）：`@{...}` 的處理順序先於 `!{...}`。文件沒有說明被注入的檔案內容中的 `!{...}` 是否還會執行。PM 已裁示 `@{...}` 為警告；如安全負責人認為風險不可接受，可改為拒絕（只要改本表與對應碼，程式結構不變）。
