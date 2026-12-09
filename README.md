# SkillHub

公司內部跨平台 AI Skill 彙整平台。採用 [spec-kit](https://github.com/github/spec-kit) 規格驅動開發（SDD）。

- 專案目的與 KPI：[docs/product.md](docs/product.md)
- 功能清單與規格拆分：[docs/roadmap.md](docs/roadmap.md)
- 開發規則：[.specify/memory/constitution.md](.specify/memory/constitution.md)
- AI agent 共用規則：[AGENTS.md](AGENTS.md)（= CLAUDE.md = GEMINI.md）
- 功能規格：`specs/NNN-<slug>/`
- Skill 作者格式說明（F01）：[specs/001-skill-format/contracts/skill-format.md](specs/001-skill-format/contracts/skill-format.md)
- 各 CLI 會得到什麼（F02）：[specs/002-format-converter/guide/cli-outputs.md](specs/002-format-converter/guide/cli-outputs.md)

## 開啟網頁畫面（006）

```bash
dotnet run --project src/SkillHub.Web -- --skills <Skill 資料夾> [--port 5199]
```

接著用瀏覽器打開 http://localhost:5199/ 。網頁共有三頁：Skill 目錄、Skill 詳細、線上驗證。網站只在本機開放，其他電腦連不進來。

## 把 Skill 轉成各 CLI 的格式（002）

```bash
dotnet run --project src/SkillHub.Cli -- convert <Skill 或資料夾> --out <輸出資料夾> [--target claude|codex|antigravity]… [--format text|json] [--ci]
```

- 不加 `--target` 時，轉成每份 Skill `targets` 宣告的所有 CLI。
- Claude Code 輸出到 `<輸出資料夾>/.claude/skills/<name>/`；Codex 與 Antigravity 共用 `<輸出資料夾>/.agents/skills/<name>/`；Codex 另有 `AGENTS.md` 備援區塊 `<輸出資料夾>/.skillhub/agents-md/<name>.md`。
- 有任何 Skill 失敗時結束碼為 20；失敗的 Skill 不會留下任何檔案，舊輸出保持不變。
- 完整演練：[specs/002-format-converter/quickstart.md](specs/002-format-converter/quickstart.md)

## Registry 與 CI（003）

Skill 經 PR 進入 `main`，合併後在 main 上打 tag `<name>@<version>` 即自動發佈。給 Skill 作者的完整說明：[docs/registry/publishing-guide.md](docs/registry/publishing-guide.md)。

| Workflow | 觸發 | 做什麼 |
| --- | --- | --- |
| `ci.yml` | 每個 PR、push 到 main | `build-test`（Windows＋Linux，覆蓋率 ≥ 80%、略過 0）、`secrets`（gitleaks） |
| `registry-gate.yml` | 每個 PR | `gate`：Skill 品質閘門（格式、機密、危險指令、授權、名稱、負責團隊、編碼、下架紀錄） |
| `registry-publish.yml` | push tag `*@*` | 重新檢查 → 打包每個 CLI 的 zip → GitHub Release → 更新 index.json |
| `registry-index.yml` | 每日 00:30 UTC、`registry/deprecations.json` 合併、手動 | 重新產生 index.json（stale、下架）；第一次部署手動執行一次即建立空的 index.json |

本機演練（不需要 GitHub；`$reg` ＝ `dotnet run --project src/SkillHub.Registry.Cli -c Release --`）：

```powershell
& $reg gate    --repo . --base origin/main --head HEAD --secrets-report gitleaks.json
& $reg publish --repo . --tag pr-check@1.3.0 --github example-org/skillhub --secrets-report gitleaks.json --dry-run --store ./.registry-store
& $reg index   --repo . --store ./.registry-store --as-of 2026-12-04
& $reg coverage --threshold 80 --assemblies SkillHub.Domain,SkillHub.Application --max-skipped 0 <cobertura.xml 與 trx 檔…>
```

- index.json：`https://github.com/<owner>/<repo>/releases/download/registry-index/index.json`（結構：[specs/003-registry-ci-gate/contracts/index.md](specs/003-registry-ci-gate/contracts/index.md)）
- 結束碼與錯誤碼：[specs/003-registry-ci-gate/contracts/error-codes.md](specs/003-registry-ci-gate/contracts/error-codes.md)
- 完整演練：[specs/003-registry-ci-gate/quickstart.md](specs/003-registry-ci-gate/quickstart.md)
