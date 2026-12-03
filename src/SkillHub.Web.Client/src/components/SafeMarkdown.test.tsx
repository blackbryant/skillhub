import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { SafeMarkdown } from "./SafeMarkdown";

// 006 T013：contracts/ui-pages.md「安全呈現」樣本（FR-008、SC-005）
declare global {
  interface Window {
    __xss?: number;
  }
}

const samples = [
  "<script>window.__xss=1</script>",
  '<img src=x onerror="window.__xss=1">',
  '<svg onload="window.__xss=1"></svg>',
  "段落中的 <img src=x onerror=\"window.__xss=1\"> 內嵌 HTML",
];

describe("SafeMarkdown", () => {
  it.each(samples)("shows raw HTML as text: %s", (sample) => {
    const { container } = render(<SafeMarkdown markdown={`# 標題\n\n${sample}\n`} />);

    expect(container.querySelector("script")).toBeNull();
    expect(container.querySelector("img")).toBeNull();
    expect(container.querySelector("svg")).toBeNull();
    expect(container.querySelector("[onerror],[onload]")).toBeNull();
    expect(container.textContent).toContain(sample.includes("段落") ? "<img src=x onerror=" : sample.slice(0, 10));
    expect(window.__xss).toBeUndefined();
  });

  it.each([
    ["[點我](javascript:window.__xss=1)", "點我"],
    ["[點我](JaVaScRiPt:window.__xss=1)", "點我"],
    ["[點我](data:text/html,<script>window.__xss=1</script>)", "點我"],
    ["[相對](./error-codes.md)", "相對"],
    ["[錨點](#top)", "錨點"],
  ])("renders unsafe or non-web links as plain text: %s", (markdown, text) => {
    const { container, getByText } = render(<SafeMarkdown markdown={markdown} />);

    expect(container.querySelector("a")).toBeNull();
    expect(getByText(text).tagName).toBe("SPAN");
    expect(getByText(text)).not.toHaveAttribute("href");
  });

  it.each(["![x](javascript:window.__xss=1)", "![x](data:image/svg+xml,<svg onload=alert(1)>)"])(
    "never renders an image with a dangerous source: %s",
    (markdown) => {
      const { container } = render(<SafeMarkdown markdown={markdown} />);
      const images = Array.from(container.querySelectorAll("img"));
      expect(images.every((img) => !/^(javascript|data):/i.test(img.getAttribute("src") ?? ""))).toBe(true);
    },
  );

  it("renders ordinary markdown and safe links", () => {
    const { container, getByText } = render(
      <SafeMarkdown markdown={"# 標題\n\n- 項目一\n- 項目二\n\n```bash\necho hi\n```\n\n[文件](https://example.com/docs) [信箱](mailto:dev@example.com)\n"} />,
    );

    expect(container.querySelector("h1")?.textContent).toBe("標題");
    expect(container.querySelectorAll("li")).toHaveLength(2);
    expect(container.querySelector("pre code")?.textContent).toContain("echo hi");
    const link = getByText("文件");
    expect(link.tagName).toBe("A");
    expect(link).toHaveAttribute("href", "https://example.com/docs");
    expect(link).toHaveAttribute("rel", "noopener noreferrer");
    expect(link).toHaveAttribute("target", "_blank");
    expect(getByText("信箱").tagName).toBe("A");
  });
});
