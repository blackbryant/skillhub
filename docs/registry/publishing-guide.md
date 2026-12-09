# SkillHub 發佈指南

**對象**：Skill 作者、Skill 負責團隊、安全負責人、Registry 管理者
**依據**：003-registry-ci-gate（FR-024）。錯誤碼定義見 [error-codes.md](../../specs/003-registry-ci-gate/contracts/error-codes.md)，檔案格式見 [registry-files.md](../../specs/003-registry-ci-gate/contracts/registry-files.md)。
**狀態**：Developer 起草，待 PM 審核。

> 文中的團隊名稱（`@example-org/...`）是佔位名稱，正式啟用時會換成實際的 GitHub 團隊。

## 1. 整體流程

```text
寫好 Skill → 送 PR → 自動檢查（gate）＋負責團隊審查 → 合併到 main
          → 在 main 上打 tag <name>@<version> → 自動發佈（registry-publish）→ index.json 更新
```

- Skill 只能經 PR 進入 main，不能直接 push。
- 發佈只看 tag：合併不等於發佈，打 tag 才會發佈。
- 已發佈的版本不能覆蓋、不能刪除。要修正就發佈新版本；有問題的版本走「下架」（§6）。

## 2. 送 PR

### 2.1 放在哪裡

每份 Skill 一個資料夾，放在 `skills/` 底下，資料夾根目錄有 `SKILL.md`：

```text
skills/
  pr-check/
    SKILL.md
    scripts/check.ps1
    skillhub-exceptions.yml   ← 只有需要危險指令例外時才有（§4）
```

- 資料夾名稱不必等於 Skill 的 `name`，但建議相同，比較好找。
- `name` 在整個 Registry 中必須唯一。
- `owner` 必須是核准團隊之一（`registry/policy/approved-teams.txt`）。
- `SKILL.md` 的格式（欄位、版本、腳本宣告）依 [001 Skill 格式](../../specs/001-skill-format/contracts/skill-format.md)。

### 2.2 送出前先在本機檢查

```powershell
# 格式（001）
dotnet run --project src/SkillHub.Cli -c Release -- validate skills/pr-check

# 與 CI 相同的品質閘門（003），需要先 commit
gitleaks dir skills --redact=100 --report-format json --report-path gitleaks.json --exit-code 0
dotnet run --project src/SkillHub.Registry.Cli -c Release -- gate --repo . --base origin/main --head HEAD --secrets-report gitleaks.json
```

結束碼 `0`：通過；`30`：有檢查失敗；`75`：外部服務（npm、NuGet、GitHub）暫時連不上，稍後重跑。

### 2.3 PR 需要什麼才能合併

| 條件 | 說明 |
| --- | --- |
| 必要檢查全綠 | `gate`（Skill 品質閘門）、`secrets`（機密掃描）、`build-test (ubuntu-latest)`、`build-test (windows-latest)` |
| CODEOWNERS 核准 | Skill 資料夾由 `owner` 團隊核准 |
| 安全負責人核准 | PR 動到以下檔案時：例外清單 `skillhub-exceptions.yml`、`registry/policy/`、`registry/deprecations.json`、`.gitleaks.toml`、`.gitleaksignore`、`.github/workflows/`、`.github/rulesets/`（gate 會以 SH-W305 提醒） |

gate 的結果會出現在三個地方：PR 的 Checks 摘要（Markdown）、檔案上的標註、可下載的 `gate-report.json`（保留 90 天）。

## 3. 每項檢查的意義與修正方式

每個錯誤都有：檔案、行號（`0` 表示不適用）、原因、修正建議。**報告中永遠不會出現機密原文。**

### 3.1 錯誤（擋合併）

| 碼 | 檢查 | 意義 | 怎麼修 |
| --- | --- | --- | --- |
| SH-E1xx | `format` | `SKILL.md` 不符合 001 格式（缺欄位、版本格式錯、腳本未宣告…），訊息與 `skillhub validate` 相同 | 依訊息修正 `SKILL.md`，本機用 `skillhub validate` 確認 |
| SH-E301 | `secrets` | 疑似機密（密碼、金鑰、Token）。報告只顯示規則名稱，不顯示內容 | 移除機密，改用假值或環境變數。**已經推上去的機密要視為外洩，請立即撤銷並更換**。確定是假值時，在 `.gitleaksignore` 登記，需安全負責人核准 |
| SH-E302 | `dangerous-commands` | 命中危險指令（下載外部網路、遞迴或強制刪除、動態執行程式碼），而且沒有登記例外 | 能移除就移除；確實需要時登記例外（§4） |
| SH-E303 | `dangerous-commands` | 例外清單 `skillhub-exceptions.yml` 格式錯誤。**格式錯誤時整份例外清單不生效** | 依 §4 的格式修正指出的那一行 |
| SH-E304 | `licenses` | 相依套件的授權不在核准清單（例如 GPL） | 改用核准授權的套件。核准清單：MIT、Apache-2.0、BSD-2-Clause、BSD-3-Clause、ISC、0BSD |
| SH-E305 | `licenses` | 套件存在，但查不到可判讀的 SPDX 授權 | 改用有標示 SPDX 授權的套件版本 |
| SH-E306 | `licenses` | 套件或版本不存在 | 檢查名稱與版本拼字，小心仿冒套件 |
| SH-E307 | `licenses` | 版本不是確定版本（`^1.2.0`、`latest`、網址、git…） | 寫成確定版本，例如 `1.2.0` |
| SH-E308 | `unique-name` | `name` 與另一份 Skill 重複 | 改用不同名稱 |
| SH-E309 | `owner-team` | `owner` 不在核准團隊清單 | 改成核准團隊；新團隊請 Registry 管理者加入清單（需安全負責人核准） |
| SH-E310 | `encoding` | 檔案不是 UTF-8 文字檔（二進位檔、UTF-16…） | 改存為 UTF-8；二進位檔移出 Skill 資料夾 |
| SH-E311 | `source-deletion` | PR 刪除了已有發佈版本的 Skill 來源 | 不要刪除來源；不再使用請走下架（§6） |
| SH-E312 | 需要外部服務的檢查 | npm、NuGet 或 GitHub 暫時連不上，重試 3 次後仍失敗 | 稍後在 PR 上重新執行檢查（Re-run） |
| SH-E313 | 任一檢查 | 檢查本身無法完成（機密掃描報告缺少、政策檔損毀…），為安全起見判定失敗 | 查看 CI 執行紀錄；多半需要 Registry 管理者處理 |
| SH-E314 | `deprecations` | 下架紀錄格式錯誤、原因空白、指向未發佈版本，或刪除／修改了既有紀錄 | 依 §6 修正；下架不可撤銷 |

### 3.2 警告（不擋合併）

| 碼 | 意義 | 該怎麼做 |
| --- | --- | --- |
| SH-W301 | 用到了已登記的例外 | 審查者確認理由；**須安全負責人核准** |
| SH-W302 | 例外清單中有一筆沒有對應任何指令（過期） | 刪掉那一筆 |
| SH-W303 | 已發佈的 Skill 內容有變更，但 `version` 沒變 | 合併後要發佈，先提高 `version` |
| SH-W305 | PR 修改了安全負責人保護的檔案 | 請安全負責人審查 |

## 4. 申請危險指令例外

例外以「整行原文」登記，只對完全相同的那一行有效。

1. 在 Skill 資料夾根目錄（與 `SKILL.md` 同層）建立或修改 `skillhub-exceptions.yml`：

   ```yaml
   exceptions:
     - file: scripts/clean.ps1
       line: "Remove-Item -Recurse -Force $env:TEMP/skillhub-pr-check"
       reason: 清除本 Skill 自己建立的暫存資料夾，路徑固定
   ```

   | 欄位 | 規則 |
   | --- | --- |
   | `file` | 相對 Skill 資料夾的路徑；不可是絕對路徑、不可含 `..` |
   | `line` | 命中那一行的**完整原文**（不含行尾換行），一字不差，前後空白也算 |
   | `reason` | 為什麼必須這樣寫，不可空白 |

2. 送 PR。gate 會顯示 SH-W301「使用例外…須安全負責人核准」，CODEOWNERS 會自動請安全負責人審查。
3. 安全負責人核准後才能合併。

注意：

- 改了那一行的任何字元（包括空白），例外就失效，需要重新登記。
- 同一個檔案裡另外多出一行危險指令，仍然會被擋（SH-E302），例外只涵蓋登記的那一行。
- 清單格式錯誤（缺欄位、重複、不認識的鍵）→ SH-E303，整份不生效。
- 例外清單本身不會被危險指令掃描。

## 5. 打 tag 發佈

### 5.1 步驟

1. 確認要發佈的內容已經合併到 `main`，而且 `SKILL.md` 的 `version` 是新的版本號。
2. 在 main 的那個 commit 上打 tag，名稱是 `<name>@<version>`，必須和 `SKILL.md` 完全一致：

   ```powershell
   git switch main
   git pull
   git tag pr-check@1.3.0
   git push origin pr-check@1.3.0
   ```

3. `registry-publish` workflow 自動執行。結果在 Actions 的執行摘要中：tag、commit、執行者、每個 CLI 套件的 sha256、轉換警告。
4. 成功後幾分鐘內，`registry-index` Release 中的 `index.json` 就會列出新版本，安裝器與網頁會讀到它。

### 5.2 發佈時會再做什麼

- 對 tag 指向的內容**重新跑一次**第 3 節的檢查（機密、危險指令、授權、名稱、負責團隊、編碼、格式）。核准團隊清單等政策若在合併後有變更，以發佈當下為準。
- 用 002 轉換器為 `targets` 中的每個 CLI 打包一個 zip：`<name>-<version>-<cli>.zip`。同一份內容在任何時間、任何作業系統打包，結果位元組都相同。
- 先建立草稿 Release 上傳並驗證，全部成功才公開；失敗時不會留下半套的發佈。

### 5.3 版本規則

- 版本依 [SemVer 2.0.0](https://semver.org/)。預發布版（例如 `2.0.0-rc.1`）會標示為 prerelease。
- 不接受建置資訊（`1.2.0+build.1`）。
- 同一版本只能發佈一次；發佈後發現問題，請修正後發佈下一版（例如 `1.3.1`），必要時下架舊版。
- 已推送的 Skill tag 不能移動或刪除。

### 5.4 發佈失敗時

| 碼 | 原因 | 怎麼處理 |
| --- | --- | --- |
| （略過） | tag 不是 `<name>@<version>` 格式，例如 `v0.2.0` | 不是 Skill 發佈，不需處理 |
| SH-E320 | tag 版本與 `SKILL.md` 的 `version` 不一致 | 已推送的 Skill tag 不能刪除或移動（規則集保護）；修正 `SKILL.md` 的版本後，以新的版本號打 tag |
| SH-E321 | 找不到 `name` 等於 tag 名稱的 Skill | 檢查 tag 拼字 |
| SH-E322 | 版本帶有建置資訊 `+…` | 去掉 `+` 之後的部分 |
| SH-E323 | tag 指向的 commit 不在 main 上 | 先經 PR 合併到 main，再對 main 上的 commit 打 tag |
| SH-E324 | 這個版本已經發佈過 | 提高版本 |
| SH-E325 | 發佈前重新檢查失敗，底下列出各項錯誤 | 依第 3 節修正，提高版本後重新發佈 |
| SH-E326 | 轉換、打包或上傳失敗 | 草稿已清除；在 Actions 重新執行即可，會覆寫草稿 |
| SH-E327 | index.json 寫入衝突或排隊逾時（結束碼 32） | 這次沒有生效，重新執行 workflow |
| SH-E328 | 產生的 index.json 不合法（保護機制） | 通知 Registry 管理者 |
| SH-E329 | 已公開但 index.json 沒寫入，而且自動復原也失敗 | 通知 Registry 管理者：手動把該 Release 改回 draft 後重新發佈 |
| SH-W304 | 轉換警告（例如某個 CLI 不支援附帶腳本） | 照常發佈，警告記錄在發佈紀錄中；必要時調整 Skill |

### 5.5 本機演練

不需要 GitHub，把 Release 與 index.json 寫到本機資料夾：

```powershell
git tag pr-check@1.3.0
gitleaks dir skills --redact=100 --report-format json --report-path gitleaks.json --exit-code 0
dotnet run --project src/SkillHub.Registry.Cli -c Release -- publish --repo . --tag pr-check@1.3.0 --github example-org/skillhub --secrets-report gitleaks.json --dry-run --store ./.registry-store
```

`--skip-secrets` 只能用在 `--dry-run` 本機演練；正式發佈一定會做機密掃描。

## 6. 申請下架

下架是「告訴使用者不要再裝這個版本」：版本仍留在 Registry（已安裝的人可以看到提示、套件也還能下載），但 index.json 會標示 `deprecated` 與原因，安裝器會拒絕新安裝。**下架不可撤銷。**

1. 送 PR 修改 `registry/deprecations.json`，在 `deprecations` 清單**最後面新增**一筆（檔案不存在就建立）：

   ```json
   {
     "schemaVersion": "1.0",
     "deprecations": [
       {
         "name": "pr-check",
         "version": "1.3.0",
         "reason": "腳本會刪除錯誤的暫存資料夾，請改用 1.3.1",
         "deprecatedAt": "2026-12-20T03:00:00Z"
       }
     ]
   }
   ```

   | 欄位 | 規則 |
   | --- | --- |
   | `name`、`version` | 必須是已發佈的版本 |
   | `reason` | 寫給使用者看的原因與替代版本，不可空白 |
   | `deprecatedAt` | UTC 時間，格式 `yyyy-MM-ddTHH:mm:ssZ` |

2. gate 檢查格式（SH-E314）；安全負責人審查核准後合併。
3. 合併到 main 後 `registry-index` 自動重新產生 index.json。

規則：

- 只能新增；既有紀錄不能刪除、不能修改。
- 同一個版本不能下架兩次。
- 要「恢復」一個被下架的版本，請發佈新版本。
- 一份 Skill 的所有版本都下架時，index.json 會標示 `allDeprecated: true`。

## 7. 常見問題

**Q：Skill 很久沒更新會怎樣？**
最近一次發佈（不含已下架版本）超過 180 天，index.json 會標示 `stale: true`，網頁會提醒使用者。每天 00:30（UTC）自動重算。發佈新版本就會恢復。

**Q：檢查說外部服務連不上（SH-E312），一定要等嗎？**
是。授權檢查需要查 npm／NuGet，沒有查完不能判定通過。過一陣子在 PR 上按 Re-run 即可。

**Q：我只改了 README 或程式碼，為什麼也跑 gate？**
gate 對每個 PR 都執行；沒有動到 Skill 時只做 repository 層級的檢查（機密、保護檔），很快就會通過。

**Q：可以把 Skill 換資料夾嗎？**
可以。改名在 git 中是刪除＋新增；若舊資料夾的 Skill 已有發佈版本，SH-E311 會擋下刪除——請先和 Registry 管理者確認。
