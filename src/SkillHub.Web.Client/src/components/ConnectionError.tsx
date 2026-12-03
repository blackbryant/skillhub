export function ConnectionError({ onRetry }: { onRetry?: () => void }) {
  return (
    <section className="notice notice-error" role="alert">
      <h2>無法連線到 SkillHub 服務</h2>
      <p>
        請在 repo 根目錄執行 <code>dotnet run --project src/SkillHub.Web</code> 啟動服務，再重新整理此頁。
      </p>
      <button type="button" onClick={onRetry ?? (() => window.location.reload())}>
        重新整理
      </button>
    </section>
  );
}
