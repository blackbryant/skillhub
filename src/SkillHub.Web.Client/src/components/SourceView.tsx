// FR-004：附行號的原始內容（等寬、可捲到最後一行）。結尾換行不另算一行。
// ui-spec.md 4.3：錯誤／警告所在行以淡底色標示（只用 class，不用行內樣式）
export function splitLines(text: string): string[] {
  const lines = text.split(/\r\n|\n|\r/);
  if (lines.length > 1 && lines[lines.length - 1] === "") lines.pop();
  return lines;
}

const none = new Set<number>();

export function SourceView({
  text,
  errorLines = none,
  warningLines = none,
}: {
  text: string;
  errorLines?: ReadonlySet<number>;
  warningLines?: ReadonlySet<number>;
}) {
  return (
    <div className="source">
      {splitLines(text).map((line, i) => {
        const n = i + 1;
        const mark = errorLines.has(n) ? " is-err" : warningLines.has(n) ? " is-warn" : "";
        return (
          <div className={`source-line${mark}`} key={i}>
            <span className="ln">{n}</span>
            <span>{line}</span>
          </div>
        );
      })}
    </div>
  );
}
