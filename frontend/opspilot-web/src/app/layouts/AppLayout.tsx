import { Link, NavLink, Outlet } from "react-router";
import { config } from "../../config";

export function AppLayout() {
  return (
    <div className="app">
      <a className="skip-link" href="#main-content">
        Skip to main content
      </a>
      <header className="app-header">
        <Link className="brand" to="/">
          {config.appName}
        </Link>
        <nav aria-label="Primary">
          <ul className="nav-list">
            <li>
              <NavLink to="/" end>
                Home
              </NavLink>
            </li>
          </ul>
        </nav>
      </header>
      <main id="main-content" tabIndex={-1} className="app-main">
        <Outlet />
      </main>
    </div>
  );
}
