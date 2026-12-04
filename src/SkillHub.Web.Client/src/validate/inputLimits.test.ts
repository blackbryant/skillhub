import { describe, expect, it } from "vitest";
import { exceedsLimit, formatBytes, isBlank, isMarkdownFileName, MAX_CONTENT_BYTES, utf8ByteLength } from "./inputLimits";

// 006 T050：前端輸入檢查（FR-005、contracts/ui-pages.md「3. 線上驗證」）
describe("inputLimits", () => {
  it("counts UTF-8 bytes", () => {
    expect(utf8ByteLength("abc")).toBe(3);
    expect(utf8ByteLength("中文")).toBe(6);
    expect(utf8ByteLength("😀")).toBe(4);
    expect(utf8ByteLength("")).toBe(0);
  });

  it("allows exactly 1,048,576 bytes", () => {
    expect(MAX_CONTENT_BYTES).toBe(1_048_576);
    expect(exceedsLimit("a".repeat(1_048_576))).toBe(false);
    expect(exceedsLimit("a".repeat(1_048_577))).toBe(true);
    expect(exceedsLimit("中".repeat(349_526))).toBe(true);
    expect(exceedsLimit("中".repeat(349_525))).toBe(false);
  });

  it("treats whitespace-only as blank", () => {
    expect(isBlank("")).toBe(true);
    expect(isBlank("  \n\t \r\n")).toBe(true);
    expect(isBlank(" a ")).toBe(false);
  });

  it("accepts .md case-insensitively", () => {
    expect(isMarkdownFileName("SKILL.md")).toBe(true);
    expect(isMarkdownFileName("notes.MD")).toBe(true);
    expect(isMarkdownFileName("a.Md")).toBe(true);
    expect(isMarkdownFileName("SKILL.txt")).toBe(false);
    expect(isMarkdownFileName("SKILL.md.txt")).toBe(false);
    expect(isMarkdownFileName("md")).toBe(false);
    expect(isMarkdownFileName(".md")).toBe(true);
  });

  it("formats the size hint", () => {
    expect(formatBytes(0)).toBe("0 B");
    expect(formatBytes(1023)).toBe("1023 B");
    expect(formatBytes(2048)).toBe("2.0 KB");
    expect(formatBytes(MAX_CONTENT_BYTES)).toBe("1.00 MB");
  });
});
