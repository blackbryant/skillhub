import { Link } from "react-router-dom";

export function NotFoundPage() {
  return (
    <section className="notice">
      <h2>找不到這個頁面</h2>
      <p>
        <Link to="/">回到目錄</Link>
      </p>
    </section>
  );
}
