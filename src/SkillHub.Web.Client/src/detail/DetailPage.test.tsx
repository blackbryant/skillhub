import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/client";
import { failedDetail, passingDetail } from "../test-data";
import { DetailPage } from "./DetailPage";

// 006 T040：詳細頁（US2 情境 1–4、contracts/ui-pages.md「2. Skill 詳細」）
vi.mock("../api/client", () => ({ api: { skill: vi.fn() } }));
const skillMock = vi.mocked(api.skill);

function renderAt(url: string) {
  return render(
    <MemoryRouter initialEntries={[url]}>
      <DetailPage />
    </MemoryRouter>,
  );
}

const section = (heading: string) => screen.getByRole("heading", { name: heading }).closest("section")!;

beforeEach(() => {
  skillMock.mockReset();
});

describe("DetailPage", () => {
  it("requests the decoded path from the query string", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: passingDetail() });
    renderAt("/skill?path=team%20a%2Fpr-check%2FSKILL.md");

    await screen.findByRole("heading", { level: 1, name: "pr-check" });
    expect(skillMock).toHaveBeenCalledWith("team a/pr-check/SKILL.md");
  });

  it("shows metadata, min CLI, scripts as paths and the rendered body", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: passingDetail() });
    const { container } = renderAt("/skill?path=pr-check%2FSKILL.md");

    expect(await screen.findByRole("heading", { level: 1, name: "pr-check" })).toBeInTheDocument();
    expect(screen.getByText("pr-check/SKILL.md")).toBeInTheDocument();
    expect(screen.getByText("通過")).toBeInTheDocument();
    const meta = section("描述資訊");
    expect(within(meta).getByText("提交 PR 前執行檢查")).toBeInTheDocument();
    expect(within(meta).getByText("@example-org/dev-team-a")).toBeInTheDocument();
    expect(within(meta).getByText("Claude 2.0、Antigravity 0.10")).toBeInTheDocument();
    expect(within(section("附帶腳本")).getByText("scripts/check.ps1")).toBeInTheDocument();
    expect(within(section("指令內容")).getByRole("heading", { name: "PR 自檢" })).toBeInTheDocument();
    expect(within(section("指令內容")).getAllByRole("listitem")).toHaveLength(2);
    expect(screen.queryByRole("heading", { name: "原始內容" })).toBeNull();
    expect(screen.queryByRole("table", { name: "錯誤" })).toBeNull();
    expect(container.querySelectorAll("button")).toHaveLength(0);
  });

  it("never offers to run or download scripts", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: passingDetail() });
    renderAt("/skill?path=pr-check%2FSKILL.md");

    const scripts = section(await screen.findByRole("heading", { name: "附帶腳本" }).then((h) => h.textContent!));
    expect(within(scripts).queryByRole("button")).toBeNull();
    expect(within(scripts).queryByRole("link")).toBeNull();
    expect(scripts.textContent).not.toMatch(/執行|下載/);
  });

  it("says when there are no scripts and when the list cannot be read", async () => {
    const noScripts = passingDetail();
    noScripts.result.skill!.scripts = [];
    noScripts.result.skill!.minCli = {};
    skillMock.mockResolvedValue({ kind: "ok", data: noScripts });
    renderAt("/skill?path=pr-check%2FSKILL.md");
    expect(await screen.findByText("沒有附帶腳本")).toBeInTheDocument();
    expect(within(section("描述資訊")).getAllByText("—")).toHaveLength(1);
  });

  it("shows errors and warnings in separate tables and the numbered source", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: failedDetail() });
    const { container } = renderAt("/skill?path=missing-owner%2FSKILL.md");

    expect(await screen.findByText("失敗・1 個錯誤")).toBeInTheDocument();
    const errors = screen.getByRole("table", { name: "錯誤" });
    expect(within(errors).getByText("SH-E110")).toBeInTheDocument();
    expect(within(errors).getByText("缺少必填欄位「負責人」（owner）")).toBeInTheDocument();
    expect(within(errors).getByText("加上 owner: @<組織>/<團隊>")).toBeInTheDocument();
    expect(within(screen.getByRole("table", { name: "警告" })).getByText("SH-W101")).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "原始內容" })).toBeInTheDocument();
    expect(container.querySelectorAll(".source-line").length).toBeGreaterThanOrEqual(5);
    expect(within(section("附帶腳本")).getByText("—")).toBeInTheDocument();
    expect(within(section("描述資訊")).getByText("demo")).toBeInTheDocument();
  });

  it.each([
    ["notUtf8", "檔案無法以 UTF-8 顯示"],
    ["empty", "檔案是空的"],
    ["unreadable", "無法讀取檔案"],
  ] as const)("explains a %s source", async (status, text) => {
    skillMock.mockResolvedValue({ kind: "ok", data: failedDetail({ body: null, source: { status, text: null } }) });
    renderAt("/skill?path=x%2FSKILL.md");

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "指令內容" })).toBeNull();
    expect(screen.queryByRole("heading", { name: "原始內容" })).toBeNull();
  });

  it("uses the path as title when the name cannot be read", async () => {
    skillMock.mockResolvedValue({
      kind: "ok",
      data: failedDetail({ display: { name: null, version: null, description: null, owner: null, targets: [] } }),
    });
    renderAt("/skill?path=missing-owner%2FSKILL.md");

    expect(await screen.findByRole("heading", { level: 1, name: "missing-owner/SKILL.md" })).toBeInTheDocument();
  });

  it("shows not found for SH-E201 with a link back", async () => {
    skillMock.mockResolvedValue({ kind: "apiError", status: 404, error: { code: "SH-E201", message: "找不到這個 Skill", suggestion: "回到目錄重新選擇" } });
    renderAt("/skill?path=..%2F..%2Fetc%2Fpasswd");

    expect(await screen.findByText("找不到這個 Skill")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "回到目錄" })).toHaveAttribute("href", "/");
  });

  it("shows not found without calling the API when path is missing", async () => {
    renderAt("/skill");

    expect(await screen.findByText("找不到這個 Skill")).toBeInTheDocument();
    expect(skillMock).not.toHaveBeenCalled();
  });

  it("shows the connection error", async () => {
    skillMock.mockResolvedValue({ kind: "connectionError", reason: "network" });
    renderAt("/skill?path=x");

    expect(await screen.findByText("無法連線到 SkillHub 服務")).toBeInTheDocument();
  });

  it("never executes XSS samples from the skill", async () => {
    const body = [
      "<script>window.__xss=1</script>",
      '<img src=x onerror="window.__xss=1">',
      '<svg onload="window.__xss=1"></svg>',
      "[js](javascript:window.__xss=1)",
      "[data](data:text/html,<script>window.__xss=1</script>)",
    ].join("\n\n");
    skillMock.mockResolvedValue({
      kind: "ok",
      data: failedDetail({
        body,
        display: { name: "<script>window.__xss=1</script>", version: null, description: '<img src=x onerror="window.__xss=1">', owner: null, targets: [] },
        source: { status: "ok", text: body },
      }),
    });
    const { container } = renderAt("/skill?path=x");

    await screen.findByRole("heading", { level: 1 });
    expect(container.querySelector("script, svg, img, [onerror], [onload]")).toBeNull();
    expect(Array.from(container.querySelectorAll("a")).every((a) => !/^(javascript|data):/i.test(a.getAttribute("href") ?? ""))).toBe(true);
    expect((window as { __xss?: number }).__xss).toBeUndefined();
  });

  it("has a breadcrumb back to the catalog and a single h1", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: passingDetail() });
    renderAt("/skill?path=pr-check%2FSKILL.md");

    const crumb = await screen.findByRole("navigation", { name: "目前位置" });
    expect(within(crumb).getByRole("link", { name: "回到目錄" })).toHaveAttribute("href", "/");
    expect(within(crumb).getByText("pr-check")).toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 1 })).toHaveLength(1);
    // 指令內容的標題降一級，不會出現第二個 h1
    expect(within(section("指令內容")).getByRole("heading", { level: 2, name: "PR 自檢" })).toBeInTheDocument();
  });

  it("lists scripts as file name plus relative path only", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: passingDetail() });
    renderAt("/skill?path=pr-check%2FSKILL.md");

    const scripts = section(await screen.findByRole("heading", { name: "附帶腳本" }).then((h) => h.textContent!));
    expect(within(scripts).getByText("check.ps1")).toBeInTheDocument();
    expect(within(scripts).getByText("scripts/check.ps1")).toBeInTheDocument();
  });

  it("highlights the lines that have errors or warnings in the source", async () => {
    skillMock.mockResolvedValue({ kind: "ok", data: failedDetail() });
    const { container } = renderAt("/skill?path=missing-owner%2FSKILL.md");

    await screen.findByRole("heading", { name: "原始內容" });
    const lines = container.querySelectorAll(".source-line");
    expect(lines[0]).toHaveClass("is-err");
    expect(lines[1]).not.toHaveClass("is-err");
    expect(screen.getByRole("heading", { name: "錯誤（1）" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "警告（1）" })).toBeInTheDocument();
  });
});
