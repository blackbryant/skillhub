import { afterEach, describe, expect, it, vi } from "vitest";
import { api, requestJson } from "./client";

// 006 T012：連線失敗、錯誤格式、逾時（FR-011、contracts/web-api.md）
function jsonResponse(status: number, body: unknown) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json; charset=utf-8" },
  });
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe("requestJson", () => {
  it("returns data on 2xx JSON", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(200, { status: "ok" })));
    expect(await requestJson("/api/health")).toEqual({ kind: "ok", data: { status: "ok" } });
  });

  it("network failure is a connection error", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));
    expect(await requestJson("/api/health")).toEqual({ kind: "connectionError", reason: "network" });
  });

  it("non-JSON response is a connection error", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response("<html>proxy error</html>", { status: 502 })));
    expect(await requestJson("/api/health")).toEqual({ kind: "connectionError", reason: "invalidResponse" });
  });

  it("parses ApiError bodies", async () => {
    const error = { code: "SH-E201", message: "找不到這個 Skill", suggestion: "回到目錄重新選擇" };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(404, { error })));
    expect(await requestJson("/api/skill?path=x")).toEqual({ kind: "apiError", status: 404, error });
  });

  it("times out after 15 seconds", async () => {
    vi.useFakeTimers();
    vi.stubGlobal(
      "fetch",
      vi.fn((_url: string, init: RequestInit) =>
        new Promise((_resolve, reject) => {
          init.signal!.addEventListener("abort", () => reject(new DOMException("aborted", "AbortError")));
        }),
      ),
    );
    const pending = requestJson("/api/validate");
    await vi.advanceTimersByTimeAsync(14_999);
    let settled = false;
    void pending.then(() => (settled = true));
    await Promise.resolve();
    expect(settled).toBe(false);
    await vi.advanceTimersByTimeAsync(1);
    expect(await pending).toEqual({ kind: "connectionError", reason: "timeout" });
  });
});

describe("api", () => {
  it("encodes the skill path", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, {}));
    vi.stubGlobal("fetch", fetchMock);
    await api.skill("team a/pr-check/SKILL.md");
    expect(fetchMock.mock.calls[0][0]).toBe("/api/skill?path=team%20a%2Fpr-check%2FSKILL.md");
  });

  it("posts pasted content as JSON", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, {}));
    vi.stubGlobal("fetch", fetchMock);
    await api.validateText("---\nname: a\n---\n");
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/validate");
    expect(init.method).toBe("POST");
    expect(new Headers(init.headers).get("Content-Type")).toBe("application/json");
    expect(JSON.parse(init.body)).toEqual({ content: "---\nname: a\n---\n" });
  });

  it("uploads a single file field", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, {}));
    vi.stubGlobal("fetch", fetchMock);
    const file = new File(["# x"], "SKILL.md", { type: "text/markdown" });
    await api.validateUpload(file);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/validate/upload");
    expect(init.body).toBeInstanceOf(FormData);
    expect((init.body as FormData).getAll("file")).toHaveLength(1);
  });

  it("uses the documented endpoints", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, {}));
    vi.stubGlobal("fetch", fetchMock);
    await api.skills();
    await api.formatDoc();
    await api.health();
    expect(fetchMock.mock.calls.map((c) => c[0])).toEqual(["/api/skills", "/api/docs/skill-format", "/api/health"]);
  });
});
