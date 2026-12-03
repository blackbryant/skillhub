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
