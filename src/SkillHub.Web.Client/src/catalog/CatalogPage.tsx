import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api, type ApiResult } from "../api/client";
import type { CatalogResponse, SkillSummary } from "../api/types";
import { ApiErrorNotice } from "../components/ApiErrorNotice";
import { ConnectionError } from "../components/ConnectionError";
import { StatusBadge } from "../components/StatusBadge";
import { orDash, TargetTags } from "../components/TargetTags";
import { emptyFilters, filterSkills, isFiltering, type CliFilter, type Filters, type StatusFilter } from "./filterSkills";

// US1、contracts/ui-pages.md「1. Skill 目錄」
export function detailHref(path: string): string {
  return `/skill?path=${encodeURIComponent(path)}`;
}

export function CatalogPage() {
  const [result, setResult] = useState<ApiResult<CatalogResponse> | null>(null);

  useEffect(() => {
    let active = true;
    void api.skills().then((r) => {
      if (active) setResult(r);
    });
    return () => {
      active = false;
    };
  }, []);

  return (
    <section>
      <h1>Skill 目錄</h1>
      {result === null && <p>載入中…</p>}
      {result?.kind === "connectionError" && <ConnectionError />}
      {result?.kind === "apiError" && <ApiErrorNotice error={result.error} />}
      {result?.kind === "ok" && <CatalogBody catalog={result.data} />}
    </section>
  );
}

function CatalogBody({ catalog }: { catalog: CatalogResponse }) {
  const [filters, setFilters] = useState<Filters>(emptyFilters);
  const visible = useMemo(() => filterSkills(catalog.skills, filters), [catalog.skills, filters]);

  if (!catalog.skillsRootExists) {
    return (
      <section className="notice">
        <h2>Skill 資料夾不存在</h2>
        <p>找不到 {catalog.skillsRoot}。</p>
        <p>
          請用 --skills 指定資料夾，例如：
          <code>dotnet run --project src/SkillHub.Web -- --skills tests/integration/SkillHub.IntegrationTests/Fixtures/seed</code>
        </p>
      </section>
    );
  }

  if (catalog.skills.length === 0) {
    return (
      <section className="notice">
        <h2>目前沒有 Skill</h2>
        <p>
          Skill 資料夾 {catalog.skillsRoot} 裡還沒有 SKILL.md。<Link to="/docs/skill-format">查看 Skill 格式說明</Link>
        </p>
      </section>
    );
  }

  const total = catalog.skills.length;
  return (
    <>
      <div className="toolbar">
        <input
          type="search"
          aria-label="搜尋"
          placeholder="搜尋名稱、說明或路徑"
          value={filters.keyword}
          onChange={(e) => setFilters({ ...filters, keyword: e.target.value })}
        />
        <label>
          支援的 CLI{" "}
          <select aria-label="支援的 CLI" value={filters.cli} onChange={(e) => setFilters({ ...filters, cli: e.target.value as CliFilter })}>
            <option value="all">全部</option>
            <option value="claude">Claude</option>
            <option value="codex">Codex</option>
            <option value="gemini">Gemini</option>
          </select>
        </label>
        <label>
          驗證狀態{" "}
          <select aria-label="驗證狀態" value={filters.status} onChange={(e) => setFilters({ ...filters, status: e.target.value as StatusFilter })}>
            <option value="all">全部</option>
            <option value="passed">通過</option>
            <option value="failed">失敗</option>
          </select>
        </label>
      </div>
      <p className="count">{isFiltering(filters) ? `顯示 ${visible.length} / ${total} 個 Skill` : `共 ${total} 個 Skill`}</p>
      {visible.length === 0 ? (
        <section className="notice">
          <h2>找不到符合條件的 Skill</h2>
          <button type="button" onClick={() => setFilters(emptyFilters)}>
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
  return (
    <li className="card">
      <h3>
        <Link to={detailHref(skill.path)}>{display.name ?? skill.path}</Link>
      </h3>
      <div>
        <StatusBadge passed={skill.passed} errorCount={skill.errorCount} />{" "}
        {skill.warningCount > 0 && <span className="badge badge-warn">{skill.warningCount} 個警告</span>}{" "}
        {skill.hasDuplicateName && <span className="badge badge-warn">名稱重複</span>}
      </div>
      <dl>
        <dt>版本</dt>
        <dd>{orDash(display.version)}</dd>
        <dt>說明</dt>
        <dd>{orDash(display.description)}</dd>
        <dt>負責人</dt>
        <dd>{orDash(display.owner)}</dd>
        <dt>支援的 CLI</dt>
        <dd>
          <TargetTags targets={display.targets} />
        </dd>
      </dl>
    </li>
  );
}
