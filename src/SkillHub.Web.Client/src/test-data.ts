import type { CatalogResponse, SkillSummary } from "./api/types";

// 測試共用的假資料（只用假值）
export function summary(path: string, overrides: Partial<SkillSummary> = {}, display: Partial<SkillSummary["display"]> = {}): SkillSummary {
  const name = path.split("/")[0];
  return {
    path,
    display: {
      name,
      version: "1.0.0",
      description: `${name} 的說明`,
      owner: "@example-org/dev-team-a",
      targets: ["claude"],
      ...display,
    },
    passed: true,
    errorCount: 0,
    warningCount: 0,
    hasDuplicateName: false,
    ...overrides,
  };
}

export function catalog(skills: SkillSummary[], overrides: Partial<CatalogResponse> = {}): CatalogResponse {
  return { skillsRoot: "C:/repo/skills", skillsRootExists: true, skills, ...overrides };
}

export const sampleSkills: SkillSummary[] = [
  summary("gherkin-to-tests/SKILL.md", {}, { description: "把 Gherkin 情境轉成測試", targets: ["claude", "gemini"] }),
  summary("log-redact/SKILL.md", {}, { description: "Log 去識別化", targets: ["codex"] }),
  summary("pr-check/SKILL.md", {}, { description: "提交 PR 前執行檢查", targets: ["claude", "codex", "gemini"] }),
  summary("broken/SKILL.md", { passed: false, errorCount: 2 }, { name: null, version: null, description: null, owner: null, targets: [] }),
];
