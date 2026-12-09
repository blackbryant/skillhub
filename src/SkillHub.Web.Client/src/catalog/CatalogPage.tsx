import { useEffect, useMemo, useRef, useState, type RefObject } from "react";
import { Link } from "react-router-dom";
import { api, type ApiResult } from "../api/client";
import type { CatalogResponse, SkillSummary } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConnectionError } from "../components/ConnectionError";
import { StatusBadge } from "../components/StatusBadge";
import { orDash, TargetTags } from "../components/TargetTags";
import type { ValidateNavState } from "../navigation";
import { emptyFilters, filterSkills, isFiltering, type CliFilter, type Filters, type StatusFilter } from "./filterSkills";

// US1、US4、contracts/ui-pages.md「1. 首頁與 Skill 目錄」、ui-spec.md 4.2
export function detailHref(path: string): string {
  return `/skill?path=${encodeURIComponent(path)}`;
}

const cliOptions: { value: CliFilter; label: string }[] = [
  { value: "all", label: "全部" },
  { value: "claude", label: "Claude" },
  { value: "codex", label: "Codex" },
  { value: "antigravity", label: "Antigravity" },
];

const statusOptions: { value: StatusFilter; label: string }[] = [
  { value: "all", label: "全部" },
  { value: "passed", label: "通過" },
  { value: "failed", label: "失敗" },
];

const templateState: ValidateNavState = { initialFocus: "template" };
const uploadState: ValidateNavState = { initialFocus: "upload" };

export function CatalogPage() {
  const [result, setResult] = useState<ApiResult<CatalogResponse> | null>(null);
  const catalogRef = useRef<HTMLElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    let active = true;
    void api.skills().then((r) => {
      if (active) setResult(r);
    });
    return () => {
      active = false;
    };
  }, []);

  // US4 情境 2：捲到目錄並把游標放進搜尋框（目錄還沒有搜尋框時只捲動）
  function findSkill() {
    catalogRef.current?.scrollIntoView?.({ behavior: "smooth", block: "start" });
    searchRef.current?.focus({ preventScroll: true });
  }

  return (
    <>
      <HomeTasks onFind={findSkill} />
      <section id="catalog-anchor" ref={catalogRef} aria-labelledby="catalog-title">
        {result === null && (
          <>
            <CatalogHead />
            <p aria-live="polite">載入中…</p>
          </>
        )}
        {result?.kind === "connectionError" && (
          <>
            <CatalogHead />
            <ConnectionError />
          </>
        )}
        {result?.kind === "apiError" && (
          <>
            <CatalogHead />
            <ApiErrorNotice error={result.error} />
          </>
        )}
        {result?.kind === "ok" && <CatalogBody catalog={result.data} searchRef={searchRef} />}
      </section>
    </>
  );
}

function HomeTasks({ onFind }: { onFind: () => void }) {
  return (
    <section className="hero-box" aria-labelledby="home-title">
      <div className="hero-head">
        <h1 id="home-title">今天想做什麼？</h1>
        <p className="hero-lead">同一份 SKILL.md，跨 Claude、Codex、Antigravity 共用。</p>
      </div>
      <div className="task-grid">
        <button type="button" className="task-card" onClick={onFind}>
          <TaskContent step={1} title="找 Skill" desc="瀏覽團隊目錄，確認說明、負責人與支援的 CLI。" cta="跳到目錄搜尋 ↓" />
        </button>
        <Link to="/validate" state={templateState} className="task-card">
          <TaskContent step={2} title="照範本寫" desc="前往線上驗證頁挑選範本，修改後再驗證。" cta="前往選擇範本 →" />
        </Link>
        <Link to="/validate" state={uploadState} className="task-card">
          <TaskContent step={3} title="檢查檔案" desc="上傳 .md 檔或貼上內容，依 F01 規則檢查錯誤與建議。" cta="上傳或貼上驗證 →" />
        </Link>
      </div>
    </section>
  );
}

function TaskContent({ step, title, desc, cta }: { step: 1 | 2 | 3; title: string; desc: string; cta: string }) {
  return (
    <>
      <span className="task-top">
        <span className={`task-step task-step-${step}`} aria-hidden="true">
          {step}
        </span>
        <span className="task-title">{title}</span>
      </span>
      <span className="task-desc">{desc}</span>
      <span className="task-cta" aria-hidden="true">
        {cta}
      </span>
    </>
  );
}

function CatalogHead({ count }: { count?: string }) {
  return (
    <div className="section-head">
      <h2 id="catalog-title">Skill 目錄</h2>
      {count !== undefined && (
        <p className="count" aria-live="polite">
          {count}
        </p>
      )}
    </div>
  );
}

function ChipGroup<T extends string>({
  label,
  options,
  value,
  onChange,
}: {
  label: string;
  options: { value: T; label: string }[];
  value: T;
  onChange: (value: T) => void;
}) {
  return (
    <div className="chip-group" role="group" aria-label={label}>
      <span className="chip-label" aria-hidden="true">
        {label}：
      </span>
      {options.map((o) => (
        <button key={o.value} type="button" className="chip" aria-pressed={value === o.value} onClick={() => onChange(o.value)}>
          {o.label}
        </button>
      ))}
    </div>
  );
}

function CatalogBody({ catalog, searchRef }: { catalog: CatalogResponse; searchRef: RefObject<HTMLInputElement | null> }) {
  const [filters, setFilters] = useState<Filters>(emptyFilters);
  const visible = useMemo(() => filterSkills(catalog.skills, filters), [catalog.skills, filters]);

  if (!catalog.skillsRootExists) {
    return (
      <>
        <CatalogHead />
        <section className="notice">
          <h2>Skill 資料夾不存在</h2>
          <p>找不到 {catalog.skillsRoot}。</p>
          <p>
            請用 --skills 指定資料夾，例如：
            <code>dotnet run --project src/SkillHub.Web -- --skills tests/integration/SkillHub.IntegrationTests/Fixtures/seed</code>
          </p>
        </section>
      </>
    );
  }

  if (catalog.skills.length === 0) {
    return (
      <>
        <CatalogHead />
        <section className="notice">
          <h2>目前沒有 Skill</h2>
          <p>
            Skill 資料夾 {catalog.skillsRoot} 裡還沒有 SKILL.md。<Link to="/docs/skill-format">查看 Skill 格式說明</Link>
          </p>
        </section>
      </>
    );
  }

  const total = catalog.skills.length;
  const filtering = isFiltering(filters);
  const clear = () => setFilters(emptyFilters);
  return (
    <>
      <CatalogHead count={filtering ? `顯示 ${visible.length} / ${total} 個 Skill` : `共 ${total} 個 Skill`} />
      <div className="filter-card">
        <div className="filter-top-row">
          <input
            ref={searchRef}
            type="search"
            className="search-input"
            aria-label="搜尋"
            placeholder="搜尋名稱、說明或路徑"
            value={filters.keyword}
            onChange={(e) => setFilters({ ...filters, keyword: e.target.value })}
          />
          {filtering && visible.length > 0 && (
            <button type="button" className="btn-secondary" onClick={clear}>
              清除條件
            </button>
          )}
        </div>
        <div className="filter-row">
          <ChipGroup label="支援的 CLI" options={cliOptions} value={filters.cli} onChange={(cli) => setFilters({ ...filters, cli })} />
          <ChipGroup label="驗證狀態" options={statusOptions} value={filters.status} onChange={(status) => setFilters({ ...filters, status })} />
        </div>
      </div>
      {visible.length === 0 ? (
        <section className="notice">
          <h2>找不到符合條件的 Skill</h2>
          <button type="button" className="btn-secondary" onClick={clear}>
            清除條件
          </button>
        </section>
      ) : (
        <ul className="cards">
          {visible.map((skill) => (
            <SkillCard key={skill.path} skill={skill} />
          ))}
        </ul>
      )}
    </>
  );
}

function SkillCard({ skill }: { skill: SkillSummary }) {
  const { display } = skill;
  const title = display.name ?? skill.path;
  const href = detailHref(skill.path);
  return (
    <li className="card">
      <div className="card-head">
        <h3>
          <Link to={href}>{title}</Link>
        </h3>
        <StatusBadge passed={skill.passed} errorCount={skill.errorCount} />
      </div>
      <p className="card-desc">{orDash(display.description)}</p>
      <div className="card-meta">
        <span>
          版本 <span className="mono">{orDash(display.version)}</span>
        </span>
        <span>
          負責人：<span>{orDash(display.owner)}</span>
        </span>
        {skill.warningCount > 0 && <span className="badge badge-warn">{skill.warningCount} 個警告</span>}
        {skill.hasDuplicateName && <span className="badge badge-warn">名稱重複</span>}
      </div>
      <div className="card-foot">
        <span className="card-cli">
          <span className="visually-hidden">支援的 CLI：</span>
          <TargetTags targets={display.targets} />
        </span>
        <Link to={href} className="card-more" aria-label={`查看 ${title} 詳細`}>
          查看詳細 →
        </Link>
      </div>
    </li>
  );
}
