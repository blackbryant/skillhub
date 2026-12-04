// ui-spec.md 2.1：首頁任務入口用 React Router navigation state 指定 /validate 的第一個焦點，不污染網址
export type InitialFocus = "template" | "upload";

export interface ValidateNavState {
  initialFocus?: InitialFocus;
}

export function readInitialFocus(state: unknown): InitialFocus | null {
  if (typeof state !== "object" || state === null) return null;
  const focus = (state as ValidateNavState).initialFocus;
  return focus === "template" || focus === "upload" ? focus : null;
}
