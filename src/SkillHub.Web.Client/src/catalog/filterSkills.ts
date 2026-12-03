import type { CliTarget, SkillSummary } from "../api/types";

export type CliFilter = "all" | CliTarget;
export type StatusFilter = "all" | "passed" | "failed";

export interface Filters {
  keyword: string;
  cli: CliFilter;
  status: StatusFilter;
}

export const emptyFilters: Filters = { keyword: "", cli: "all", status: "all" };

export function isFiltering(filters: Filters): boolean {
  return filters.keyword.trim() !== "" || filters.cli !== "all" || filters.status !== "all";
}

/** FR-003：關鍵字（名稱、說明、相對路徑，不分大小寫）、CLI、驗證狀態，三者取交集。 */
export function filterSkills(skills: SkillSummary[], filters: Filters): SkillSummary[] {
  const keyword = filters.keyword.trim().toLowerCase();
  return skills.filter((skill) => {
    if (keyword) {
      const haystack = [skill.display.name, skill.display.description, skill.path];
      if (!haystack.some((text) => text?.toLowerCase().includes(keyword))) return false;
    }

    if (filters.cli !== "all" && !skill.display.targets.includes(filters.cli)) return false;
    if (filters.status === "passed" && !skill.passed) return false;
    if (filters.status === "failed" && skill.passed) return false;
    return true;
  });
}
