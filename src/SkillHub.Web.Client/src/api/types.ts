// 與 specs/006-web-ui/contracts/web-api.md 一一對應
export type CliTarget = "claude" | "codex" | "antigravity";

export interface Issue {
  code: string;
  severity: "error" | "warning";
  field: string;
  line: number;
  message: string;
  suggestion: string;
}

export interface SkillMetadata {
  name: string;
  version: string;
  description: string;
  owner: string;
  targets: CliTarget[];
  minCli: Partial<Record<CliTarget, string>>;
  scripts: string[];
}

export interface ValidationResult {
  passed: boolean;
  skill: SkillMetadata | null;
  errors: Issue[];
  warnings: Issue[];
}

export interface SkillDisplay {
  name: string | null;
  version: string | null;
  description: string | null;
  owner: string | null;
  targets: CliTarget[];
}

export interface ApiErrorBody {
  code: string;
  message: string;
  suggestion: string;
}

export interface HealthResponse {
  status: string;
  version: string;
}

export interface SkillSummary {
  path: string;
  display: SkillDisplay;
  passed: boolean;
  errorCount: number;
  warningCount: number;
  hasDuplicateName: boolean;
}

export interface CatalogResponse {
  skillsRoot: string;
  skillsRootExists: boolean;
  skills: SkillSummary[];
}

export type SourceStatus = "ok" | "empty" | "notUtf8" | "unreadable";

export interface SkillDetailResponse {
  path: string;
  display: SkillDisplay;
  result: ValidationResult;
  body: string | null;
  source: { status: SourceStatus; text: string | null };
}

export interface OnlineValidationResponse {
  fileName: string;
  content: string | null;
  result: ValidationResult;
}

export interface FormatDocResponse {
  title: string;
  markdown: string;
}
