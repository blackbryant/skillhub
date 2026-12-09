# Research: 統一 Skill 格式與格式驗證（001-skill-format）

**Date**: 2026-12-03 | **Plan**: [plan.md](./plan.md) | **Spec**: [spec.md](./spec.md)

這份文件記錄 Phase 0 的技術決策。Technical Context 已沒有 `NEEDS CLARIFICATION`。

---

## R1. 格式規則放在哪裡（FR-008「規則只在一個地方維護」）

- **Decision**: 格式規則只寫在 C# 的 `SkillHub.Domain`（`SkillFormatRules`）。本機驗證和 CI 都執行同一支 `skillhub validate` 指令，CI 只是多加 `--ci`。F01 **不**另外產出 `schema/skill.schema.json`。
- **Rationale**: RFC §4.2 原本規劃 JSON Schema。但 JSON Schema 做不到幾條規則：指出 YAML 原始行號（Schema 驗證的是解析後的 JSON，行號已經不見）、腳本路徑解析符號連結後仍要在 Skill 資料夾內、`min_cli` 的鍵必須出現在 `targets` 裡。這些規則一定要寫成程式。如果再維護一份 Schema，就會有兩份規則，直接違反 FR-008。
- **Alternatives considered**:
  - JSON Schema 加 C# 補充規則：規則分散在兩處，SC-003 的一致性要靠人工同步，不採用。
  - 用 C# 規則自動產生 JSON Schema 給編輯器自動完成：有價值，但不在 F01 範圍（YAGNI）。之後若要做，可在 F08 `skillhub new` 或另開功能時處理。

## R2. YAML 解析與行號

- **Decision**: 使用 **YamlDotNet** 的 `RepresentationModel`（`YamlStream` → `YamlMappingNode`）。每個節點的 `Start.Line` 是 1-based，**檔案行號＝YAML 行號＋開頭 `---` 所在行號**（一般是 1）。
- **Rationale**: 要報告「欄位＋行號」，就需要保留位置資訊的節點樹，反序列化成 POCO 會失去行號。YamlDotNet 是 .NET 生態系最常用的 YAML 函式庫。
- **重複鍵**：YamlDotNet 在 `YamlMappingNode` 載入時遇到重複鍵會丟出例外。統一轉成 `SH-E104`（描述資訊語法錯誤），行號取例外的 `Start.Line`。
- **Alternatives considered**: 自己寫 YAML 子集解析器。描述資訊會用到 flow sequence（`[claude, codex]`）、flow mapping（`{ claude: "2.0" }`）、引號字串，自己寫的成本和風險都比較高，不採用。

## R3. 描述資訊區塊（frontmatter）的切割

- **Decision**: 由 `SkillHub.Infrastructure` 的 `FrontmatterSplitter` 逐行掃描：
  1. 去掉 UTF-8 BOM 後，第 1 行必須剛好是 `---`（允許行尾空白和 `\r`）。否則回報 `SH-E103`，欄位為 `（檔案）`，行號 1。
  2. 往下找到第一個剛好是 `---` 的行，當作結尾。找不到就回報 `SH-E103`，欄位為 `（檔案）`，行號 1。
  3. 兩行之間是 YAML。結尾的下一行起是指令內容；指令內容全是空白時回報 `SH-E105`，欄位為 `（指令內容）`，行號＝結尾行＋1。
  4. 只有 `SH-E101`–`SH-E104` 會中止流程。YAML 合法時，`SH-E105` 由欄位規則階段檢查，與其他欄位錯誤一起列出（QA analyze F2）。
- **Rationale**: 規則和 Claude Code、Codex 的 `SKILL.md` 慣例一致，也和 spec 的 Edge Cases 逐條對應。
- **換行**：LF 和 CRLF 都接受（spec Assumptions），行號一律以 `\n` 計算。

## R4. 編碼判定

- **Decision**: 讀入位元組後：
  - 長度 0：`SH-E101`，欄位 `（檔案）`，行號 0。
  - 開頭是 UTF-16/UTF-32 BOM：`SH-E102`，提示改用 UTF-8。
  - 開頭是 UTF-8 BOM：略過 BOM，繼續處理。
  - 用 `new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)` 解碼；遇到 `DecoderFallbackException` 就回報 `SH-E102`，欄位 `（檔案）`，行號 1。
- **Rationale**: 遇到 Big5 或 UTF-16 時，嚴格解碼會失敗，所以能可靠判定「不是 UTF-8」。不需要猜測編碼的套件。

## R5. 腳本路徑檢查（FR-005）

- **Decision**: 由 Application 層的連接埠 `ISkillFileSystem` 提供「檔案是否存在」「是不是資料夾」「解析符號連結後的真實路徑」。Domain 規則只看結果，不碰檔案系統。檢查順序：
  1. 將 `\` 換成 `/`；空字串或只有空白 → `SH-E118`。
  2. 絕對路徑（`/` 開頭、`C:` 這類磁碟代號、`\\` UNC）→ `SH-E118`。
  3. 任一段是 `..` → `SH-E118`。
  4. 用 `Path.GetFullPath(Path.Combine(skillDir, path))` 組出路徑，再逐段用 `FileSystemInfo.ResolveLinkTarget(returnFinalTarget: true)` 解析符號連結。真實路徑不在 Skill 資料夾的真實路徑底下 → `SH-E118`。
  5. 不存在 → `SH-E119`；是資料夾 → `SH-E119`。
- **比較方式**：Windows 和 macOS 用不分大小寫比較，Linux 分大小寫（`OperatingSystem.IsLinux()`）。Skill 資料夾本身也要先解析成真實路徑再比較，避免整個資料夾放在連結底下時誤判。
- **格式驗證 MUST NOT 執行腳本**：程式只呼叫 `File`/`Directory` 的中繼資料 API，不讀取腳本內容，也不啟動任何程序。單元測試會加上檢查。

## R6. 各欄位的比對規則

| 欄位 | 規則（實作用） | 依據 |
| --- | --- | --- |
| `name` | `^[a-z0-9]+(-[a-z0-9]+)*$`，長度 1–64 | FR-002 |
| `version` | semver.org 官方 SemVer 2.0.0 regex（含預發布與建置資訊，不允許 `v` 前綴和前導零） | FR-002 |
| `description` | 去頭尾空白後不可為空；不可含 `\r` 或 `\n`；以 **Unicode code point**（`string.EnumerateRunes()`）計數，1–200 | FR-002 |
| `owner` | `^@[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$`；只有 `@xxx` 而沒有 `/` 時，給「不接受個人帳號」的專屬訊息 | FR-004 |
| `targets` | 必須是 YAML sequence；至少一個元素；值只能是 `claude`、`codex`、`gemini`（區分大小寫）；重複值給警告並去除重複 | FR-002、FR-007 |
| `min_cli` | 必須是 mapping；鍵必須出現在 `targets`；值符合 `^(0|[1-9]\d*)\.(0|[1-9]\d*)(\.(0|[1-9]\d*))?$` | FR-003 |
| `scripts` | 必須是 sequence；空清單視為沒有腳本；重複項目（正規化後比較）給警告 | FR-003、FR-005、FR-007 |

- `description` 的字數採 code point 而不是 UTF-16 code unit，所以中文和 emoji 都算 1 個字。這是對 spec「以 Unicode 字元數計算」的解讀，已寫入 contracts，QA 的錯誤範例集以此為準。
- 數值型別：YAML 的 `version: 1.2` 會被讀成純量字串 `"1.2"`，照樣走 semver 規則並回報 `SH-E112`，不另外回報型別錯誤。

## R7. CLI 參數解析

- **Decision**: 不引入 `System.CommandLine`。F01 只有一個子指令 `validate`，參數 3 個，在 `SkillHub.Cli` 手寫一個小型解析器（約 60 行），並有單元測試。
- **Rationale**: 簡單優先（Constitution V）。等 F04 子指令變多時，再評估是否換成 `System.CommandLine`，屆時記錄在 F04 的 research.md。
- **Alternatives considered**: `System.CommandLine`（MIT）。功能完整，但對一個子指令來說是多一個相依套件，不採用。

## R8. 輸出格式與 CI 呼叫模式（FR-008、FR-011、SC-003）

- **Decision**:
  - 一般模式：預設輸出人看的文字（`--format text`），也可用 `--format json`。
  - CI 呼叫模式：`--ci`，等同 `--format json`、關閉色彩、stdout 只輸出一份 JSON。
  - 兩種模式都呼叫同一個 `ValidateSkillsUseCase`，得到同一個 `ValidationReport`，只在最後的 formatter 分岔。
  - JSON 用內建的 `System.Text.Json`，camelCase，`schemaVersion: "1.0"`。
- **SC-003 的驗證方式**：整合測試用同一組範例，分別以 `--format json` 和 `--ci` 執行，比較兩份 JSON 中除了 `mode` 以外的內容；也比較 text 模式下錯誤的「代碼、欄位、行號」三元組和 JSON 是否一致。

## R9. 結束碼

- **Decision**: `0` 通過（可有警告）、`10` 驗證失敗、`64` 參數錯誤、`70` 非預期內部錯誤。
- **Rationale**: RFC §4.6 已經把 1–6 分給安裝器（F04）。驗證失敗用 10，避免 CI 腳本把格式錯誤誤認成「Skill 不存在」。64、70 沿用 BSD `sysexits.h` 的 `EX_USAGE`、`EX_SOFTWARE` 慣例。

## R10. 錯誤碼編號

- **Decision**: F01 使用 `SH-E1xx`（錯誤）和 `SH-W1xx`（警告），詳見 [contracts/error-codes.md](./contracts/error-codes.md)。`SH-E001`–`SH-E006` 保留給 RFC §4.6 的安裝器。
- **Rationale**: 每個功能一段號碼，日後新增錯誤不會撞號。警告用 `W` 前綴，讓 CI 用 `code` 開頭就能分辨嚴重度。

## R11. 日誌（Constitution IV：Serilog）

- **Decision**: 只有 `SkillHub.Cli` 引用 Serilog，透過自訂的 `StderrSink` 輸出到 **stderr**（不使用 Serilog.Sinks.Console，見 R12）。預設等級 Warning，`--verbose` 改成 Debug。stdout 只放驗證結果，確保 `--ci` 的 JSON 不會混進日誌。Domain 和 Application 不寫日誌。
- **Rationale**: 符合 Constitution IV，同時不污染機器可讀輸出。日誌內容只有路徑與錯誤碼，不輸出 Skill 內文，避免把可能含機密的指令內容寫進 CI 日誌。

## R12. 套件清單（Constitution IV：引入前確認存在、維護中、授權非傳染性）

2026-12-03 以 `dotnet package search <id> --exact-match` 查詢 nuget.org：

| 套件 | 用途 | 查到的最新版本 | 授權 | 判定 |
| --- | --- | --- | --- | --- |
| YamlDotNet | 解析描述資訊並保留行號 | 18.1.0（59 個版本） | MIT | 採用 |
| Serilog | 結構化日誌 | 4.4.1（186 個版本） | Apache-2.0 | 採用（只在 Cli） |
| Serilog.Sinks.Console | 日誌輸出到 stderr | 6.1.1 | Apache-2.0 | **實作時移除**：改用 Cli 內約 10 行的 `StderrSink`（`ILogEventSink`），直接寫到注入的 stderr，方便測試擷取，也少一個相依 |
| xunit | 單元／整合測試 | 2.9.3 | Apache-2.0 | 採用 |
| xunit.runner.visualstudio | 測試執行器 | 4.0.1 | Apache-2.0 | 採用 |
| Microsoft.NET.Test.Sdk | 測試主機 | 18.12.0 | MIT | 採用 |
| coverlet.collector | 覆蓋率（CI 覆蓋率門檻） | 10.1.1 | MIT | 採用 |

- **不採用 FluentAssertions**：v8 起改為商業授權，不符合「授權非傳染性／可免費使用」要求。斷言一律用 xUnit 內建 `Assert`。
- 版本以 `Directory.Packages.props` 集中管理。實作的第一個任務（T003）要實際 `dotnet restore` 確認這些版本都能在 `net8.0` 上還原；若有版本不支援 net8.0，改用支援 net8.0 的最新版本並回寫本表。
- 機密：測試資料和範例只用假值（例如 `@example-org/example-team`），不放任何真實 Token 或連線字串。

## R13. 執行環境與 SDK 鎖定

- **Decision**: repo 根目錄放 `global.json`，指定 SDK `8.0.400`、`rollForward: latestFeature`。所有專案 `TargetFramework=net8.0`。
- **Rationale**: 開發機同時裝了 SDK 8.0.427 和 10.0.403。不鎖定的話會用 SDK 10 建置，和 CI 可能不一致。

## R14. 格式說明文件的位置（FR-010）

- **Decision**: 作者用的格式說明寫在 [contracts/skill-format.md](./contracts/skill-format.md)，完整範例放在 `examples/skill-format/full-example/`（含 `min_cli` 和 `scripts`）。
- **Rationale**: Constitution II 規定 `docs/` 由 PM 負責，Developer 不直接改。是否要在 `docs/` 或 README 加上連結，交由 PM 決定（已寫入 plan.md 的「需他人處理」）。

## R15. 沒加引號的 `owner: @...`

- **問題**：YAML 把 `@` 保留為指示字元，`owner: @example-org/team` 不加引號會造成 YAML 語法錯誤。這會讓 spec US2 情境 1（`owner: @alice` 要回報「必須是 GitHub 團隊」）變成 `SH-E104`，作者看不懂。
- **Decision**: 在交給 YamlDotNet 前，`YamlFieldTreeReader` 先做一個**只針對這一種情況**的前處理：頂層（無縮排）的 `<key>: @...` 行，若值沒有被引號包住，就把值改成單引號字串（內部的 `'` 變成 `''`），同一行內修改，**行號不變**。之後照一般規則驗證，所以 `@alice` 會得到 `SH-E114`。
- **註解與空白**：加引號前先去掉行尾空白；若值中有「空白＋`#`」，從那裡起視為 YAML 註解，保留在引號外面。例：`owner: @org/team  # 主要團隊` → `owner: '@org/team'  # 主要團隊`（QA analyze F3）。
- **Rationale**: 這種寫法在 YAML 本來就是非法的，前處理不會改變任何合法 YAML 的意思；只影響頂層，風險可控。作者說明仍建議加引號。
- **Alternatives considered**: 要求一律加引號、把 `SH-E104` 訊息針對 `@` 特別說明。前者違反 US2 情境 1 的預期，後者一份檔案要修兩次才會看到 `SH-E114`，都不採用。

## R16. 效能（SC-005：單一 Skill 1 秒內）

- **Decision**: 不做 NativeAOT 或 ReadyToRun。.NET 8 主控台程式冷啟動約 0.1–0.3 秒，加上 YAML 解析，單檔驗證遠低於 1 秒。整合測試會量測單檔驗證的耗時，超過 1 秒就失敗。

> **變更註記（2026-12-08）**：支援的 CLI 由 `claude、codex、gemini` 改為 `claude、codex、antigravity`（Gemini CLI 已由 Antigravity CLI 取代；001 spec 規格變更），`gemini` 不保留。本檔以上內容為當時紀錄，不改寫；詳見 `specs/002-format-converter/research.md` R13。
