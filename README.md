# SkillHub

公司內部跨平台 AI Skill 彙整平台。採用 [spec-kit](https://github.com/github/spec-kit) 規格驅動開發（SDD）。

- 專案目的與 KPI：[docs/product.md](docs/product.md)
- 功能清單與規格拆分：[docs/roadmap.md](docs/roadmap.md)
- 開發規則：[.specify/memory/constitution.md](.specify/memory/constitution.md)
- AI agent 共用規則：[AGENTS.md](AGENTS.md)（= CLAUDE.md = GEMINI.md）
- 功能規格：`specs/NNN-<slug>/`
- Skill 作者格式說明（F01）：[specs/001-skill-format/contracts/skill-format.md](specs/001-skill-format/contracts/skill-format.md)

## 開啟網頁畫面（006）

```bash
dotnet run --project src/SkillHub.Web -- --skills <Skill 資料夾> [--port 5199]
```

接著用瀏覽器打開 http://localhost:5199/ 。網頁共有三頁：Skill 目錄、Skill 詳細、線上驗證。網站只在本機開放，其他電腦連不進來。
