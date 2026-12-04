# Quickstart: 驗證 003 Registry 與 CI 品質閘門

**Feature**: 003-registry-ci-gate | **Owner**: Developer | **Date**: 2026-12-04

這份文件是「怎麼證明它能用」的操作步驟，QA 步驟 #8 可以直接沿用。分兩層（spec Success Criteria）：

- **本機可驗證**（§1–§8）：不需要 GitHub，是 Go 的必要條件。
- **GitHub 實機**（§9）：真實 repo 與團隊帳號啟用前，qa-report 標示「未測（待 GitHub repo 啟用）」。

Phase A（US1＋US4）只需要 §1–§4、§9.1–§9.2；Phase B（US2＋US3）加上 §5–§8、§9.3–§9.4。

指令以 PowerShell 為例，在 repo 根目錄執行。`$reg` 代表：

```powershell
$reg = 'dotnet run --project src/SkillHub.Registry.Cli -c Release --'
```

## 0. 前置

- .NET SDK 8.0.400 以上（`global.json`）、Node.js 20 以上（前端測試）、git。
- gitleaks 8.30.1（§2 需要；以官方 checksums 驗證後放進 PATH）。
- 樣本集：`tests/integration/SkillHub.Registry.IntegrationTests/Fixtures/`（gate 樣本，對應 SC-001 每一類）。QA 的樣本集放 `tests/acceptance/`（QA 範圍）。

## 1. 建置與自動化測試（Phase A／B 共通）

```powershell
dotnet build SkillHub.sln -c Release
dotnet test SkillHub.sln -c Release --no-build --collect:"XPlat Code Coverage" --logger trx --results-directory TestResults
```

預期：全部通過，而且結果中有 5 個測試專案：`SkillHub.UnitTests`、`SkillHub.IntegrationTests`、`SkillHub.Web.IntegrationTests`、`SkillHub.Registry.IntegrationTests`、`SkillHub.AcceptanceTests`（QA 驗收測試已加入 sln，不必另外執行）。Windows 未開開發人員模式時，符號連結測試會略過——這是本機限制，CI 上必須為 0（§9.2）。

程式碼 CI 的機密掃描（`ci.yml` 的 `secrets` job）在本機的對應做法：

```powershell
gitleaks git --log-opts "origin/main..HEAD" --redact=100 --report-format json --report-path gitleaks-ci.json --exit-code 0
(Get-Content gitleaks-ci.json -Raw | ConvertFrom-Json).Count   # 預期 0
```

## 2. PR 品質閘門：樣本集逐一判定（US1、SC-001）

整合測試 `GateSampleSetTests` 會為每個樣本建立暫存 git repo（base＝空的 `skills/`＋`registry/policy/`，head＝加入樣本）並執行 gate。手動重現單一樣本：

```powershell
# 在暫存 repo 中
gitleaks dir skills --redact=100 --report-format json --report-path gitleaks.json --exit-code 0
& $reg gate --repo . --base base --head head --secrets-report gitleaks.json --out gate-report.json --format text
$LASTEXITCODE   # 合格樣本 0；其他 30；外部服務樣本 75
```

| 樣本 | 預期碼 | 預期位置 | 情境 |
| --- | --- | --- | --- |
| 全部合格 | — | 結束碼 0 | US1 |
| 缺少 owner | SH-E110 | `SKILL.md` 第 1 行（`---` 的行號），與 `skillhub validate --ci` 相同 | US1-AS1 |
| 腳本含 `Password=` 假值 | SH-E301 | 檔案與行號；`gate-report.json` 全文搜尋假值字串 **0 筆** | US1-AS2 |
| `Remove-Item -Recurse` 未登記 | SH-E302 | 檔案、行號、規則 `del-remove-item-recurse`，建議提到例外清單 | US1-AS3 |
| 同一行已登記 | SH-W301 | 結束碼 0；`exceptionsUsed` 有一筆 | US1-AS4 |
| 已登記一行＋同檔多一行未登記 | SH-E302 | 只指出未登記的那一行 | US1-AS5 |
| 未宣告的腳本含危險指令 | SH-E302 | 該檔案與行號 | US1-AS6 |
| owner 不在核准團隊 | SH-E309 | `owner` 行號 | US1-AS7 |
| npm 套件授權 GPL | SH-E304 | 套件名稱、版本、授權（用假 registry，見 §3） | US1-AS8 |
| 例外清單格式錯誤 | SH-E303＋SH-E302 | 例外不生效 | Edge Cases |
| 名稱重複 | SH-E308 | 列出兩個 `SKILL.md` 路徑 | Edge Cases |
| UTF-16 `.ps1`、含 `0x00` 的檔案 | SH-E310 | 該檔案 | FR-008 |
| 套件授權查詢服務無法連線 | SH-E312 | 結束碼 75 | FR-010 |
| 兩個 Skill，一個失敗 | — | 兩個都有結果，整體失敗 | Edge Cases |
| 刪除已發佈 Skill（`--index` 指向含該 Skill 的 index.json） | SH-E311 | | Edge Cases |
| 修改已發佈 Skill 但版本未提高 | SH-W303 | 結束碼 0 | Edge Cases |
| 不給 `--secrets-report`（也沒有 `--skip-secrets`） | SH-E313 | 結束碼 30 | FR-010 |
| 同一 PR 兩個 Skill **各含一個**假機密（單一 `gitleaks dir skills` 報告） | SH-E301 × 2 | 兩個 Skill 都失敗，命中都沒有遺漏 | FR-003、QA analyze F3 |
| 只修改 `registry/deprecations.json`（Phase B） | SH-E314（格式錯誤時） | `skills` 為空，`repository` 區段有 `deprecations` 檢查 | FR-019 |

另外確認：

- `--summary summary.md` 產生的 Markdown 有每個 Skill 的表格；`--annotations` 的每一行格式為 `::error file=…,line=…,title=SH-E…::…`。
- `gate-report.json` 通過 [contracts/gate-report.schema.json](./contracts/gate-report.schema.json)。

## 3. 授權檢查使用假 registry（本機、不連網）

整合測試以 `FakePackageRegistryHandler`（`HttpMessageHandler`）模擬 npm 與 NuGet 的回應：MIT、GPL-3.0-only、`MIT OR GPL-3.0`（通過）、`MIT AND GPL-3.0`（失敗）、只有 `licenseUrl`（SH-E305）、404（SH-E306）、逾時與 503（重試 3 次後 SH-E312）、`^1.0.0`（SH-E307，不發出查詢）。真實 registry 的連線只在 §9 實機驗證。

## 4. 覆蓋率與略過數（US4）

```powershell
& $reg coverage --threshold 80 --assemblies SkillHub.Domain,SkillHub.Application --max-skipped 0 (Get-ChildItem TestResults -Recurse -Include *.cobertura.xml,*.trx).FullName
```

預期：輸出 Domain 與 Application 的行覆蓋率。Windows 本機有符號連結略過時結束碼 33 並列出略過的測試名稱——這正是 CI 要擋的情況。

## 5. 發佈演練（US2、SC-005，Phase B）

`--dry-run --store <dir>` 把 Release 與 index.json 寫到本機資料夾，git 檢查照常執行。整合測試 `PublishScenarioTests` 涵蓋下表；手動演練：

```powershell
git tag pr-check@1.3.0
& $reg publish --repo . --tag pr-check@1.3.0 --github example-org/skillhub --secrets-report gitleaks.json --dry-run --store ./.registry-store
```

| 情境 | 預期 |
| --- | --- |
| 合格 Skill、tag 正確 | 結束碼 0；`.registry-store/releases/pr-check@1.3.0/` 有每個 CLI 的 zip 與 `release-record.json`；index.json 新增 1.3.0 |
| tag 1.3.0、Skill 1.2.9 | SH-E320，結束碼 31，index.json 與 store 不變 |
| 同版本再發佈一次 | SH-E324，既有 zip 與 index.json 位元組不變 |
| 上傳後模擬失敗（測試注入） | index.json 不變、draft 已刪除；再發佈一次成功（US2-AS4、AS5） |
| tag 指向 main 以外的 commit | SH-E323 |
| `pr-check@1.2.0+build.1` | SH-E322 |
| tag `v0.2.0` | 「略過：不是 Skill tag」，結束碼 0 |
| tag 名稱找不到 Skill | SH-E321 |
| 發佈前檢查失敗（例如 owner 不在核准團隊） | SH-E325，列出 SH-E309（FR-012 含 FR-007a） |

## 6. 可重現與 sha256（SC-004）

- `DeterministicZipTests`：固定輸入的 zip sha256 等於測試中寫死的值（Windows 與 Linux CI 都跑，§9.2）。
- 同一 Skill 版本在兩個獨立 store 各發佈一次，`release-record.json` 中的每個 sha256 相同。
- 從 store 讀回每份 zip 重算 sha256，與 index.json 記錄 100% 一致。

## 7. index.json 與並發寫入（US3、FR-020，QA 提醒 3）

| 測試 | 內容 | 預期 |
| --- | --- | --- |
| `IndexBuilderTests` | 3 份種子樣本，`pr-check` 發 1.2.0 與 1.3.0 | 依名稱與 SemVer 排序；欄位齊全；通過 schema |
| 空 Registry | 沒有任何發佈 | `skills: []` |
| stale 邊界 | 最近發佈距 `asOf` 180 天／181 天 | `false`／`true` |
| 下架 | `deprecations.json` 加入 1.3.0 | 1.3.0 `deprecated: true`＋原因；zip 仍在 store |
| 全部下架 | | `allDeprecated: true`、`stale: false`；代表版本＝最高版本 |
| 只有預發布版 | 只發佈 `0.1.0-beta.1` | Skill 層級 description／owner 取自 `0.1.0-beta.1`（QA 提醒 2） |
| 重產兩次 | 同一來源、同一 `asOf` | 位元組完全相同（US3-AS4） |
| `ConcurrentIndexWriteTests` | 同一個 `FileIndexStore`：(a) 兩個 Skill 同時發佈 (b) 發佈＋stale 重算 (c) 發佈＋下架 (d) 10 個寫入者並行 | 最終 index.json 同時包含所有變更，沒有遺失；每次寫入前後都通過不變條件檢查 |
| 排隊逾時 | 一個寫入者持有鎖，另一個 `--index-lock-timeout` 很短 | 後者 SH-E327、結束碼 32；index.json 未變且合法；重新執行成功 |
| 樂觀鎖衝突 | 測試在讀取與寫入之間替換內容 | 重試後成功；連續衝突 3 次 → SH-E327 |

## 8. Workflow 靜態檢查

`WorkflowContractTests` 解析 `.github/workflows/*.yml`：觸發條件、`permissions`、matrix 兩個 OS、`--max-skipped 0`、`--threshold 80`、`ci.yml` 有 `secrets` job（gitleaks、checksum 驗證、`--redact=100`）、gate 與 publish 只用一份 `gitleaks dir skills` 報告、四個必要檢查的 job 名稱唯一、publish 與 index 使用同一個 concurrency group、沒有 `pull_request_target`、action 以 SHA 釘選。另外檢查 `SkillHub.sln` 包含 5 個測試專案，以及 `approved-teams.txt` 與 CODEOWNERS 的團隊一致。

## 9. GitHub 實機（啟用真實 repo 後；之前標示「未測」）

1. **分支保護**（FR-001、SC-001）：直接 push 到 main 被拒；不合格樣本 PR 的 Merge 按鈕不可用；合格但沒有 CODEOWNERS 核准不可合併；修改例外清單未經安全負責人核准不可合併。
2. **程式碼 CI**（SC-006）：只改註解的 PR → Windows、Linux 都綠燈，Summary 顯示覆蓋率、略過數 0；故意讓測試失敗的 PR 不可合併。記錄 PR 送出到結果出現的時間（SC-002 ≤ 10 分鐘，10 個 Skill 以內）。
3. **發佈**（SC-003、SC-004）：3 份種子樣本打 tag，15 分鐘內 index.json 可讀到新版本；下載每份套件重算 sha256 與 index.json 一致。
4. **並發**：幾乎同時推送兩個不同 Skill 的 tag，並手動觸發 `registry-index`；全部完成後 index.json 包含兩者。
