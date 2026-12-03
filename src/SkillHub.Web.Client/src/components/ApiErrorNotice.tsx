import type { ApiErrorBody } from "../api/types";

export function ApiErrorNotice({ error }: { error: ApiErrorBody }) {
  return (
    <section className="notice notice-error" role="alert">
      <h2>{error.message}</h2>
      <p>
        {error.suggestion}（{error.code}）
      </p>
    </section>
  );
}
