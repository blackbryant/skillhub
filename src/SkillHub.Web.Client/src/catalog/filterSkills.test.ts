import { describe, expect, it } from "vitest";
import { sampleSkills } from "../test-data";
import { emptyFilters, filterSkills, isFiltering } from "./filterSkills";

// 006 T028：搜尋與篩選（FR-003）
const paths = (filters: Parameters<typeof filterSkills>[1]) => filterSkills(sampleSkills, filters).map((s) => s.path);

describe("filterSkills", () => {
  it("returns everything with empty filters", () => {
    expect(paths(emptyFilters)).toHaveLength(4);
    expect(isFiltering(emptyFilters)).toBe(false);
  });

  it("matches keyword in name, description or path, ignoring case", () => {
    expect(paths({ ...emptyFilters, keyword: "GHERKIN" })).toEqual(["gherkin-to-tests/SKILL.md"]);
    expect(paths({ ...emptyFilters, keyword: "去識別" })).toEqual(["log-redact/SKILL.md"]);
    expect(paths({ ...emptyFilters, keyword: "broken/skill" })).toEqual(["broken/SKILL.md"]);
    expect(paths({ ...emptyFilters, keyword: "  pr-check  " })).toEqual(["pr-check/SKILL.md"]);
    expect(isFiltering({ ...emptyFilters, keyword: "x" })).toBe(true);
  });

  it("whitespace-only keyword does not filter", () => {
    expect(paths({ ...emptyFilters, keyword: "   " })).toHaveLength(4);
  });

  it("filters by supported CLI", () => {
    expect(paths({ ...emptyFilters, cli: "antigravity" })).toEqual(["gherkin-to-tests/SKILL.md", "pr-check/SKILL.md"]);
    expect(paths({ ...emptyFilters, cli: "codex" })).toEqual(["log-redact/SKILL.md", "pr-check/SKILL.md"]);
    expect(paths({ ...emptyFilters, cli: "claude" })).toEqual(["gherkin-to-tests/SKILL.md", "pr-check/SKILL.md"]);
  });

  it("filters by validation status, failed includes skills without a name", () => {
    expect(paths({ ...emptyFilters, status: "failed" })).toEqual(["broken/SKILL.md"]);
    expect(paths({ ...emptyFilters, status: "passed" })).toHaveLength(3);
  });

  it("combines all conditions as an intersection", () => {
    expect(paths({ keyword: "檢查", cli: "antigravity", status: "passed" })).toEqual(["pr-check/SKILL.md"]);
    expect(paths({ keyword: "gherkin", cli: "codex", status: "all" })).toEqual([]);
    expect(paths({ keyword: "", cli: "antigravity", status: "failed" })).toEqual([]);
  });
});
