import type {
  ApiErrorBody,
  CatalogResponse,
  FormatDocResponse,
  HealthResponse,
  OnlineValidationResponse,
  SkillDetailResponse,
} from "./types";

export const REQUEST_TIMEOUT_MS = 15_000;

export type ConnectionReason = "network" | "timeout" | "invalidResponse";

export type ApiResult<T> =
  | { kind: "ok"; data: T }
  | { kind: "apiError"; status: number; error: ApiErrorBody }
  | { kind: "connectionError"; reason: ConnectionReason };

function isApiError(body: unknown): body is { error: ApiErrorBody } {
  if (typeof body !== "object" || body === null || !("error" in body)) return false;
  const error = (body as { error: unknown }).error;
  return typeof error === "object" && error !== null && typeof (error as ApiErrorBody).code === "string";
}

/** 所有 API 呼叫都經過這裡：逾時 15 秒；連線失敗與非 JSON 回應都歸為 connectionError（FR-011）。 */
export async function requestJson<T>(url: string, init: RequestInit = {}, timeoutMs = REQUEST_TIMEOUT_MS): Promise<ApiResult<T>> {
  const controller = new AbortController();
  let timedOut = false;
  const timer = setTimeout(() => {
    timedOut = true;
    controller.abort();
  }, timeoutMs);

  try {
    let response: Response;
    try {
      response = await fetch(url, { ...init, signal: controller.signal });
    } catch {
      return { kind: "connectionError", reason: timedOut ? "timeout" : "network" };
    }

    let body: unknown;
    try {
      body = await response.json();
    } catch {
      return { kind: "connectionError", reason: timedOut ? "timeout" : "invalidResponse" };
    }

    if (response.ok) return { kind: "ok", data: body as T };
    if (isApiError(body)) return { kind: "apiError", status: response.status, error: body.error };
    return { kind: "connectionError", reason: "invalidResponse" };
  } finally {
    clearTimeout(timer);
  }
}

export const api = {
  health: () => requestJson<HealthResponse>("/api/health"),
  skills: () => requestJson<CatalogResponse>("/api/skills"),
  skill: (path: string) => requestJson<SkillDetailResponse>(`/api/skill?path=${encodeURIComponent(path)}`),
  formatDoc: () => requestJson<FormatDocResponse>("/api/docs/skill-format"),
  validateText: (content: string) =>
    requestJson<OnlineValidationResponse>("/api/validate", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ content }),
    }),
  validateUpload: (file: File) => {
    const form = new FormData();
    form.append("file", file, file.name);
    return requestJson<OnlineValidationResponse>("/api/validate/upload", { method: "POST", body: form });
  },
};
