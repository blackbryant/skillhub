# Contract: 003 錯誤碼、警告碼與結束碼

**Feature**: 003-registry-ci-gate | **Owner**: Developer | **Status**: Draft（隨 spec/plan/tasks PR 送三方核准）

- 003 專用區段：`SH-E3xx`、`SH-W3xx`（FR-009），不與其他功能重複，見下方共用編號表。
- 一經發佈不改號、不重用。
- 001 的格式錯誤（`SH-E1xx`）原樣出現在 Gate Report 的 `format` 檢查中，不重新編號。
- 每一筆都有：檔案（相對 repo 根目錄，`/` 分隔）、行號（`0`＝不適用）、原因、修正建議。**任何訊息都不得包含機密原文**。

## 共用編號表（所有功能）

各功能的錯誤碼、警告碼與結束碼區段。新功能先在這裡登記區段再定義代碼；002 區段於 2026-12-07 經 PM 同意。

| 功能 | 錯誤碼 | 警告碼 | 結束碼 | 定義 |
| --- | --- | --- | --- | --- |
| 004 安裝器（RFC-001 §4.6） | `SH-E001`–`SH-E006` | — | 1–6 | RFC-001 |
| 001 Skill 格式 | `SH-E1xx` | `SH-W101`–`SH-W103` | 10 | [001 error-codes](../../001-skill-format/contracts/error-codes.md) |
| 006 網頁 | `SH-E201`–`SH-E209`、`SH-E299` | `SH-W104`–`SH-W105` | — | [006 error-codes](../../006-web-ui/contracts/error-codes.md) |
| 002 格式轉換 | `SH-E210`–`SH-E219` | `SH-W210`–`SH-W219` | 20 | 002 contracts/error-codes.md（`002-format-converter` 分支） |
| 003 Registry 與 CI | `SH-E3xx` | `SH-W3xx` | 30–33、64、70、75 | 本文件 |

## PR 品質閘門（`gate`）錯誤

| 碼 | 檢查項目（`check`） | 檔案／行號 | 觸發條件 | 訊息範例 | 建議範例 | FR |
| --- | --- | --- | --- | --- | --- | --- |
| SH-E301 | `secrets` | 命中的檔案與行 | gitleaks 回報命中（含 PR 變更檔與受影響 Skill 整個資料夾） | 疑似機密（規則 `generic-api-key`），內容已隱藏 | 移除機密並改用假值；確定是假值時，在 `.gitleaksignore` 登記並請安全負責人核准 | FR-003 |
| SH-E302 | `dangerous-commands` | 命中的檔案與行 | 命中危險指令，且例外清單沒有完全相同的一筆 | 危險指令「遞迴刪除（`Remove-Item -Recurse`）」未登記在例外清單 | 移除這個指令；確實需要時，把整行原文登記到 `skillhub-exceptions.yml` 並寫明理由，例外需安全負責人核准 | FR-004、FR-005 |
| SH-E303 | `dangerous-commands` | `skillhub-exceptions.yml`／出錯行 | 例外清單 YAML 無法解析、不是清單、缺 `file`／`line`／`reason`、`reason` 空白、`file` 是絕對路徑或含 `..`、重複項目 | 例外清單第 4 行格式錯誤：缺少 reason | 依發佈指南的格式修正；格式錯誤時整份例外清單不生效 | FR-005、Edge Cases |
| SH-E304 | `licenses` | 相依宣告檔／該套件的行 | 授權不在核准清單（含傳染性授權）；`AND` 中任一不在清單；`OR` 中全部不在清單 | npm 套件 `left-pad@1.3.0` 的授權 `GPL-3.0-only` 不在核准清單 | 改用核准授權的套件；核准清單：MIT、Apache-2.0、… | FR-006 |
| SH-E305 | `licenses` | 同上 | registry 有這個套件版本，但沒有可判讀的 SPDX 授權（NuGet 只有 `licenseUrl` 或內嵌檔案；npm `license` 缺少或為 `UNLICENSED`／`SEE LICENSE IN …`） | 查不到 NuGet 套件 `Foo.Bar@2.0.0` 的授權 | 改用有標示 SPDX 授權的套件版本 | FR-006 |
| SH-E306 | `licenses` | 同上 | registry 回 404：套件或版本不存在 | npm 套件 `reqeusts@1.0.0` 不存在 | 確認套件名稱與版本拼字（注意仿冒套件） | FR-006 |
| SH-E307 | `licenses` | 同上 | 版本不是確定版本（範圍、浮動、`latest`、URL、本機路徑、git） | `^1.2.0` 不是確定版本 | 寫成確定的版本，例如 `1.2.0` | FR-006 |
| SH-E308 | `unique-name` | 本 Skill 的 `SKILL.md`／`name` 行號 | `skills/` 下另有 Skill 使用相同 `name` | 名稱「pr-check」與 skills/team-b/pr-check/SKILL.md 重複 | 改用不同名稱；Registry 中的名稱必須全域唯一 | FR-007 |
| SH-E309 | `owner-team` | `SKILL.md`／`owner` 行號 | `owner` 不在 `registry/policy/approved-teams.txt` | 負責人 `@example-org/ghost-team` 不在核准團隊清單 | 改成核准團隊，或請 Registry 管理者把團隊加入清單 | FR-007a |
| SH-E310 | `encoding` | 該檔案／0 | 檔案含 `0x00`，或不是合法 UTF-8 | 檔案不是 UTF-8 文字檔（Registry 不接受二進位檔或 UTF-16 等編碼） | 改存為 UTF-8；二進位檔請移出 Skill 資料夾 | FR-008 |
| SH-E311 | `source-deletion` | 被刪除的 `SKILL.md`／0 | PR 刪除了一個已有發佈版本的 Skill 來源資料夾 | Skill「pr-check」已有發佈版本，不可刪除來源 | 改用下架流程（發佈指南「申請下架」） | Edge Cases |
| SH-E312 | 任一需要外部服務的檢查 | 相關檔案／0 | 外部服務（npm、NuGet registry、GitHub）逾時、連線失敗、5xx，重試 3 次後仍失敗 | 無法連線 npm registry（外部服務問題），授權檢查未完成 | 稍後重新執行檢查 | FR-010、Edge Cases |
| SH-E313 | 任一檢查 | 0 | 檢查工具本身無法完成：gitleaks 報告缺少或無法解析、政策檔（危險指令清單、核准清單）缺少或格式錯誤、Skill 資料夾無法讀取 | 機密掃描結果無法讀取，檢查判定失敗 | 查看 CI 執行紀錄；修正後重新執行 | FR-010 |
| SH-E314 | `deprecations` | `registry/deprecations.json`／出錯行 | 下架紀錄格式錯誤、原因空白、指向不存在或未發佈的版本、刪除或修改既有紀錄（下架不可撤銷） | 下架紀錄 pr-check@1.3.0 的原因不可空白 | 補上原因；需要恢復時請發佈新版本 | FR-019（Phase B） |

## PR 品質閘門警告（不擋合併）

| 碼 | 觸發條件 | 訊息範例 | FR |
| --- | --- | --- | --- |
| SH-W301 | 命中已登記的例外 | 使用例外：scripts/clean.ps1 第 12 行，理由「清除暫存資料夾」。**須安全負責人核准** | FR-005、US1-AS4 |
| SH-W302 | 例外清單中某一筆沒有對應到任何命中 | 例外清單有過期項目：scripts/old.ps1「…」 | Edge Cases |
| SH-W303 | 已發佈的 Skill 內容有變更，但 `version` 等於已發佈的某一版 | 這個 Skill 已發佈 1.3.0；合併後要發佈須先提高版本 | Edge Cases |
| SH-W305 | PR 修改了 FR-005a 的保護檔 | 本 PR 修改了安全負責人保護的檔案 `registry/policy/approved-licenses.json`，需安全負責人核准 | FR-005a |

## 發佈（`publish`）錯誤

| 碼 | 觸發條件 | 訊息範例 | FR |
| --- | --- | --- | --- |
| SH-E320 | tag 的版本與 Skill 檔 `version` 不同 | tag 版本 1.3.0 與 skills/pr-check/SKILL.md 的版本 1.2.9 不一致 | FR-011、US2-AS2 |
| SH-E321 | `skills/` 中找不到 `name` 等於 tag 名稱的 Skill（以 Skill 檔的 `name` 比對，不以資料夾名稱） | 找不到名稱為「pr-chek」的 Skill | FR-011 |
| SH-E322 | tag 版本帶有建置資訊 `+…` | 版本 1.2.0+build.1 帶有建置資訊，Registry 不接受 | FR-011 |
| SH-E323 | tag 指向的 commit 不在 main 上 | tag 指向的 commit a1b2c3d 不在 main 上，只能發佈已審查的內容 | FR-011、US2-AS6 |
| SH-E324 | 這個 tag 已經有**公開**的 Release（已發佈） | pr-check@1.3.0 已發佈，不可覆蓋；請提高版本 | FR-014、US2-AS3 |
| SH-E325 | 發佈前重新檢查失敗（細節列出各 `SH-E1xx`／`SH-E30x`） | 發佈前檢查失敗：2 個錯誤 | FR-012 |
| SH-E326 | 轉換失敗、打包失敗、上傳失敗、下載回來的 sha256 不一致 | 套件 pr-check-1.3.0-antigravity.zip 上傳後 sha256 不一致 | FR-013、FR-015 |
| SH-E327 | index.json 寫入衝突重試 3 次仍失敗，或等待寫入鎖逾時 | index.json 寫入衝突／排隊逾時，這次動作沒有生效，請重新執行 | FR-020 |
| SH-E328 | 產生的 index.json 沒有通過結構與不變條件檢查（程式錯誤的保護網） | 產生的 index.json 不合法：versions 未依語意化版本排序 | FR-016、FR-017 |
| SH-E329 | 已公開後 index 寫入失敗，補償（改回 draft）也失敗 | 補償失敗：pr-check@1.3.0 已公開但未寫入 index.json，請管理者手動改回 draft 後重新發佈 | FR-015 |

## 發佈警告

| 碼 | 觸發條件 | FR |
| --- | --- | --- |
| SH-W304 | 002 轉換器回報警告（例如 codex 的 AGENTS.md 備援方式不提供腳本、antigravity 超過預先載入上限）；照常發佈，原樣寫入 `release-record.json` 的 `warnings` | Edge Cases、FR-021 |

## 非檢查錯誤（stderr）

| 碼 | 結束碼 | 觸發條件 |
| --- | --- | --- |
| SH-E390 | 64 | 參數錯誤（不認識的指令或選項、缺少必要參數、缺少 `GITHUB_TOKEN`） |
| SH-E399 | 70 | 非預期內部錯誤（只輸出錯誤碼與例外類型；`--verbose` 才輸出堆疊；不得包含 Token） |

## 結束碼（`skillhub-registry`）

| 結束碼 | 意義 |
| --- | --- |
| 0 | 成功（gate 全部通過，可有警告；publish 完成；index 寫入完成；coverage 達標） |
| 30 | gate：至少一項檢查失敗 |
| 31 | publish：發佈被拒絕或失敗（SH-E320–E326、E328、E329），index.json 未變更 |
| 32 | index.json 寫入衝突或排隊逾時（SH-E327），可重新執行 |
| 33 | coverage：覆蓋率低於門檻或有略過的測試 |
| 64 | 參數錯誤（SH-E390） |
| 70 | 非預期內部錯誤（SH-E399） |
| 75 | 外部服務無法連線（只有 SH-E312 這一類失敗時），可重新執行 |

- `gate` 同時有 SH-E312 與其他失敗時回 30（先修內容問題）。
- 結束碼 1–6 保留給 004、10 屬於 001，不使用。
