import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { SourceView } from "./SourceView";

// 006 T039：附行號的原始內容（FR-004）
describe("SourceView", () => {
  it("numbers every line and keeps the last one", () => {
    const { container } = render(<SourceView text={"---\nname: demo\n---\n最後一行\n"} />);

    const lines = container.querySelectorAll(".source-line");
    expect(lines).toHaveLength(4);
    expect(lines[0].querySelector(".ln")?.textContent).toBe("1");
    expect(lines[3].textContent).toBe("4最後一行");
  });

  it("keeps a last line without trailing newline and blank lines", () => {
    const { container } = render(<SourceView text={"a\n\nb"} />);
    expect(container.querySelectorAll(".source-line")).toHaveLength(3);
  });

  it("shows HTML as text", () => {
    const { container } = render(<SourceView text={'<img src=x onerror="window.__xss=1">'} />);
    expect(screen.getByText('<img src=x onerror="window.__xss=1">')).toBeInTheDocument();
    expect(container.querySelector("img")).toBeNull();
  });

  it("highlights error and warning lines with classes only", () => {
    const { container } = render(<SourceView text={"a\nb\nc"} errorLines={new Set([2])} warningLines={new Set([2, 3])} />);
    const lines = container.querySelectorAll(".source-line");
    expect(lines[0].className).toBe("source-line");
    expect(lines[1].className).toBe("source-line is-err");
    expect(lines[2].className).toBe("source-line is-warn");
    expect(container.querySelector("[style]")).toBeNull();
  });
});
