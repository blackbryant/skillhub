import type { ValidationResult } from "../api/types";

// FR-017、ui-spec.md 4.4：必填欄位提示清單「只」依後端回傳的 ValidationResult 標示，前端不解析編輯區文字。
export const requiredFields = [
  { key: "name", label: "名稱" },
  { key: "version", label: "版本" },
  { key: "description", label: "說明" },
  { key: "owner", label: "負責人" },
  { key: "targets", label: "支援的 CLI" },
] as const;

export type RequiredField = (typeof requiredFields)[number]["key"];
export type FieldStatus = "unvalidated" | "unknown" | "pass" | "fail";

/** 檔案或描述資訊區塊無法解析（SH-E101–E104）時，欄位規則沒有執行，無法判斷各欄位。 */
const BLOCKING_CODES = new Set(["SH-E101", "SH-E102", "SH-E103", "SH-E104"]);

export function isBlocked(result: ValidationResult): boolean {
  return result.errors.some((e) => BLOCKING_CODES.has(e.code));
}

function belongsTo(field: string, key: RequiredField): boolean {
  return field === key || field.startsWith(`${key}[`) || field.startsWith(`${key}.`);
}

export function fieldStatuses(result: ValidationResult | null): Record<RequiredField, FieldStatus> {
  const blocked = result !== null && isBlocked(result);
  const entries = requiredFields.map(({ key }): [RequiredField, FieldStatus] => {
    if (result === null) return [key, "unvalidated"];
    if (blocked) return [key, "unknown"];
    return [key, result.errors.some((e) => belongsTo(e.field, key)) ? "fail" : "pass"];
  });
  return Object.fromEntries(entries) as Record<RequiredField, FieldStatus>;
}
