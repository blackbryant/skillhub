import { describe, expect, it } from "vitest";
import type { Issue, ValidationResult } from "../api/types";
import { issue } from "../test-data";
import { fieldStatuses, isBlocked, requiredFields } from "./requiredFields";

// 006 T065：必填欄位清單只依後端 ValidationResult（FR-017）
const result = (errors: Issue[], warnings: Issue[] = []): ValidationResult => ({ passed: errors.length === 0, skill: null, errors, warnings });

describe("fieldStatuses", () => {
  it("lists the five required fields in order", () => {
    expect(requiredFields.map((f) => f.key)).toEqual(["name", "version", "description", "owner", "targets"]);
  });

  it("is unvalidated without a result", () => {
    expect(Object.values(fieldStatuses(null))).toEqual(Array(5).fill("unvalidated"));
  });

  it("passes every field without errors, even with warnings", () => {
    expect(Object.values(fieldStatuses(result([], [issue("SH-W101", { field: "name" })])))).toEqual(Array(5).fill("pass"));
  });

  it("fails fields with an error on the field or its children", () => {
    const statuses = fieldStatuses(
      result([issue("SH-E112", { field: "version" }), issue("SH-E116", { field: "targets[1]" }), issue("SH-E199", { field: "owner.team" })]),
    );
    expect(statuses).toEqual({ name: "pass", version: "fail", description: "pass", owner: "fail", targets: "fail" });
  });

  it("does not treat a field with the same prefix as the same field", () => {
    expect(fieldStatuses(result([issue("SH-E199", { field: "names" })])).name).toBe("pass");
  });

  it("ignores errors on optional fields", () => {
    expect(Object.values(fieldStatuses(result([issue("SH-E118", { field: "scripts[0]" }), issue("SH-E117", { field: "min_cli.claude" })])))).toEqual(
      Array(5).fill("pass"),
    );
  });

  it.each(["SH-E101", "SH-E102", "SH-E103", "SH-E104"])("cannot judge any field after %s", (code) => {
    const r = result([issue(code, { field: "（檔案）" }), issue("SH-E112", { field: "version" })]);
    expect(isBlocked(r)).toBe(true);
    expect(Object.values(fieldStatuses(r))).toEqual(Array(5).fill("unknown"));
  });
});
