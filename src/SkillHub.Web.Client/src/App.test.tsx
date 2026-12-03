import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { ConnectionError } from "./components/ConnectionError";
import { ErrorBoundary } from "./components/ErrorBoundary";

// 006 T014：外框、找不到頁面、錯誤邊界、連線失敗（FR-001、FR-011）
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
