import { useEffect, useState } from "react";
import { api, type ApiResult } from "../api/client";
import type { FormatDocResponse } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConnectionError } from "../components/ConnectionError";
import { SafeMarkdown } from "../components/SafeMarkdown";

// FR-013：顯示內嵌的 F01 skill-format.md；相對連結由 SafeMarkdown 以文字呈現（QA analyze F7）
export function FormatDocPage() {
  const [result, setResult] = useState<ApiResult<FormatDocResponse> | null>(null);

  useEffect(() => {
    let active = true;
    void api.formatDoc().then((r) => {
      if (active) setResult(r);
    });
    return () => {
      active = false;
    };
  }, []);

  if (result === null) return <p>載入中…</p>;
  if (result.kind === "connectionError") return <ConnectionError />;
  if (result.kind === "apiError") return <ApiErrorNotice error={result.error} />;
  return (
    <section>
      <p className="hint">{result.data.title}（本頁內的相對連結只以文字顯示）</p>
      <SafeMarkdown markdown={result.data.markdown} />
    </section>
  );
}
