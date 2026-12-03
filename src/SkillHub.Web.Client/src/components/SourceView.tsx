// FR-004：附行號的原始內容（等寬、可捲到最後一行）。結尾換行不另算一行。
export function splitLines(text: string): string[] {
  const lines = text.split(/\r\n|\n|\r/);
  if (lines.length > 1 && lines[lines.length - 1] === "") lines.pop();
  return lines;
}

export function SourceView({ text }: { text: string }) {
  return (
    <div className="source">
      {splitLines(text).map((line, i) => (
        <div className="source-line" key={i}>
          <span className="ln">{i + 1}</span>
          <span>{line}</span>
        </div>
      ))}
    </div>
  );
}
