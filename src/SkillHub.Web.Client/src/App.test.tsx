import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { describe, expect, it, vi } from "vitest";
import { api } from "./api/client";
import { App } from "./App";
import { catalog, sampleSkills } from "./test-data";
import { ConnectionError } from "./components/ConnectionError";
import { ErrorBoundary } from "./components/ErrorBoundary";

// 006 T014、T068：外框、找不到頁面、錯誤邊界、連線失敗、跳到主要內容、任務入口導覽（FR-001、FR-011、FR-014、FR-018）
vi.mock("./api/client", () => ({ api: { skills: vi.fn(), skill: vi.fn() } }));

const renderAt = (url: string) =>
  render(
    <MemoryRouter initialEntries={[url]}>
      <App />
    </MemoryRouter>,
  );

describe("App shell", () => {
  it("has navigation to the three pages", () => {
    render(
      <MemoryRouter initialEntries={["/no-such-page"]}>
        <App />
      </MemoryRouter>,
    );

    expect(screen.getByRole("link", { name: "Skill 目錄" })).toHaveAttribute("href", "/");
    expect(screen.getByRole("link", { name: "線上驗證" })).toHaveAttribute("href", "/validate");
    expect(screen.getByRole("link", { name: "格式說明" })).toHaveAttribute("href", "/docs/skill-format");
  });

  it("shows a not-found page for unknown routes", () => {
    render(
      <MemoryRouter initialEntries={["/no-such-page"]}>
        <App />
      </MemoryRouter>,
    );

    expect(screen.getByText("找不到這個頁面")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "回到目錄" })).toHaveAttribute("href", "/");
  });
});

describe("ErrorBoundary", () => {
  it("replaces a crashed page with a message and reload button", () => {
    const spy = vi.spyOn(console, "error").mockImplementation(() => {});
    function Boom(): never {
      throw new Error("boom");
    }

    render(
      <ErrorBoundary>
        <Boom />
      </ErrorBoundary>,
    );

    expect(screen.getByText("畫面發生錯誤")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "重新整理" })).toBeInTheDocument();
    spy.mockRestore();
  });
});

describe("ConnectionError", () => {
  it("explains how to start the service", () => {
    render(<ConnectionError />);

    expect(screen.getByText("無法連線到 SkillHub 服務")).toBeInTheDocument();
    expect(screen.getByText(/dotnet run --project src\/SkillHub\.Web/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "重新整理" })).toBeInTheDocument();
  });
});

describe("App accessibility and US4 navigation", () => {
  it("starts with a skip link to the main landmark", () => {
    vi.mocked(api.skills).mockReturnValue(new Promise(() => {}));
    renderAt("/");

    const skip = screen.getByRole("link", { name: "跳到主要內容" });
    expect(skip).toHaveAttribute("href", "#main-content");
    expect(document.body.querySelector("a, button")).toBe(skip);
    expect(screen.getByRole("main")).toHaveAttribute("id", "main-content");
    expect(screen.getByRole("navigation", { name: "主要導覽" })).toBeInTheDocument();
  });

  it("marks the current page and keeps Skill 目錄 highlighted on the detail page", () => {
    vi.mocked(api.skill).mockReturnValue(new Promise(() => {}));
    renderAt("/skill?path=pr-check%2FSKILL.md");

    const catalogLink = screen.getByRole("link", { name: "Skill 目錄" });
    expect(catalogLink).toHaveClass("is-active");
    expect(catalogLink).not.toHaveAttribute("aria-current");
    expect(screen.getByRole("link", { name: "線上驗證" })).not.toHaveClass("is-active");
  });

  it("sets aria-current on the page in the navigation", () => {
    renderAt("/validate");
    expect(screen.getByRole("link", { name: "線上驗證" })).toHaveAttribute("aria-current", "page");
  });

  it.each([
    [/照範本寫/, "最小可用範本"],
    [/檢查檔案/, "上傳 .md 檔"],
  ])("goes from the home task %s to /validate with focus on %s (US4 情境 3)", async (task, focused) => {
    vi.mocked(api.skills).mockResolvedValue({ kind: "ok", data: catalog(sampleSkills) });
    renderAt("/");

    await userEvent.click(screen.getByRole("link", { name: task }));

    expect(screen.getByRole("heading", { level: 1, name: "線上驗證" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: focused })).toHaveFocus();
  });
});
