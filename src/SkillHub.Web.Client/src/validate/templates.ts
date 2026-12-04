import data from "./templates.json";

// FR-016、ui-spec.md 第 7 節：3 個前端範本（UTF-8、LF），帶入編輯區後不自動驗證。
// 內容只放在 templates.json 一份：前端直接 import；Web 整合測試 TemplateValidationTests 讀同一份檔案，
// 用 F01 引擎（POST /api/validate 與 skillhub validate --ci）實測預期結果。
export type TemplateId = "minimal" | "with-script" | "broken";

export interface SkillTemplate {
  id: TemplateId;
  label: string;
  content: string;
}

export const templates = data as SkillTemplate[];
