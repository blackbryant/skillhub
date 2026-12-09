import type { CatalogResponse, Issue, SkillDetailResponse, SkillSummary } from "./api/types";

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
  summary("gherkin-to-tests/SKILL.md", {}, { description: "把 Gherkin 情境轉成測試", targets: ["claude", "antigravity"] }),
  summary("log-redact/SKILL.md", {}, { description: "Log 去識別化", targets: ["codex"] }),
  summary("pr-check/SKILL.md", {}, { description: "提交 PR 前執行檢查", targets: ["claude", "codex", "antigravity"] }),
  summary("broken/SKILL.md", { passed: false, errorCount: 2 }, { name: null, version: null, description: null, owner: null, targets: [] }),
];


export function issue(code: string, overrides: Partial<Issue> = {}): Issue {
  return {
    code,
    severity: code.startsWith("SH-W") ? "warning" : "error",
    field: "owner",
    line: 1,
    message: `${code} 的原因`,
    suggestion: `${code} 的建議`,
    ...overrides,
  };
}

export function passingDetail(overrides: Partial<SkillDetailResponse> = {}): SkillDetailResponse {
  return {
    path: "pr-check/SKILL.md",
    display: { name: "pr-check", version: "1.0.0", description: "提交 PR 前執行檢查", owner: "@example-org/dev-team-a", targets: ["claude", "antigravity"] },
    result: {
      passed: true,
      skill: {
        name: "pr-check",
        version: "1.0.0",
        description: "提交 PR 前執行檢查",
        owner: "@example-org/dev-team-a",
        targets: ["claude", "antigravity"],
        minCli: { claude: "2.0", antigravity: "0.10" },
        scripts: ["scripts/check.ps1"],
      },
      errors: [],
      warnings: [],
    },
    body: "# PR 自檢\n\n- 編譯\n- 測試\n",
    source: { status: "ok", text: "---\nname: pr-check\n---\n# PR 自檢\n" },
    ...overrides,
  };
}

export function failedDetail(overrides: Partial<SkillDetailResponse> = {}): SkillDetailResponse {
  return passingDetail({
    path: "missing-owner/SKILL.md",
    display: { name: "demo", version: "1.0.0", description: "錯誤範例", owner: null, targets: ["claude"] },
    result: {
      passed: false,
      skill: null,
      errors: [issue("SH-E110", { field: "owner", line: 1, message: "缺少必填欄位「負責人」（owner）", suggestion: "加上 owner: @<組織>/<團隊>" })],
      warnings: [issue("SH-W101", { field: "extra", line: 6, message: "不在格式定義內的欄位「extra」", suggestion: "確認拼字" })],
    },
    body: "錯誤範例的指令內容。\n",
    source: { status: "ok", text: "---\nname: demo\nversion: 1.0.0\n---\n錯誤範例的指令內容。\n" },
    ...overrides,
  });
}
