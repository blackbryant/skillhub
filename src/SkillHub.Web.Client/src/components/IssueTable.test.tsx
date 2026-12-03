import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { issue } from "../test-data";
import { IssueTable } from "./IssueTable";

// 006 T039：錯誤／警告表格（FR-004、contracts/ui-pages.md）
describe("IssueTable", () => {
  it("has the five columns and one row per issue", () => {
    render(<IssueTable title="錯誤" issues={[issue("SH-E110"), issue("SH-E112", { field: "version", line: 3 })]} />);

    const table = screen.getByRole("table", { name: "錯誤" });
    expect(within(table).getAllByRole("columnheader").map((h) => h.textContent)).toEqual(["錯誤碼", "欄位", "行號", "原因", "建議"]);
    expect(within(table).getAllByRole("row")).toHaveLength(3);
    expect(within(table).getByText("SH-E112")).toBeInTheDocument();
    expect(within(table).getByText("version")).toBeInTheDocument();
    expect(within(table).getByText("3")).toBeInTheDocument();
    expect(within(table).getByText("SH-E112 的原因")).toBeInTheDocument();
    expect(within(table).getByText("SH-E112 的建議")).toBeInTheDocument();
  });

  it("shows a dash for line 0", () => {
    render(<IssueTable title="錯誤" issues={[issue("SH-E101", { field: "（檔案）", line: 0 })]} />);
    expect(screen.getByText("—")).toBeInTheDocument();
  });

  it("renders messages as text", () => {
    const { container } = render(<IssueTable title="錯誤" issues={[issue("SH-E111", { message: "<script>window.__xss=1</script>" })]} />);
    expect(screen.getByText("<script>window.__xss=1</script>")).toBeInTheDocument();
    expect(container.querySelector("script")).toBeNull();
  });
});
