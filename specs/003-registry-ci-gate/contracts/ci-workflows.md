# Contract: GitHub Actions workflows、分支保護與 CODEOWNERS

**Feature**: 003-registry-ci-gate | **Owner**: Developer（所有檔案需安全負責人核准，FR-005a） | **Status**: Draft

本文件定義「要有哪些 workflow、何時觸發、做什麼、必要檢查名稱」。workflow 檔本身在 implement 階段產生；`tests/unit/SkillHub.UnitTests/Workflows/WorkflowContractTests.cs` 以 YAML 解析 workflow 檔，檢查本文件列出的觸發條件、權限、concurrency、必要步驟都存在（本機可驗證的部分）。實際在 GitHub 上的行為屬於「GitHub 實機」驗收層。

## 共通規則

- 所有第三方 action 以**完整 commit SHA** 釘選，註解寫版本號（版本於 implement 時查證並記錄在 research）。
- 頂層 `permissions: {}`，每個 job 只給需要的權限。
- 觸發一律用 `pull_request`，**不用** `pull_request_target`（避免 fork PR 拿到寫入權限執行不可信內容）。
- 不在任何步驟執行 Skill 的附帶腳本（constitution）。
- 不把 Skill 內容或 PR 標題等不可信文字直接放進 `run:` 的 `${{ }}` 運算式（避免指令注入）；一律透過環境變數傳入。

### gitleaks 步驟（§1、§2、§3 共用的寫法）

1. 下載 T006 查證的 gitleaks 版本（Linux x64 tar.gz）與官方 `checksums.txt`，`sha256sum --check --ignore-missing` 通過才解壓縮；不通過 job 失敗。
2. 一律加 `--redact=100 --report-format json --exit-code 0`。`--exit-code 0` 讓「有命中」不算工具錯誤（命中由 job 本身或 `gate` 判定）；gitleaks 因其他原因非 0 結束時 job 失敗。
3. 掃描 Skill 時**一律掃整個 `skills/` 資料夾、只寫一份報告**（`gitleaks dir skills … --report-path gitleaks-skills.json`）。由 `skillhub-registry` 依受影響的 Skill 篩選與歸屬命中，shell 不重寫「找出受影響 Skill 資料夾」的邏輯，也不會因多個 Skill 而互相覆蓋報告（QA analyze F3）。`skills/` 資料夾還不存在時（Phase A 初期）不執行 gitleaks，直接寫出內容為 `[]` 的報告。
4. 所有 gitleaks 掃描都讀 repo 根目錄的 `.gitleaks.toml`（測試假值樣本 `tests/**/Fixtures/secrets/` 的 allowlist 只在這裡設定）。

## 1. `ci.yml`：SkillHub 程式碼 CI（US4，Phase A）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `pull_request`（目標 `main`）、`push`（`main`）；**不設 paths 篩選**（必要檢查被略過時 PR 會一直等待） |
| job `build-test` | `strategy.matrix.os: [ubuntu-latest, windows-latest]`、`fail-fast: false`、`permissions: contents: read`、`timeout-minutes: 30` |
| `build-test` 步驟 | checkout → setup-dotnet（讀 `global.json`）→ setup-node（24）→ `dotnet build SkillHub.sln -c Release` → `dotnet test SkillHub.sln -c Release --no-build --collect:"XPlat Code Coverage" --logger trx --results-directory TestResults` → `npm ci` 與 `npm test`（`src/SkillHub.Web.Client`）→ `skillhub-registry coverage --threshold 80 --assemblies SkillHub.Domain,SkillHub.Application --max-skipped 0 TestResults/**/*.cobertura.xml TestResults/**/*.trx` → 上傳 `TestResults` 為 artifact（`if: always()`） |
| 測試範圍 | `SkillHub.sln` **必須包含所有 .NET 測試專案**：`SkillHub.UnitTests`、`SkillHub.IntegrationTests`、`SkillHub.Web.IntegrationTests`、`SkillHub.Registry.IntegrationTests`，以及 QA 的 `tests/acceptance/SkillHub.AcceptanceTests`（T001 加入 sln，QA analyze F1）。`WorkflowContractTests` 檢查 sln 包含這 5 個測試專案，避免 `dotnet test SkillHub.sln` 靜默漏跑 |
| job `secrets` | `runs-on: ubuntu-latest`、`permissions: contents: read`；checkout（`fetch-depth: 0`）→ gitleaks（見共用寫法）掃描本次變更的 commit：`pull_request` 時 `gitleaks git --log-opts "$BASE_SHA..$HEAD_SHA"`，`push` 時 `"$BEFORE_SHA..$AFTER_SHA"`（新分支第一次 push 的 `before` 為全 0 時，改掃整個 repo `gitleaks dir .`）→ 報告有任何命中就失敗，`$GITHUB_STEP_SUMMARY` 只列檔案、行號、規則（FR-022、constitution 資安紅線，QA analyze F2） |
| 結果呈現 | 每個 OS 的通過、失敗、略過數與覆蓋率寫到 `$GITHUB_STEP_SUMMARY`（US4-AS1） |
| 失敗條件 | 建置失敗、任何測試失敗、覆蓋率 < 80%、略過 > 0（FR-022、FR-023）；`secrets` job 有命中 |

## 2. `registry-gate.yml`：PR 品質閘門（US1，Phase A）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `pull_request`（目標 `main`），不設 paths 篩選 |
| job `gate` | `permissions: contents: read`；checkout（`fetch-depth: 0`）→ gitleaks（見共用寫法）產生兩份報告：`gitleaks git --log-opts "$BASE_SHA..$HEAD_SHA" … --report-path gitleaks-diff.json`（PR 所有變更檔案，FR-003）與 `gitleaks dir skills … --report-path gitleaks-skills.json`（受影響 Skill 的完整內容）→ `dotnet build src/SkillHub.Registry.Cli -c Release` → `skillhub-registry gate --repo . --base "$BASE_SHA" --head "$HEAD_SHA" --secrets-report gitleaks-diff.json --secrets-report gitleaks-skills.json --index <index 網址> --out gate-report.json --summary "$GITHUB_STEP_SUMMARY" --annotations` → 上傳 `gate-report.json`（`if: always()`，保留 90 天） |
| 失敗條件 | `gate` 結束碼不是 0 |

- `BASE_SHA`／`HEAD_SHA` 以 `env:` 取自 `github.event.pull_request.base.sha`／`head.sha`。
- 機密掃描在 `gate` job 內執行，結果併入 Gate Report（每個 Skill 的 `secrets` 檢查與 `repository` 區段）。整個 repo 的 PR 機密掃描另由 `ci.yml` 的 `secrets` job 負責並列為必要檢查（§5）；兩者會掃到同一個 PR diff，這是刻意的：`ci / secrets` 保護所有 PR，`gate` 需要把命中對應到 Skill。

## 3. `registry-publish.yml`：tag 發佈（US2，Phase B）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `push.tags: ['*@*']`。非 Skill 格式的 tag（例如 `v0.2.0`）不觸發；符合 `*@*` 但不是合法 `<name>@<version>` 時工具輸出「略過」並成功結束（Edge Cases） |
| job `publish` | `permissions: contents: write`；`concurrency: { group: skillhub-registry-index, cancel-in-progress: false, queue: max }`（research R6）；`timeout-minutes: 30` |
| 步驟 | checkout（`fetch-depth: 0`，含 `origin/main`）→ gitleaks（見共用寫法，含 checksum 驗證）`gitleaks dir skills … --report-path gitleaks-skills.json`——**不在 shell 中找 Skill 資料夾**：資料夾名稱可能不等於 Skill `name`（FR-011），由工具以 `name` 找到 Skill 後只採用該資料夾的命中 → `dotnet build src/SkillHub.Registry.Cli -c Release` → `skillhub-registry publish --repo . --tag "$TAG" --github "$GITHUB_REPOSITORY" --secrets-report gitleaks-skills.json`（`TAG` 以 `env:` 取自 `github.ref_name`）→ 發佈紀錄寫入 `$GITHUB_STEP_SUMMARY` |

## 4. `registry-index.yml`：重新產生 index.json（US3，Phase B）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `schedule: cron '30 0 * * *'`（每日 00:30 UTC，stale 重算）；`push`（`main`，`paths: registry/deprecations.json`，下架）；`workflow_dispatch` |
| job `index` | `permissions: contents: write`；與 publish **同一個** concurrency group |
| 步驟 | checkout → `dotnet build src/SkillHub.Registry.Cli -c Release` → `skillhub-registry index --repo . --github "$GITHUB_REPOSITORY"`。`registry-index` Release 不存在時由工具自動建立（research R18），所以第一次部署只要手動執行一次 `workflow_dispatch` 就會產生 `skills: []` 的 index.json（FR-017） |

## 5. 分支與 tag 保護（`.github/rulesets/*.json`，FR-001）

管理者在 repo 啟用時以 GitHub 介面匯入。實際 GitHub 行為屬「GitHub 實機」驗收。

**`main.json`**（target: branch `main`）

- `pull_request`：`required_approving_review_count: 1`、`require_code_owner_review: true`、`dismiss_stale_reviews_on_push: true`、`require_last_push_approval: true`。
- `required_status_checks`（`strict_required_status_checks_policy: true`）：`build-test (ubuntu-latest)`、`build-test (windows-latest)`、`secrets`（三者來自 `ci.yml`）、`gate`（來自 `registry-gate.yml`）。四個 job 名稱在所有 workflow 中唯一，必要檢查不會對應到兩個 job。
- `non_fast_forward`（禁止 force push）、`deletion`（禁止刪除）。
- bypass：無。

**`skill-tags.json`**（target: tag `*@*`）

- `update`、`deletion` 禁止（已推送的 Skill tag 不可移動或刪除，配合 FR-014）。
- `creation` 只允許有寫入權限的角色（Registry 管理者、Skill 負責人團隊）。

## 6. CODEOWNERS（GitHub 語法；共同治理檔，修改需三方核准）

在現有內容（改為 GitHub 團隊格式 `@<org>/<team>`）之後**追加**以下規則；GitHub 以最後一條符合的規則為準，所以安全負責人規則放在最後：

```text
# 共同治理與角色檔案：沿用現有規則，@team-pm / @team-dev / @team-qa 改為
# @example-org/team-pm / @example-org/team-dev / @example-org/team-qa

# Skill 來源：每個 Skill 資料夾由它 SKILL.md 的 owner 團隊負責（新增 Skill 時一併加一行）
/skills/                                   @example-org/team-dev
# 3 份種子 Skill（正式內容屬於 005；路徑先預留）
/skills/pr-check/                          @example-org/dev-team-a
/skills/log-redact/                        @example-org/dev-team-b
/skills/gherkin-to-tests/                  @example-org/qa-team

# FR-005a：安全負責人核准
/skills/**/skillhub-exceptions.yml         @example-org/security-owners
/.gitleaks.toml                            @example-org/security-owners
/.gitleaksignore                           @example-org/security-owners
/registry/policy/                          @example-org/security-owners
/registry/deprecations.json                @example-org/security-owners
/.github/workflows/                        @example-org/security-owners
/.github/rulesets/                         @example-org/security-owners
/CODEOWNERS                                @example-org/security-owners @example-org/team-pm @example-org/team-dev @example-org/team-qa
```

**佔位團隊（真實名稱由使用者提供後一次替換，QA analyze F6）**：

| 團隊 | 用途 | 出現在 |
| --- | --- | --- |
| `@example-org/dev-team-a` | Skill 負責人（001 完整範例、`pr-check` 等種子樣本） | `approved-teams.txt`、CODEOWNERS 的 Skill 資料夾行 |
| `@example-org/dev-team-b` | Skill 負責人（`log-redact` 種子樣本） | 同上 |
| `@example-org/qa-team` | Skill 負責人（`gherkin-to-tests` 種子樣本） | 同上 |
| `@example-org/security-owners` | 安全負責人（FR-005a） | CODEOWNERS |
| `@example-org/team-pm`、`team-dev`、`team-qa` | 角色檔案與共同治理（constitution II） | CODEOWNERS |

- **一致性規則**（FR-007a「核准團隊清單與 CODEOWNERS 中使用的團隊一致」）：`approved-teams.txt` 的每個團隊都必須出現在 CODEOWNERS 的某一條 `/skills/<…>/` 資料夾規則；反過來，`/skills/<…>/` 資料夾規則使用的團隊都必須在 `approved-teams.txt`（`/skills/` 這條預設規則與 FR-005a 的安全負責人規則除外）。`WorkflowContractTests` 以檔案比對驗證這條規則。
- 001 完整範例與 3 份種子樣本的 `owner` 都在 `approved-teams.txt` 中，所以發佈演練（SC-003）不會因 SH-E309 失敗。
