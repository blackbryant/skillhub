import type { CliTarget } from "../api/types";

export const targetLabels: Record<CliTarget, string> = { claude: "Claude", codex: "Codex", antigravity: "Antigravity" };

export function TargetTags({ targets }: { targets: CliTarget[] }) {
  if (targets.length === 0) return <>—</>;
  return (
    <>
      {targets.map((t) => (
        <span key={t} className="tag">
          {targetLabels[t]}
        </span>
      ))}
    </>
  );
}

/** 讀不到的欄位顯示「—」（FR-002、Edge Cases）。 */
export function orDash(value: string | null | undefined): string {
  return value === null || value === undefined || value === "" ? "—" : value;
}
