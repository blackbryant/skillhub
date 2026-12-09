import { fireEvent, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { expect, it, vi } from "vitest";
import { api } from "../api/client";
import type { CliTarget } from "../api/types";
import { catalog, summary } from "../test-data";
import { CatalogPage } from "./CatalogPage";

// 006 T056（SC-002）：50 筆目錄渲染與每次搜尋／篩選反應 < 0.5 秒
vi.mock("../api/client", () => ({ api: { skills: vi.fn() } }));

const targets: CliTarget[][] = [["claude"], ["codex"], ["antigravity"], ["claude", "codex", "antigravity"]];
const skills = Array.from({ length: 50 }, (_, i) =>
  summary(`team-${i % 5}/skill-${String(i).padStart(2, "0")}/SKILL.md`, { passed: i % 7 !== 0, errorCount: i % 7 === 0 ? 1 : 0 }, {
    name: `skill-${String(i).padStart(2, "0")}`,
    description: `第 ${i} 個測試用 Skill 的說明`,
    targets: targets[i % 4],
  }),
);

function timed(action: () => void): number {
  const started = performance.now();
  action();
  return performance.now() - started;
}

it("renders 50 skills and reacts to search and filters within 0.5 seconds", async () => {
  vi.mocked(api.skills).mockResolvedValue({ kind: "ok", data: catalog(skills) });
  const started = performance.now();
  render(
    <MemoryRouter>
      <CatalogPage />
    </MemoryRouter>,
  );
  await screen.findByText("共 50 個 Skill");
  expect(performance.now() - started).toBeLessThan(500);
  expect(screen.getAllByRole("listitem")).toHaveLength(50);

  const search = screen.getByRole("searchbox", { name: "搜尋" });
  const cli = within(screen.getByRole("group", { name: "支援的 CLI" }));
  const status = within(screen.getByRole("group", { name: "驗證狀態" }));

  expect(timed(() => fireEvent.change(search, { target: { value: "skill-1" } }))).toBeLessThan(500);
  expect(screen.getAllByRole("listitem")).toHaveLength(10);
  expect(timed(() => fireEvent.change(search, { target: { value: "" } }))).toBeLessThan(500);
  expect(timed(() => fireEvent.click(cli.getByRole("button", { name: "Antigravity" })))).toBeLessThan(500);
  expect(screen.getAllByRole("listitem")).toHaveLength(24);
  expect(timed(() => fireEvent.click(status.getByRole("button", { name: "失敗" })))).toBeLessThan(500);
  expect(timed(() => fireEvent.click(cli.getByRole("button", { name: "全部" })))).toBeLessThan(500);
  expect(screen.getAllByRole("listitem")).toHaveLength(8);
});
