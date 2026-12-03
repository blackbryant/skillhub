export function StatusBadge({ passed, errorCount }: { passed: boolean; errorCount: number }) {
  return passed ? <span className="badge badge-ok">通過</span> : <span className="badge badge-bad">失敗・{errorCount} 個錯誤</span>;
}
