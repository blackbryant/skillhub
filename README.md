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
