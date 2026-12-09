import type { Issue } from "../api/types";

// FR-004：錯誤碼、欄位、行號、原因、建議；行號 0 顯示「—」。所有文字都以 React 文字節點呈現。
export function IssueTable({ title, issues }: { title: string; issues: Issue[] }) {
  return (
    <div className="table-wrap">
      <table aria-label={title}>
        <thead>
          <tr>
            <th>錯誤碼</th>
            <th>欄位</th>
            <th>行號</th>
            <th>原因</th>
            <th>建議</th>
          </tr>
        </thead>
        <tbody>
          {issues.map((issue, i) => (
            <tr key={`${issue.code}-${issue.field}-${issue.line}-${i}`}>
              <td className={issue.severity === "warning" ? "code-warn" : "code-err"}>{issue.code}</td>
              <td className="mono">{issue.field}</td>
              <td>{issue.line > 0 ? issue.line : "—"}</td>
              <td>{issue.message}</td>
              <td>{issue.suggestion}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
