import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { api, type ApiResult } from "../api/client";
import type { CliTarget, Issue, SkillDetailResponse, SourceStatus } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConnectionError } from "../components/ConnectionError";
import { IssueTable } from "../components/IssueTable";
import { SafeMarkdown } from "../components/SafeMarkdown";
import { SourceView } from "../components/SourceView";
import { StatusBadge } from "../components/StatusBadge";
import { orDash, targetLabels, TargetTags } from "../components/TargetTags";

// US2、contracts/ui-pages.md「2. Skill 詳細」、ui-spec.md 4.3
const sourceMessages: Record<Exclude<SourceStatus, "ok">, string> = {
  notUtf8: "檔案無法以 UTF-8 顯示",
  empty: "檔案是空的",
  unreadable: "無法讀取檔案",
};

const targetOrder: CliTarget[] = ["claude", "codex", "antigravity"];

export function formatMinCli(minCli: Partial<Record<CliTarget, string>> | undefined): string {
  const parts = targetOrder.filter((t) => minCli?.[t]).map((t) => `${targetLabels[t]} ${minCli![t]}`);
  return parts.length === 0 ? "—" : parts.join("、");
}

const lineSet = (issues: Issue[]) => new Set(issues.filter((i) => i.line > 0).map((i) => i.line));

function BackLink() {
  return (
    <Link to="/">
      <span aria-hidden="true">← </span>回到目錄
    </Link>
  );
}

function SkillNotFound() {
  return (
    <section className="notice">
      <h1>找不到這個 Skill</h1>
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
  if (result === null) return <p aria-live="polite">載入中…</p>;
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
  const title = display.name ?? detail.path;

  return (
    <>
      <nav className="breadcrumb" aria-label="目前位置">
        <BackLink />
        <span aria-hidden="true">›</span>
        <span>{title}</span>
      </nav>

      <article className="surface-card">
        <div className="detail-head">
          <h1>{title}</h1>
          <StatusBadge passed={result.passed} errorCount={result.errors.length} />
        </div>
        <p className="path-text">{detail.path}</p>

        <div className="summary-3">
          <section className="summary-box span-2" aria-labelledby="meta-title">
            <h2 id="meta-title">描述資訊</h2>
            <dl>
              <dt>名稱</dt>
              <dd>{orDash(meta.name)}</dd>
              <dt>版本</dt>
              <dd>{orDash(meta.version)}</dd>
              <dt>說明</dt>
              <dd>{orDash(meta.description)}</dd>
              <dt>負責人</dt>
              <dd>{orDash(meta.owner)}</dd>
              <dt>支援的 CLI</dt>
              <dd>
                <TargetTags targets={meta.targets} />
              </dd>
              <dt>最低版本需求</dt>
              <dd>{formatMinCli(skill?.minCli)}</dd>
            </dl>
          </section>

          <section className="summary-box" aria-labelledby="scripts-title">
            <h2 id="scripts-title">附帶腳本</h2>
            {skill === null ? (
              <p>—</p>
            ) : skill.scripts.length === 0 ? (
              <p>沒有附帶腳本</p>
            ) : (
              <ul>
                {skill.scripts.map((s) => {
                  const fileName = s.split("/").pop() ?? s;
                  return (
                    <li key={s}>
                      {fileName !== s && <code>{fileName}</code>} <span className="script-path">{s}</span>
                    </li>
                  );
                })}
              </ul>
            )}
          </section>
        </div>

        {result.errors.length > 0 && (
          <section aria-labelledby="errors-title">
            <h2 id="errors-title">錯誤（{result.errors.length}）</h2>
            <IssueTable title="錯誤" issues={result.errors} />
          </section>
        )}
        {result.warnings.length > 0 && (
          <section aria-labelledby="warnings-title">
            <h2 id="warnings-title">警告（{result.warnings.length}）</h2>
            <IssueTable title="警告" issues={result.warnings} />
          </section>
        )}

        {source.status !== "ok" && (
          <section className="notice">
            <p>{sourceMessages[source.status]}</p>
          </section>
        )}

        {detail.body !== null && (
          <section aria-labelledby="body-title">
            <h2 id="body-title">指令內容</h2>
            <SafeMarkdown markdown={detail.body} demoteHeadings />
          </section>
        )}

        {!result.passed && source.status === "ok" && source.text !== null && (
          <section aria-labelledby="source-title">
            <h2 id="source-title">原始內容</h2>
            <SourceView text={source.text} errorLines={lineSet(result.errors)} warningLines={lineSet(result.warnings)} />
          </section>
        )}
      </article>
    </>
  );
}
