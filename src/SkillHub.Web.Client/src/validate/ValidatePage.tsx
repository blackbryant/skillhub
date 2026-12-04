import { useEffect, useRef, useState, type ChangeEvent } from "react";
import { useLocation } from "react-router-dom";
import { api, type ApiResult } from "../api/client";
import type { ApiErrorBody, OnlineValidationResponse, ValidationResult } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { IssueTable } from "../components/IssueTable";
import { StatusBadge } from "../components/StatusBadge";
import { orDash, TargetTags } from "../components/TargetTags";
import { readInitialFocus } from "../navigation";
import { exceedsLimit, formatBytes, isBlank, isMarkdownFileName, MAX_CONTENT_BYTES, utf8ByteLength } from "./inputLimits";
import { fieldStatuses, isBlocked, requiredFields, type FieldStatus } from "./requiredFields";
import { templates, type SkillTemplate } from "./templates";

// US3、US4、contracts/ui-pages.md「3. 線上驗證」、ui-spec.md 4.4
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

/** 必填欄位清單依據的驗證結果；dirty＝拿到結果後編輯區又被修改。 */
interface Checked {
  result: ValidationResult;
  dirty: boolean;
}

export function ValidatePage() {
  const location = useLocation();
  const [content, setContent] = useState("");
  const [validating, setValidating] = useState(false);
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const [checked, setChecked] = useState<Checked | null>(null);
  const [note, setNote] = useState<string | null>(null);
  const [pending, setPending] = useState<{ template: SkillTemplate; trigger: HTMLButtonElement } | null>(null);

  const firstTemplateRef = useRef<HTMLButtonElement>(null);
  const uploadButtonRef = useRef<HTMLButtonElement>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const editorRef = useRef<HTMLTextAreaElement>(null);

  // US4 情境 3：從首頁「照範本寫」「檢查檔案」進來時指定第一個焦點；直接輸入網址時不搶焦點
  useEffect(() => {
    const focus = readInitialFocus(location.state);
    if (focus === "template") firstTemplateRef.current?.focus();
    if (focus === "upload") uploadButtonRef.current?.focus();
  }, [location.state]);

  const blank = isBlank(content);
  const step = blank ? 1 : checked && !checked.dirty ? 3 : 2;

  function edit(value: string) {
    setContent(value);
    setChecked((c) => (c && !c.dirty ? { ...c, dirty: true } : c));
  }

  function reset(value: string, message: string | null) {
    setContent(value);
    setOutcome(null);
    setChecked(null);
    setNote(message);
  }

  // FR-016：帶入範本只放進編輯區，不自動驗證；已有內容先詢問（US4 情境 5）
  function pickTemplate(template: SkillTemplate, trigger: HTMLButtonElement) {
    if (isBlank(content)) {
      applyTemplate(template);
    } else {
      setPending({ template, trigger });
    }
  }

  function applyTemplate(template: SkillTemplate) {
    reset(template.content, `已帶入「${template.label}」（不會自動驗證）。請依需要修改後按下「驗證」。`);
  }

  function confirmOverwrite() {
    if (!pending) return;
    applyTemplate(pending.template);
    setPending(null);
    editorRef.current?.focus();
  }

  function cancelOverwrite() {
    const trigger = pending?.trigger;
    setPending(null);
    trigger?.focus();
  }

  async function run(request: () => Promise<ApiResult<OnlineValidationResponse>>, fromUpload: boolean) {
    setValidating(true);
    setOutcome(null);
    setNote(null);
    try {
      const r = await request();
      if (r.kind === "ok") {
        // 上傳時把可解碼的內容放進編輯區（US3 情境 3）；非 UTF-8（content=null）保留原本內容
        if (fromUpload && r.data.content !== null) setContent(r.data.content);
        setOutcome({ kind: "result", data: r.data });
        setChecked({ result: r.data.result, dirty: false });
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
    <section aria-labelledby="validate-title">
      <h1 id="validate-title">線上驗證</h1>
      <p className="lead">選擇範本、貼上內容或上傳 .md 檔，按下「驗證」依 F01 規則檢查格式。</p>

      <ol className="stepper" aria-label="操作步驟">
        <Step n={1} active={step === 1} label="帶入範本或上傳" />
        <Step n={2} active={step === 2} label="編輯 SKILL.md 內容" />
        <Step n={3} active={step === 3} label="按下「驗證」看結果" />
      </ol>

      <div className="guided-layout">
        <div className="surface-card">
          <h2 id="template-title">一鍵帶入範本</h2>
          <p className="hint">已有內容時會先詢問是否覆蓋；帶入後不會自動驗證。</p>
          <div className="template-row" role="group" aria-labelledby="template-title">
            {templates.map((t, i) => (
              <button
                key={t.id}
                ref={i === 0 ? firstTemplateRef : undefined}
                type="button"
                className="tpl-btn"
                onClick={(e) => pickTemplate(t, e.currentTarget)}
              >
                {t.label}
              </button>
            ))}
            <button type="button" className="btn-secondary" onClick={() => reset("", null)}>
              清空編輯區
            </button>
          </div>

          <p className="status-note" aria-live="polite" hidden={note === null}>
            {note}
          </p>

          <label htmlFor="skill-md" className="field-label">
            SKILL.md 內容
          </label>
          <textarea
            id="skill-md"
            ref={editorRef}
            className="editor"
            value={content}
            onChange={(e) => edit(e.target.value)}
            spellCheck={false}
            placeholder="點上方範本按鈕帶入，或貼上／上傳你的 SKILL.md 內容…"
          />
          <div className="actions">
            <button type="button" className="btn-primary" onClick={validate} disabled={blank || validating}>
              {validating ? "驗證中…" : "驗證"}
            </button>
            <button ref={uploadButtonRef} type="button" className="btn-secondary" onClick={() => fileInputRef.current?.click()} disabled={validating}>
              上傳 .md 檔
            </button>
            <input
              ref={fileInputRef}
              type="file"
              accept=".md"
              className="sr-file-input"
              tabIndex={-1}
              aria-hidden="true"
              aria-label="上傳 .md 檔"
              onChange={upload}
              disabled={validating}
            />
            {blank && <span className="hint">請輸入或上傳 SKILL.md 內容</span>}
            <span className="byte-count">{formatBytes(utf8ByteLength(content))} / 1 MB</span>
          </div>

          <div aria-live="polite">
            {outcome?.kind === "rejected" && <ApiErrorNotice error={outcome.error} />}
            {outcome?.kind === "requestFailed" && (
              <section className="notice notice-error" role="alert">
                <h2>驗證請求失敗，請稍後再試</h2>
              </section>
            )}
            {outcome?.kind === "result" && <ResultView data={outcome.data} />}
          </div>
        </div>

        <RequiredChecklist checked={checked} />
      </div>

      {pending && (
        <ConfirmDialog
          title="覆蓋目前編輯區內容？"
          description={`編輯區目前已有內容，帶入「${pending.template.label}」將會取代現有文字。`}
          confirmLabel="確定覆蓋"
          onConfirm={confirmOverwrite}
          onCancel={cancelOverwrite}
        />
      )}
    </section>
  );
}

function Step({ n, active, label }: { n: number; active: boolean; label: string }) {
  return (
    <li className={active ? "step-item is-active" : "step-item"} aria-current={active ? "step" : undefined}>
      <span className="step-num" aria-hidden="true">
        {n}
      </span>
      <span className="step-label">{label}</span>
    </li>
  );
}

const statusView: Record<FieldStatus, { mark: string; text: string; className: string }> = {
  unvalidated: { mark: "○", text: "尚未驗證", className: "check-item" },
  unknown: { mark: "—", text: "無法判斷", className: "check-item" },
  pass: { mark: "✓", text: "通過", className: "check-item is-pass" },
  fail: { mark: "✕", text: "未通過", className: "check-item is-fail" },
};

// FR-017、US4 情境 6：清單狀態只來自後端驗證結果；結果過期（內容又改了）就回到「尚未驗證」
function RequiredChecklist({ checked }: { checked: Checked | null }) {
  const current = checked && !checked.dirty ? checked.result : null;
  const statuses = fieldStatuses(current);
  let banner: string;
  if (checked?.dirty) banner = "內容已變更，請重新按「驗證」取得最新的欄位判定。";
  else if (current === null) banner = "尚未驗證。按下「驗證」後，將依 F01 驗證結果標示各欄位是否通過。";
  else if (isBlocked(current)) banner = "檔案或描述資訊區塊無法解析，請先修正區塊格式錯誤後再驗證。";
  else if (Object.values(statuses).every((s) => s === "pass")) banner = "已依最新 F01 驗證結果更新：全部 5 個必填欄位皆通過。";
  else banner = "已依最新 F01 驗證結果更新：請修正標示「未通過」的欄位。";

  return (
    <aside className="surface-card" aria-labelledby="checklist-title">
      <h2 id="checklist-title">必填欄位提示</h2>
      <p className={checked?.dirty ? "checklist-banner is-warn" : "checklist-banner"} aria-live="polite">
        {banner}
      </p>
      <ul className="checklist" aria-label="必填欄位">
        {requiredFields.map(({ key, label }) => {
          const view = statusView[statuses[key]];
          return (
            <li key={key} className={view.className} data-field={key}>
              <span className="check-left">
                <span className="check-mark" aria-hidden="true">
                  {view.mark}
                </span>
                <span>
                  <code>{key}</code>（{label}）
                </span>
              </span>
              <span className="check-state">{view.text}</span>
            </li>
          );
        })}
      </ul>
      <p className="aside-tip">小提醒：scripts 在線上驗證無法確認檔案，會以 SH-W104 警告呈現，不會判定失敗。</p>
    </aside>
  );
}

function ResultView({ data }: { data: OnlineValidationResponse }) {
  const { result } = data;
  return (
    <section className="result-wrap" aria-label="驗證結果">
      <h2>驗證結果</h2>
      <div className="result-head">
        <StatusBadge passed={result.passed} errorCount={result.errors.length} />
        <span className="hint">檔案：{data.fileName}</span>
      </div>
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
          <h3>錯誤（{result.errors.length}）</h3>
          <IssueTable title="錯誤" issues={result.errors} />
        </>
      )}
      {result.warnings.length > 0 && (
        <>
          <h3>警告（{result.warnings.length}）</h3>
          <IssueTable title="警告" issues={result.warnings} />
        </>
      )}
    </section>
  );
}
