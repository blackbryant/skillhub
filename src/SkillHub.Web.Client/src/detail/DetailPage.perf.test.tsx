import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { expect, it, vi } from "vitest";
import { api } from "../api/client";
import { failedDetail, passingDetail } from "../test-data";
import { DetailPage } from "./DetailPage";

// 006 T041：2,000 行以上的指令內容，詳細頁 2 秒內顯示完成，能捲到最後一行（Edge Cases）
vi.mock("../api/client", () => ({ api: { skill: vi.fn() } }));

const longText = Array.from({ length: 2500 }, (_, i) => `第 ${i + 1} 行：步驟說明 **重點** 與 \`code\``).join("\n\n") + "\n\n最後一行-END";

it.each([
  ["rendered body", passingDetail({ body: longText })],
  ["failed with numbered source", failedDetail({ body: longText, source: { status: "ok", text: longText } })],
])("renders a 2,500-line skill within 2 seconds (%s)", async (_label, data) => {
  vi.mocked(api.skill).mockResolvedValue({ kind: "ok", data });
  const started = performance.now();

  render(
    <MemoryRouter initialEntries={["/skill?path=x"]}>
      <DetailPage />
    </MemoryRouter>,
  );
  const last = await screen.findAllByText(/最後一行-END/, undefined, { timeout: 5000 });

  const elapsed = performance.now() - started;
  expect(last.length).toBeGreaterThanOrEqual(1);
  expect(elapsed).toBeLessThan(2000);
});
