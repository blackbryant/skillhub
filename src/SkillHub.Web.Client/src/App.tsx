import { Link, NavLink, Route, Routes } from "react-router-dom";
import { CatalogPage } from "./catalog/CatalogPage";
import { ErrorBoundary } from "./components/ErrorBoundary";
import { NotFoundPage } from "./components/NotFoundPage";
import { DetailPage } from "./detail/DetailPage";
import { FormatDocPage } from "./docs/FormatDocPage";
import { ValidatePage } from "./validate/ValidatePage";

// contracts/ui-pages.md「路由」
export function App() {
  return (
    <div className="app">
      <header className="topbar">
        <Link to="/" className="brand">
          SkillHub
        </Link>
        <nav className="nav">
          <NavLink to="/" end>
            Skill 目錄
          </NavLink>
          <NavLink to="/validate">線上驗證</NavLink>
          <NavLink to="/docs/skill-format">格式說明</NavLink>
        </nav>
      </header>
      <main className="content">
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
