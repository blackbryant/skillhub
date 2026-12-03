import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { api, type ApiResult } from "../api/client";
import type { CatalogResponse } from "../api/types";
import { catalog, sampleSkills, summary } from "../test-data";
import { CatalogPage } from "./CatalogPage";

// 006 T029：目錄頁（US1 情境 1–7、contracts/ui-pages.md）
vi.mock("../api/client", () => ({ api: { skills: vi.fn() } }));
const skillsMock = vi.mocked(api.skills);

function respond(result: ApiResult<CatalogResponse>) {
  skillsMock.mockResolvedValue(result);
}

function renderPage() {
  return render(
    <MemoryRouter>
      <CatalogPage />
    </MemoryRouter>,
  );
}

const card = (title: string) => screen.getByRole("link", { name: title }).closest("li")!;

beforeEach(() => {
  skillsMock.mockReset();
});

describe("CatalogPage", () => {
  it("shows loading first", () => {
    skillsMock.mockReturnValue(new Promise(() => {}));
    renderPage();
    expect(screen.getByText("載入中…")).toBeInTheDocument();
  });

  it("lists every field and the pass badge", async () => {
    respond({ kind: "ok", data: catalog(sampleSkills.slice(0, 3)) });
    renderPage();

    const pr = card(await screen.findByText("pr-check").then((e) => e.textContent!));
    expect(within(pr).getByText("1.0.0")).toBeInTheDocument();
    expect(within(pr).getByText("提交 PR 前執行檢查")).toBeInTheDocument();
    expect(within(pr).getByText("@example-org/dev-team-a")).toBeInTheDocument();
    expect(within(pr).getByText("Claude")).toBeInTheDocument();
    expect(within(pr).getByText("Codex")).toBeInTheDocument();
    expect(within(pr).getByText("Gemini")).toBeInTheDocument();
    expect(within(pr).getByText("通過")).toBeInTheDocument();
    expect(screen.getByText("共 3 個 Skill")).toBeInTheDocument();
  });

  it("links each card to the detail page with an encoded path", async () => {
    respond({ kind: "ok", data: catalog([summary("team a/pr-check/SKILL.md", {}, { name: "pr-check" })]) });
    renderPage();

    expect(await screen.findByRole("link", { name: "pr-check" })).toHaveAttribute(
      "href",
      "/skill?path=team%20a%2Fpr-check%2FSKILL.md",
    );
  });

  it("shows failed skills with error count, path as title and dashes", async () => {
    respond({ kind: "ok", data: catalog(sampleSkills) });
    renderPage();

    const broken = card(await screen.findByText("broken/SKILL.md").then((e) => e.textContent!));
    expect(within(broken).getByText("失敗・2 個錯誤")).toBeInTheDocument();
    expect(within(broken).getAllByText("—").length).toBeGreaterThanOrEqual(4);
  });

  it("shows warnings and the duplicate-name tag only when flagged", async () => {
    respond({
      kind: "ok",
      data: catalog([
        summary("a/SKILL.md", { warningCount: 1, hasDuplicateName: true }, { name: "dup" }),
        summary("b/SKILL.md", { warningCount: 2 }, { name: "other-warn" }),
      ]),
    });
    renderPage();

    const dup = card(await screen.findByText("dup").then((e) => e.textContent!));
    expect(within(dup).getByText("名稱重複")).toBeInTheDocument();
    expect(within(dup).getByText("1 個警告")).toBeInTheDocument();
    const other = card("other-warn");
    expect(within(other).queryByText("名稱重複")).toBeNull();
    expect(within(other).getByText("2 個警告")).toBeInTheDocument();
  });

  it("searches as you type", async () => {
    respond({ kind: "ok", data: catalog(sampleSkills) });
    renderPage();
    const user = userEvent.setup();

    await user.type(await screen.findByRole("searchbox", { name: "搜尋" }), "GHERKIN");

    expect(screen.getByRole("link", { name: "gherkin-to-tests" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "pr-check" })).toBeNull();
    expect(screen.getByText("顯示 1 / 4 個 Skill")).toBeInTheDocument();
  });

  it("filters by CLI and status", async () => {
    respond({ kind: "ok", data: catalog(sampleSkills) });
    renderPage();
    const user = userEvent.setup();

    await user.selectOptions(await screen.findByRole("combobox", { name: "支援的 CLI" }), "Gemini");
    expect(screen.getAllByRole("listitem")).toHaveLength(2);
    await user.selectOptions(screen.getByRole("combobox", { name: "支援的 CLI" }), "全部");
    await user.selectOptions(screen.getByRole("combobox", { name: "驗證狀態" }), "失敗");
    expect(screen.getAllByRole("listitem")).toHaveLength(1);
    expect(screen.getByRole("link", { name: "broken/SKILL.md" })).toBeInTheDocument();
  });

  it("offers to clear conditions when nothing matches", async () => {
    respond({ kind: "ok", data: catalog(sampleSkills) });
    renderPage();
    const user = userEvent.setup();

    await user.type(await screen.findByRole("searchbox", { name: "搜尋" }), "zzz");
    await user.selectOptions(screen.getByRole("combobox", { name: "驗證狀態" }), "通過");
    expect(screen.getByText("找不到符合條件的 Skill")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "清除條件" }));

    expect(screen.getAllByRole("listitem")).toHaveLength(4);
    expect(screen.getByRole("searchbox", { name: "搜尋" })).toHaveValue("");
    expect(screen.getByRole("combobox", { name: "驗證狀態" })).toHaveValue("all");
    expect(screen.getByRole("combobox", { name: "支援的 CLI" })).toHaveValue("all");
  });

  it("explains an empty folder and links to the format guide", async () => {
    respond({ kind: "ok", data: catalog([]) });
    renderPage();

    expect(await screen.findByText("目前沒有 Skill")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "查看 Skill 格式說明" })).toHaveAttribute("href", "/docs/skill-format");
    expect(screen.queryByRole("searchbox")).toBeNull();
  });

  it("explains a missing folder and how to choose one", async () => {
    respond({ kind: "ok", data: catalog([], { skillsRootExists: false, skillsRoot: "C:/repo/skills" }) });
    renderPage();

    expect(await screen.findByText("Skill 資料夾不存在")).toBeInTheDocument();
    expect(screen.getByText(/找不到 C:\/repo\/skills/)).toBeInTheDocument();
    expect(screen.getByText(/請用 --skills 指定資料夾/)).toBeInTheDocument();
  });

  it("shows the connection error", async () => {
    respond({ kind: "connectionError", reason: "network" });
    renderPage();

    expect(await screen.findByText("無法連線到 SkillHub 服務")).toBeInTheDocument();
  });

  it("shows API errors with their suggestion", async () => {
    respond({ kind: "apiError", status: 500, error: { code: "SH-E299", message: "伺服器發生非預期的錯誤", suggestion: "重新整理頁面" } });
    renderPage();

    expect(await screen.findByText("伺服器發生非預期的錯誤")).toBeInTheDocument();
    expect(screen.getByText(/重新整理頁面/)).toBeInTheDocument();
  });

  it("shows skill text as text, never as HTML", async () => {
    respond({
      kind: "ok",
      data: catalog([summary("x/SKILL.md", {}, { name: "x", description: '<img src=x onerror="window.__xss=1">' })]),
    });
    const { container } = renderPage();

    expect(await screen.findByText('<img src=x onerror="window.__xss=1">')).toBeInTheDocument();
    expect(container.querySelector("img")).toBeNull();
  });
});
