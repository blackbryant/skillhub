# Contract: `skillhub-registry` 指令（CI 專用）

**Feature**: 003-registry-ci-gate | **Owner**: Developer | **Status**: Draft

`src/SkillHub.Registry.Cli`，組件名稱 `skillhub-registry`。只在 GitHub Actions 與本機演練使用，不發給一般使用者（research R1）。

```text
skillhub-registry gate     --repo <dir> --base <ref> --head <ref> (--secrets-report <file>… | --skip-secrets)
                           [--index <file|url>] [--out <file>] [--summary <file>] [--annotations | --format text|json]
skillhub-registry publish  --repo <dir> --tag <tag> --github <owner/repo> (--secrets-report <file>… | --skip-secrets)
                           [--index-lock-timeout <分鐘>] [--dry-run --store <dir>] [--format text|json]
skillhub-registry index    --repo <dir> (--github <owner/repo> | --store <dir>) [--as-of <yyyy-MM-dd>]
                           [--index-lock-timeout <分鐘>] [--format text|json]
skillhub-registry coverage --threshold <百分比> --assemblies <名稱,名稱> --max-skipped <數量> [--format text|json] <cobertura 或 trx 檔案…>
skillhub-registry --help | --version
```

共通：

- `--verbose`：stderr 日誌改為 Debug。
- `--format text|json`：stdout 輸出格式，預設 `text`。`json` 時 stdout 只有一份 JSON（UTF-8 無 BOM、結尾換行）。
- `--secrets-report` 可給多次；`--skip-secrets` 只供本機演練，與 `--secrets-report` 互斥（同時出現 → SH-E390）。
- `--index-lock-timeout` 單位為分鐘，預設 10（research R6）。`publish` 與 `index` 用同一個名稱。
- 需要 GitHub 的指令從環境變數 `GITHUB_TOKEN` 讀 Token；缺少時 SH-E390／64。Token 不會出現在任何輸出。
- 結束碼見 [error-codes.md](./error-codes.md)。

## `gate`：PR 品質閘門（US1，Phase A）

| 參數 | 說明 |
| --- | --- |
| `--repo` | repo 根目錄（含 `skills/`、`registry/policy/`） |
| `--base`、`--head` | 比較的兩個 git ref。變更清單＝`git diff --name-status --no-renames $(git merge-base base head)..head`（research R11） |
| `--secrets-report` | gitleaks JSON 報告路徑，可給多次（CI 給兩份：PR diff 一份、整個 `skills/` 一份）。命中依路徑歸屬：在受影響 Skill 資料夾內 → 該 Skill 的 `secrets` 檢查；在 `skills/` 以外 → `repository` 區段；在**未受影響**的 Skill 資料夾內且不在 PR diff 中 → 忽略（不是本 PR 造成，也已由當初的 PR 擋下）。兩份報告的同一命中以（檔案、行號、規則）去除重複。**兩個參數都沒給時 `secrets` 檢查判定失敗 SH-E313**（不可預設通過） |
| `--skip-secrets` | 只供本機演練：`secrets` 檢查標為 `skipped`，整體 `passed` 一律為 `false`，結束碼 30 |
| `--index` | 目前的 index.json（檔案或網址），用來判定 SH-E311、SH-W303。讀不到（404、檔案不存在）＝尚無發佈；其他錯誤 → SH-E312 |
| `--out` | 寫出 Gate Report JSON（[gate-report.schema.json](./gate-report.schema.json)） |
| `--summary` | 附加 Markdown 摘要到這個檔案（CI 傳 `$GITHUB_STEP_SUMMARY`） |
| `--annotations` | stdout **只**輸出 GitHub workflow annotations（每個錯誤一行 `::error file=…,line=…,title=<碼>::<訊息>`；警告用 `::warning`），不輸出文字報告；人看的結果請用 `--summary`、機器可讀結果請用 `--out`。訊息中的 `%`、`\r`、`\n` 依 GitHub 規則跳脫。與 `--format` 互斥（同時出現 → SH-E390），避免 JSON 與 annotation 混在 stdout |

**檢查流程**（每個受影響 Skill 各自執行全部檢查，不因前一項失敗而跳過）：

| 順序 | `check` | 內容 | FR |
| --- | --- | --- | --- |
| 1 | `encoding` | Skill 資料夾內所有檔案（排除 `.git`）是否為 UTF-8 文字 | FR-008 |
| 2 | `format` | 001 `ValidateSkillsUseCase`（in-process，與 `skillhub validate --ci` 結果相同） | FR-002 |
| 3 | `owner-team` | `owner` 是否在核准團隊清單；`format` 失敗而讀不到 `owner` 時標為 `skipped`（原因已由 `format` 回報） | FR-007a |
| 4 | `unique-name` | 與 `skills/` 下所有 Skill 比對名稱 | FR-007 |
| 5 | `dangerous-commands` | 所有**通過 `encoding`** 的檔案逐行掃描＋例外比對 | FR-004、FR-005 |
| 6 | `licenses` | 相依宣告檔 → 確定版本 → 查 registry → 授權判定 | FR-006 |
| 7 | `secrets` | 讀 gitleaks 報告，依檔案路徑分配到各 Skill；不屬於任何 Skill 的命中放在 `repository` 區段 | FR-003 |
| 8 | `source-deletion` | 被刪除的 Skill 是否已發佈 | Edge Cases |

**`repository` 區段的檢查**（不屬於任何 Skill）：

| `check` | 何時執行 | 內容 |
| --- | --- | --- |
| `secrets` | 一律 | `skills/` 以外檔案的機密命中 |
| `protected-files` | PR 變更了 FR-005a 保護檔 | SH-W305 提醒需安全負責人核准（警告，不擋） |
| `deprecations` | PR 變更了 `registry/deprecations.json`（Phase B） | contracts/registry-files.md §6 的規則，SH-E314 |

- 整體 `passed`＝所有 Skill 與 `repository` 區段都沒有錯誤，而且沒有 `skipped`。
- `encoding` 失敗的檔案不做危險指令掃描（無法可靠讀取），但該檔已讓 Skill 失敗。
- 沒有任何受影響 Skill 時（例如只改下架紀錄、只改程式碼），`skills` 為空陣列，只執行 `repository` 區段的檢查。

## `publish`：tag 觸發發佈（US2，Phase B）

| 參數 | 說明 |
| --- | --- |
| `--tag` | 推送的 tag。不是 `<name>@<version>` 格式（`name` 符合 001 名稱規則、`version` 符合 SemVer）→ 輸出「略過：不是 Skill tag」，結束碼 0（Edge Cases） |
| `--github` | `owner/repo`，用來呼叫 Releases API |
| `--secrets-report` | gitleaks 對整個 `skills/` 的報告。工具以 tag 的 `name` 找到 Skill 後，只採用該 Skill 資料夾內的命中（資料夾名稱可能不等於 `name`，所以不在 workflow 中定位） |
| `--index-lock-timeout` | 等待 index 寫入鎖的總時間上限，預設 10 分鐘（research R6） |
| `--dry-run --store <dir>` | 本機演練：Release 與 index.json 改寫到 `<dir>`（`FileReleaseStore`、`FileIndexStore`），不需要 GitHub；git 檢查照常對 `--repo` 執行 |

**步驟**（research R4；任何一步失敗就停止，結束碼 31，除非另有說明）：

1. 解析 tag：`+build` → SH-E322。
2. 以 `name` 在 tag 指向的 commit 中找 Skill → SH-E321；版本不一致 → SH-E320。
3. `git merge-base --is-ancestor <tag commit> origin/main` 不成立 → SH-E323。
4. 查 Release：已有公開 Release → SH-E324；有 draft → 記下，步驟 7 覆寫。
5. 對 tag 指向的 commit 的整個 Skill 資料夾重跑 `gate` 的檢查 1–7，也就是 FR-002～FR-008 全部，**含 FR-007a 核准團隊檢查**（FR-012，QA 提醒 1）。機密掃描讀 `--secrets-report`（workflow 先以 gitleaks 掃描整個 `skills/`，工具只取該 Skill 資料夾的命中）；沒有報告 → SH-E313。任一失敗 → SH-E325，並列出各項錯誤。
6. 002 轉換到暫存資料夾 → 每個 `targets` 中的 CLI 打包一個 zip（[registry-files.md](./registry-files.md) §5）→ 計算 sha256。失敗 → SH-E326。轉換警告 → SH-W304。
7. 建立或覆寫 draft Release（`draft: true`、`prerelease` 依版本、`make_latest: false`），上傳所有 zip 與 `release-record.json`；逐一下載比對 sha256。失敗 → 刪除 draft → SH-E326。
8. **index 寫入區段**（concurrency group＋工具內樂觀鎖，research R6）：
   1. 把 Release 改為公開（`draft: false`），`release-record.json` 的 `publishedAt` 在步驟 7 已寫入（本步驟開始前一刻的時間）。
   2. 讀所有公開 Skill Release 的 `release-record.json` 與 main 上的 `registry/deprecations.json`，重新產生 index.json，檢查不變條件（SH-E328）。
   3. 寫入 index.json（替換步驟見 research R18），版本標記不同就從 8.2 重試，最多 3 次 → SH-E327（結束碼 32）。
   4. 8.2–8.3 失敗時補償：Release 改回 draft；補償失敗 → SH-E329。
9. 輸出發佈紀錄：stdout 與 `$GITHUB_STEP_SUMMARY` 列出 tag、commit、執行者（`GITHUB_ACTOR`）、各套件 sha256、轉換警告、結果（FR-021）。

## `index`：重新產生 index.json（US3，Phase B）

用在每日 stale 重算（排程）與下架紀錄合併後（push 到 main 且變更了 `registry/deprecations.json`）。流程等同 `publish` 步驟 8.2–8.3（沒有 8.1、8.4）。

- `--github` 與 `--store` 二選一：`--store <dir>` 為本機演練（`FileReleaseStore`、`FileIndexStore`）。
- `--index-lock-timeout`：同 `publish`。
- `--as-of`：只供測試與演練；CI 不傳，使用當天 UTC 日期。
- `registry-index` Release 不存在時自動建立後寫入（research R18），第一次部署執行一次即產生 `skills: []` 的 index.json。
- 結果與現有 index.json 逐位元組相同時，不寫入，結束碼 0（輸出「index.json 沒有變更」）。

## `coverage`：覆蓋率與略過數（US4，Phase A）

- 輸入：任意數量的 Cobertura XML（`coverage.cobertura.xml`）與 TRX 檔。
- 覆蓋率：只計算 `--assemblies` 列出的組件（`package name`），以「組件＋原始檔路徑＋行號」合併所有報告，同一行任一份有命中即算覆蓋；每個組件各自計算行覆蓋率，任一低於 `--threshold` → 結束碼 33。
- 略過數：TRX 中 `outcome="NotExecuted"` 的測試數加總，大於 `--max-skipped` → 結束碼 33，並列出測試名稱。
- 輸出（text）範例：

```text
SkillHub.Domain       行覆蓋率 91.4%（門檻 80%）  通過
SkillHub.Application  行覆蓋率 84.0%（門檻 80%）  通過
測試：通過 612、失敗 0、略過 0（上限 0）  通過
```

## 給 004、006 的讀取方式

- index.json 網址：`https://github.com/<owner>/<repo>/releases/download/registry-index/index.json`。
- 結構：[index.md](./index.md)、[index.schema.json](./index.schema.json)。
