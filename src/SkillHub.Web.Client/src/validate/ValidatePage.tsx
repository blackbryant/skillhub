import { useState, type ChangeEvent } from "react";
import { api, type ApiResult } from "../api/client";
import type { ApiErrorBody, OnlineValidationResponse } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { IssueTable } from "../components/IssueTable";
import { StatusBadge } from "../components/StatusBadge";
import { orDash, TargetTags } from "../components/TargetTags";
import { exceedsLimit, isBlank, isMarkdownFileName, MAX_CONTENT_BYTES } from "./inputLimits";

// US3、contracts/ui-pages.md「3. 線上驗證」
const tooLarge: ApiErrorBody = {
  code: "SH-E202",
  message: "內容超過 1 MB（1,048,576 bytes）上限",
  suggestion: "縮短內容，或在本機用 skillhub validate 驗證",
};

const notMarkdown: ApiErrorBody = {
  code: "SH-E203",
  message: "只接受副檔名為 .md 的單一文字檔",
  suggestion: "改上傳 SKILL.md",
};

type Outcome =
  | { kind: "result"; data: OnlineValidationResponse }
  | { kind: "rejected"; error: ApiErrorBody }
  | { kind: "requestFailed" };

export function ValidatePage() {
  const [content, setContent] = useState("");
  const [validating, setValidating] = useState(false);
  const [outcome, setOutcome] = useState<Outcome | null>(null);

  const blank = isBlank(content);

  async function run(request: () => Promise<ApiResult<OnlineValidationResponse>>, fromUpload: boolean) {
    setValidating(true);
    setOutcome(null);
    try {
      const r = await request();
      if (r.kind === "ok") {
        // 上傳時把可解碼的內容放進編輯區（US3 情境 3）；非 UTF-8（content=null）保留原本內容
        if (fromUpload && r.data.content !== null) setContent(r.data.content);
        setOutcome({ kind: "result", data: r.data });
      } else if (r.kind === "apiError") {
        setOutcome({ kind: "rejected", error: r.error });
      } else {
        setOutcome({ kind: "requestFailed" });
      }
    } finally {
      setValidating(false);
    }
  }

  function validate() {
    if (blank || validating) return;
    if (exceedsLimit(content)) {
      setOutcome({ kind: "rejected", error: tooLarge });
      return;
    }

    void run(() => api.validateText(content), false);
  }

  function upload(e: ChangeEvent<HTMLInputElement>) {
    const files = e.target.files;
    const file = files && files.length === 1 ? files[0] : null;
    e.target.value = "";
    if (!file || !isMarkdownFileName(file.name)) {
      setOutcome({ kind: "rejected", error: notMarkdown });
      return;
    }

    if (file.size > MAX_CONTENT_BYTES) {
      setOutcome({ kind: "rejected", error: tooLarge });
      return;
    }

    void run(() => api.validateUpload(file), true);
  }

  return (
    <section>
      <h1>線上驗證</h1>
      <label htmlFor="skill-md">SKILL.md 內容</label>
      <textarea id="skill-md" className="editor" value={content} onChange={(e) => setContent(e.target.value)} spellCheck={false} />
      <div className="actions">
        <button type="button" onClick={validate} disabled={blank || validating}>
          {validating ? "驗證中…" : "驗證"}
        </button>
        <label className="upload">
          上傳 .md 檔
          <input type="file" accept=".md" onChange={upload} disabled={validating} />
        </label>
        {blank && <span className="hint">請輸入或上傳 SKILL.md 內容</span>}
      </div>

      {outcome?.kind === "rejected" && <ApiErrorNotice error={outcome.error} />}
      {outcome?.kind === "requestFailed" && (
        <section className="notice notice-error" role="alert">
          <h2>驗證請求失敗，請稍後再試</h2>
        </section>
      )}
      {outcome?.kind === "result" && <ResultView data={outcome.data} />}
    </section>
  );
}

function ResultView({ data }: { data: OnlineValidationResponse }) {
  const { result } = data;
  return (
    <section aria-label="驗證結果">
      <h2>驗證結果</h2>
      <p className="hint">檔案：{data.fileName}</p>
      <p>
        <StatusBadge passed={result.passed} errorCount={result.errors.length} />
      </p>
      {result.skill && (
        <div className="table-wrap">
          <table>
            <tbody>
              <tr>
                <th>名稱</th>
                <td>{result.skill.name}</td>
              </tr>
              <tr>
                <th>版本</th>
                <td>{result.skill.version}</td>
              </tr>
              <tr>
                <th>負責人</th>
                <td>{orDash(result.skill.owner)}</td>
              </tr>
              <tr>
                <th>支援的 CLI</th>
                <td>
                  <TargetTags targets={result.skill.targets} />
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      )}
      {result.errors.length > 0 && (
        <>
          <h3>錯誤</h3>
          <IssueTable title="錯誤" issues={result.errors} />
        </>
      )}
      {result.warnings.length > 0 && (
        <>
          <h3>警告</h3>
          <IssueTable title="警告" issues={result.warnings} />
        </>
      )}
    </section>
  );
}
