import { expect, it } from "vitest";

// 006 T013：全專案禁止會把字串當成 HTML 或程式碼執行的寫法（contracts/ui-pages.md、research R8）
const sources = import.meta.glob(["./**/*.ts", "./**/*.tsx", "!./**/*.test.ts", "!./**/*.test.tsx"], {
  query: "?raw",
  import: "default",
  eager: true,
}) as Record<string, string>;

const forbidden = ["dangerouslySetInnerHTML", "innerHTML", "outerHTML", "eval(", "new Function", "document.write"];

it("finds the source files", () => {
  expect(Object.keys(sources).length).toBeGreaterThan(3);
});

it.each(forbidden)("no source file uses %s", (pattern) => {
  const offenders = Object.entries(sources)
    .filter(([, text]) => text.includes(pattern))
    .map(([file]) => file);
  expect(offenders).toEqual([]);
});

// FR-008、ui-spec.md 1.2：CSP 不允許行內樣式——JSX 不得用 style 屬性，JS 不得改 element.style
it.each(["style={", "style=\"", ".style.", "setAttribute(\"style\""])("no source file sets inline style via %s", (pattern) => {
  const offenders = Object.entries(sources)
    .filter(([, text]) => text.includes(pattern))
    .map(([file]) => file);
  expect(offenders).toEqual([]);
});
