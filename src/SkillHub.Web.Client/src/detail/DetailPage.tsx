import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { api, type ApiResult } from "../api/client";
import type { CliTarget, SkillDetailResponse, SourceStatus } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConnectionError } from "../components/ConnectionError";
import { IssueTable } from "../components/IssueTable";
import { SafeMarkdown } from "../components/SafeMarkdown";
import { SourceView } from "../components/SourceView";
import { StatusBadge } from "../components/StatusBadge";
import { orDash, targetLabels, TargetTags } from "../components/TargetTags";

// US2、contracts/ui-pages.md「2. Skill 詳細」
const sourceMessages: Record<Exclude<SourceStatus, "ok">, string> = {
  notUtf8: "檔案無法以 UTF-8 顯示",
  empty: "檔案是空的",
  unreadable: "無法讀取檔案",
};

const targetOrder: CliTarget[] = ["claude", "codex", "gemini"];

export function formatMinCli(minCli: Partial<Record<CliTarget, string>> | undefined): string {
  const parts = targetOrder.filter((t) => minCli?.[t]).map((t) => `${targetLabels[t]} ${minCli![t]}`);
  return parts.length === 0 ? "—" : parts.join("、");
}

function SkillNotFound() {
  return (
    <section className="notice">
      <h2>找不到這個 Skill</h2>
      <p>
        <Link to="/">回到目錄</Link>
      </p>
    </section>
  );
}

export function DetailPage() {
  const [params] = useSearchParams();
  const path = params.get("path");
  const [result, setResult] = useState<ApiResult<SkillDetailResponse> | null>(null);

  useEffect(() => {
    if (!path) return;
    let active = true;
    setResult(null);
    void api.skill(path).then((r) => {
      if (active) setResult(r);
    });
    return () => {
      active = false;
    };
  }, [path]);

  if (!path) return <SkillNotFound />;
  if (result === null) return <p>載入中…</p>;
  if (result.kind === "connectionError") return <ConnectionError />;
  if (result.kind === "apiError") return result.error.code === "SH-E201" ? <SkillNotFound /> : <ApiErrorNotice error={result.error} />;
  return <DetailBody detail={result.data} />;
}

function DetailBody({ detail }: { detail: SkillDetailResponse }) {
  const { result, display, source } = detail;
  const skill = result.skill;
  const meta = skill
    ? { name: skill.name, version: skill.version, description: skill.description, owner: skill.owner, targets: skill.targets }
    : display;

  return (
    <article>
      <h1>{display.name ?? detail.path}</h1>
      <p className="hint">{detail.path}</p>
      <p>
        <StatusBadge passed={result.passed} errorCount={result.errors.length} />
      </p>

      <section>
        <h2>描述資訊</h2>
        <div className="table-wrap">
          <table>
            <tbody>
              <tr>
                <th>名稱</th>
                <td>{orDash(meta.name)}</td>
              </tr>
              <tr>
                <th>版本</th>
                <td>{orDash(meta.version)}</td>
              </tr>
              <tr>
                <th>說明</th>
                <td>{orDash(meta.description)}</td>
              </tr>
              <tr>
                <th>負責人</th>
                <td>{orDash(meta.owner)}</td>
              </tr>
              <tr>
                <th>支援的 CLI</th>
                <td>
                  <TargetTags targets={meta.targets} />
                </td>
              </tr>
              <tr>
                <th>最低版本需求</th>
                <td>{formatMinCli(skill?.minCli)}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>

      <section>
        <h2>附帶腳本</h2>
        {skill === null ? (
          <p>—</p>
        ) : skill.scripts.length === 0 ? (
          <p>沒有附帶腳本</p>
        ) : (
          <ul>
            {skill.scripts.map((s) => (
              <li key={s}>
                <code>{s}</code>
              </li>
            ))}
          </ul>
        )}
      </section>

      {result.errors.length > 0 && (
        <section>
          <h2>錯誤</h2>
          <IssueTable title="錯誤" issues={result.errors} />
        </section>
      )}
      {result.warnings.length > 0 && (
        <section>
          <h2>警告</h2>
          <IssueTable title="警告" issues={result.warnings} />
        </section>
      )}

      {source.status !== "ok" && (
        <section className="notice">
          <p>{sourceMessages[source.status]}</p>
        </section>
      )}

      {detail.body !== null && (
        <section>
          <h2>指令內容</h2>
          <SafeMarkdown markdown={detail.body} />
        </section>
      )}

      {!result.passed && source.status === "ok" && source.text !== null && (
        <section>
          <h2>原始內容</h2>
          <SourceView text={source.text} />
        </section>
      )}
    </article>
  );
}
