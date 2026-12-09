import { Link, NavLink, Route, Routes, useLocation } from "react-router-dom";
import { CatalogPage } from "./catalog/CatalogPage";
import { ErrorBoundary } from "./components/ErrorBoundary";
import { NotFoundPage } from "./components/NotFoundPage";
import { DetailPage } from "./detail/DetailPage";
import { FormatDocPage } from "./docs/FormatDocPage";
import { ValidatePage } from "./validate/ValidatePage";

const activeClass = ({ isActive }: { isActive: boolean }) => (isActive ? "is-active" : undefined);

// contracts/ui-pages.md「路由」、ui-spec.md 4.1（導覽列、跳到主要內容）
export function App() {
  const { pathname } = useLocation();
  // 詳細頁屬於目錄：「Skill 目錄」維持啟用樣式（aria-current 仍只標在所在頁面）
  const catalogClass = ({ isActive }: { isActive: boolean }) => (isActive || pathname === "/skill" ? "is-active" : undefined);

  return (
    <div className="app">
      <a href="#main-content" className="skip-link">
        跳到主要內容
      </a>
      <header className="topbar">
        <div className="topbar-inner">
          <Link to="/" className="brand">
            <span className="brand-dot" aria-hidden="true">
              S
            </span>
            SkillHub
          </Link>
          <nav className="nav" aria-label="主要導覽">
            <NavLink to="/" end className={catalogClass}>
              Skill 目錄
            </NavLink>
            <NavLink to="/validate" className={activeClass}>
              線上驗證
            </NavLink>
            <NavLink to="/docs/skill-format" className={activeClass}>
              格式說明
            </NavLink>
          </nav>
        </div>
      </header>
      <main id="main-content" className="content" tabIndex={-1}>
        <ErrorBoundary>
          <Routes>
            <Route path="/" element={<CatalogPage />} />
            <Route path="/skill" element={<DetailPage />} />
            <Route path="/validate" element={<ValidatePage />} />
            <Route path="/docs/skill-format" element={<FormatDocPage />} />
            <Route path="*" element={<NotFoundPage />} />
          </Routes>
        </ErrorBoundary>
      </main>
    </div>
  );
}
