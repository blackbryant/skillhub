# Contract: GitHub Actions workflows、分支保護與 CODEOWNERS

**Feature**: 003-registry-ci-gate | **Owner**: Developer（所有檔案需安全負責人核准，FR-005a） | **Status**: Draft

本文件定義「要有哪些 workflow、何時觸發、做什麼、必要檢查名稱」。workflow 檔本身在 implement 階段產生；`tests/unit/SkillHub.UnitTests/Workflows/WorkflowContractTests.cs` 以 YAML 解析 workflow 檔，檢查本文件列出的觸發條件、權限、concurrency、必要步驟都存在（本機可驗證的部分）。實際在 GitHub 上的行為屬於「GitHub 實機」驗收層。

## 共通規則

- 所有第三方 action 以**完整 commit SHA** 釘選，註解寫版本號（版本於 implement 時查證並記錄在 research）。
- 頂層 `permissions: {}`，每個 job 只給需要的權限。
- 觸發一律用 `pull_request`，**不用** `pull_request_target`（避免 fork PR 拿到寫入權限執行不可信內容）。
- 不在任何步驟執行 Skill 的附帶腳本（constitution）。
- 不把 Skill 內容或 PR 標題等不可信文字直接放進 `run:` 的 `${{ }}` 運算式（避免指令注入）；一律透過環境變數傳入。

## 1. `ci.yml`：SkillHub 程式碼 CI（US4，Phase A）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `pull_request`（目標 `main`）、`push`（`main`）；**不設 paths 篩選**（必要檢查被略過時 PR 會一直等待） |
| job `build-test` | `strategy.matrix.os: [ubuntu-latest, windows-latest]`、`fail-fast: false`、`permissions: contents: read`、`timeout-minutes: 30` |
| 步驟 | checkout → setup-dotnet（讀 `global.json`）→ setup-node（24）→ `dotnet build SkillHub.sln -c Release` → `dotnet test SkillHub.sln -c Release --no-build --collect:"XPlat Code Coverage" --logger trx --results-directory TestResults`（含單元、整合、`tests/acceptance`）→ `npm ci` 與 `npm test`（`src/SkillHub.Web.Client`）→ `skillhub-registry coverage --threshold 80 --assemblies SkillHub.Domain,SkillHub.Application --max-skipped 0 TestResults/**/*.cobertura.xml TestResults/**/*.trx` → 上傳 `TestResults` 為 artifact（`if: always()`） |
| 結果呈現 | 每個 OS 的通過、失敗、略過數與覆蓋率寫到 `$GITHUB_STEP_SUMMARY`（US4-AS1） |
| 失敗條件 | 建置失敗、任何測試失敗、覆蓋率 < 80%、略過 > 0（FR-022、FR-023） |

## 2. `registry-gate.yml`：PR 品質閘門（US1，Phase A）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `pull_request`（目標 `main`），不設 paths 篩選 |
| job `secrets` | `permissions: contents: read`；checkout（`fetch-depth: 0`）→ 下載 gitleaks 並以官方 checksums 驗證 sha256 → `gitleaks git --log-opts "<base>..<head>" --redact=100 --report-format json --report-path gitleaks-diff.json --exit-code 0` → 對每個受影響的 Skill 資料夾 `gitleaks dir <dir> --redact=100 … --report-path gitleaks-skills.json` → 上傳兩份報告 artifact。gitleaks 結束碼除 0 以外一律讓 job 失敗（`--exit-code 0` 表示「有命中」不視為工具錯誤，命中由 gate 判定） |
| job `gate` | `needs: secrets`；`permissions: contents: read`；下載報告 → `dotnet build src/SkillHub.Registry.Cli -c Release` → `skillhub-registry gate --repo . --base ${{ github.event.pull_request.base.sha }} --head ${{ github.event.pull_request.head.sha }} --secrets-report gitleaks-diff.json --secrets-report gitleaks-skills.json --index <index 網址> --out gate-report.json --summary "$GITHUB_STEP_SUMMARY" --annotations` → 上傳 `gate-report.json`（`if: always()`，保留 90 天） |
| 失敗條件 | `gate` 結束碼不是 0 |

（`base.sha`／`head.sha` 是 GitHub 產生的 commit 雜湊，不是不可信文字，可以直接使用。）

## 3. `registry-publish.yml`：tag 發佈（US2，Phase B）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `push.tags: ['*@*']`。非 Skill 格式的 tag（例如 `v0.2.0`）不觸發；符合 `*@*` 但不是合法 `<name>@<version>` 時工具輸出「略過」並成功結束（Edge Cases） |
| job `publish` | `permissions: contents: write`；`concurrency: { group: skillhub-registry-index, cancel-in-progress: false, queue: max }`（research R6）；`timeout-minutes: 30` |
| 步驟 | checkout（`fetch-depth: 0`，含 `origin/main`）→ gitleaks 對該 Skill 資料夾掃描 → `dotnet build` → `skillhub-registry publish --repo . --tag "$TAG" --github "$GITHUB_REPOSITORY" --secrets-report gitleaks-skill.json`（`TAG` 以環境變數傳入）→ 發佈紀錄寫入 `$GITHUB_STEP_SUMMARY` |

## 4. `registry-index.yml`：重新產生 index.json（US3，Phase B）

| 項目 | 內容 |
| --- | --- |
| 觸發 | `schedule: cron '30 0 * * *'`（每日 00:30 UTC，stale 重算）；`push`（`main`，`paths: registry/deprecations.json`，下架）；`workflow_dispatch` |
| job `index` | `permissions: contents: write`；與 publish **同一個** concurrency group |
| 步驟 | checkout → `dotnet build` → `skillhub-registry index --repo . --github "$GITHUB_REPOSITORY"` |

## 5. 分支與 tag 保護（`.github/rulesets/*.json`，FR-001）

管理者在 repo 啟用時以 GitHub 介面匯入。實際 GitHub 行為屬「GitHub 實機」驗收。

**`main.json`**（target: branch `main`）

- `pull_request`：`required_approving_review_count: 1`、`require_code_owner_review: true`、`dismiss_stale_reviews_on_push: true`、`require_last_push_approval: true`。
- `required_status_checks`（`strict_required_status_checks_policy: true`）：`build-test (ubuntu-latest)`、`build-test (windows-latest)`、`secrets`、`gate`。
- `non_fast_forward`（禁止 force push）、`deletion`（禁止刪除）。
- bypass：無。

**`skill-tags.json`**（target: tag `*@*`）

- `update`、`deletion` 禁止（已推送的 Skill tag 不可移動或刪除，配合 FR-014）。
- `creation` 只允許有寫入權限的角色（Registry 管理者、Skill 負責人團隊）。

## 6. CODEOWNERS（GitHub 語法；共同治理檔，修改需三方核准）

在現有內容（改為 GitHub 團隊格式 `@<org>/<team>`）之後**追加**以下規則；GitHub 以最後一條符合的規則為準，所以安全負責人規則放在最後：

```text
# Skill 來源：Skill 負責人團隊（實際團隊由使用者提供）
/skills/                                   @example-org/skill-maintainers

# FR-005a：安全負責人核准
/skills/**/skillhub-exceptions.yml         @example-org/security-owners
/.gitleaks.toml                            @example-org/security-owners
/.gitleaksignore                           @example-org/security-owners
/registry/policy/                          @example-org/security-owners
/registry/deprecations.json                @example-org/security-owners
/.github/workflows/                        @example-org/security-owners
/.github/rulesets/                         @example-org/security-owners
/CODEOWNERS                                @example-org/security-owners @example-org/pm @example-org/dev @example-org/qa
```

- `@example-org/...` 是佔位名稱，使用者提供真實 repo 與團隊後替換（PM 回報中「需要您協助」第 1 點）。
- `approved-teams.txt` 列的團隊必須與這裡使用的團隊一致（FR-007a）。
