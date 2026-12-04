import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/client";
import { FormatDocPage } from "./FormatDocPage";

// 006 T030、T067：格式說明頁（FR-013、QA analyze F7、Session 2026-12-04 新手摘要）
vi.mock("../api/client", () => ({ api: { formatDoc: vi.fn() } }));
const docMock = vi.mocked(api.formatDoc);

const renderPage = () =>
  render(
    <MemoryRouter>
      <FormatDocPage />
    </MemoryRouter>,
  );

beforeEach(() => {
  docMock.mockReset();
});

describe("FormatDocPage", () => {
  it("renders the format guide with SafeMarkdown and relative links as text", async () => {
    docMock.mockResolvedValue({
      kind: "ok",
      data: { title: "Skill 來源格式（作者說明）", markdown: "# Contract: Skill 來源格式\n\n詳見 [錯誤碼](./error-codes.md) 與 [CLI](./cli-validate.md)。\n" },
    });
    const { container } = renderPage();

    expect(await screen.findByRole("heading", { name: "Contract: Skill 來源格式" })).toBeInTheDocument();
    expect(screen.getByText("錯誤碼").tagName).toBe("SPAN");
    expect(screen.getByText("CLI").tagName).toBe("SPAN");
    expect(container.querySelector("a[href$='.md']")).toBeNull();
  });

  it("shows loading then the connection error", async () => {
    docMock.mockResolvedValue({ kind: "connectionError", reason: "network" });
    renderPage();

    expect(screen.getByText("載入中…")).toBeInTheDocument();
    expect(await screen.findByText("無法連線到 SkillHub 服務")).toBeInTheDocument();
  });

  it("starts with the beginner summary and keeps one h1", async () => {
    docMock.mockResolvedValue({ kind: "ok", data: { title: "Skill 來源格式（作者說明）", markdown: "# Contract: Skill 來源格式\n\n內文\n" } });
    renderPage();

    expect(screen.getByRole("heading", { level: 1, name: "SKILL.md 格式說明" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 2, name: "給新手的 1 分鐘重點摘要" })).toBeInTheDocument();
    const table = screen.getByRole("table", { name: "欄位速查" });
    const keys = within(table).getAllByRole("row").slice(1).map((r) => r.querySelector("td")!.textContent);
    expect(keys).toEqual(["name", "version", "description", "owner", "targets", "min_cli", "scripts"]);
    expect(within(table).getAllByRole("cell", { name: "必填" })).toHaveLength(5);
    expect(within(table).getAllByRole("cell", { name: "選填" })).toHaveLength(2);
    expect(screen.getByRole("link", { name: "前往線上驗證選擇範本 →" })).toHaveAttribute("href", "/validate");
    expect(screen.getByRole("heading", { level: 2, name: "完整格式規範（F01 原文）" })).toBeInTheDocument();

    expect(await screen.findByRole("heading", { level: 2, name: "Contract: Skill 來源格式" })).toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 1 })).toHaveLength(1);
  });
});
