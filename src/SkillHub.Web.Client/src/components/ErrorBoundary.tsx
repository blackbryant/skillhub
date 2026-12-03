import { Component, type ReactNode } from "react";

interface State {
  failed: boolean;
}

/** 任何頁面丟出例外時，顯示訊息與重新整理按鈕，不留空白頁（FR-011）。 */
export class ErrorBoundary extends Component<{ children: ReactNode }, State> {
  state: State = { failed: false };

  static getDerivedStateFromError(): State {
    return { failed: true };
  }

  render() {
    if (!this.state.failed) return this.props.children;
    return (
      <section className="notice notice-error" role="alert">
        <h2>畫面發生錯誤</h2>
        <p>請重新整理頁面；若持續發生，查看啟動 SkillHub 的終端機訊息。</p>
        <button type="button" onClick={() => window.location.reload()}>
          重新整理
        </button>
      </section>
    );
  }
}
