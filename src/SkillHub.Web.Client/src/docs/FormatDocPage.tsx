import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api, type ApiResult } from "../api/client";
import type { FormatDocResponse } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConnectionError } from "../components/ConnectionError";
import { SafeMarkdown } from "../components/SafeMarkdown";
import type { ValidateNavState } from "../navigation";

// FR-013、ui-spec.md 4.5：頁首「新手 1 分鐘重點摘要」（固定文字，依 F01 skill-format.md 整理）＋下方 F01 原文。
// 原文中的相對連結由 SafeMarkdown 以文字呈現（QA analyze F7）
const fieldRows = [
  { key: "name", required: true, rule: "小寫英數與連字號，1–64 字元", example: "pr-check" },
  { key: "version", required: true, rule: "SemVer 2.0.0（不加 v、無前導零）", example: "1.0.0" },
  { key: "description", required: true, rule: "單行文字，1–200 字", example: "提交 PR 前執行編譯與檢查" },
  { key: "owner", required: true, rule: "GitHub 團隊 @組織/團隊，不接受個人帳號", example: '"@example-org/dev-team-a"' },
  { key: "targets", required: true, rule: "至少一個：claude、codex、antigravity", example: "[claude, codex, antigravity]" },
  { key: "min_cli", required: false, rule: "各 CLI 最低版本（鍵須在 targets 內）", example: '{ claude: "2.0" }' },
  { key: "scripts", required: false, rule: "Skill 資料夾內的相對路徑（不會自動執行）", example: "[scripts/check.ps1]" },
];

const templateState: ValidateNavState = { initialFocus: "template" };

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

  return (
    <article className="surface-card" aria-labelledby="format-title">
      <h1 id="format-title">SKILL.md 格式說明</h1>

      <section aria-labelledby="summary-title">
        <h2 id="summary-title">給新手的 1 分鐘重點摘要</h2>
        <p>
          一份 <code>SKILL.md</code> 分成兩段：最上方用兩行 <code>---</code> 包住描述資訊（5 個必填欄位＋2 個選填欄位），下方寫給 AI 看的
          Markdown 指令。
        </p>
        <div className="table-wrap">
          <table aria-label="欄位速查">
            <thead>
              <tr>
                <th>欄位</th>
                <th>必填</th>
                <th>白話規則</th>
                <th>範例</th>
              </tr>
            </thead>
            <tbody>
              {fieldRows.map((row) => (
                <tr key={row.key}>
                  <td className="mono">{row.key}</td>
                  <td>{row.required ? "必填" : "選填"}</td>
                  <td>{row.rule}</td>
                  <td className="mono">{row.example}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <Link to="/validate" state={templateState} className="btn-primary">
          前往線上驗證選擇範本 →
        </Link>
      </section>

      <hr className="doc-divider" />

      <section aria-labelledby="original-title">
        <h2 id="original-title">完整格式規範（F01 原文）</h2>
        {result === null && <p>載入中…</p>}
        {result?.kind === "connectionError" && <ConnectionError />}
        {result?.kind === "apiError" && <ApiErrorNotice error={result.error} />}
        {result?.kind === "ok" && (
          <>
            <p className="hint">{result.data.title}（本頁內的相對連結只以文字顯示）</p>
            <SafeMarkdown markdown={result.data.markdown} demoteHeadings />
          </>
        )}
      </section>
    </article>
  );
}
