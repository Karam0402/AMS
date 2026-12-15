import { NavLink, Outlet } from 'react-router';
import { useAuth } from '../auth/AuthContext';

export function Layout() {
  const { user, roles, logout, can } = useAuth();
  const initial = (user?.displayName ?? '?').trim().charAt(0).toUpperCase();
  const link = ({ isActive }: { isActive: boolean }) => (isActive ? 'active' : undefined);

  return (
    <div className="shell">
      <header className="topbar">
        <NavLink to="/" className="brand" aria-label="AMS home">
          <span className="brand-mark" aria-hidden="true">A</span>
          <span className="brand-name">AMS</span>
        </NavLink>
        <span className="tenant-chip" title={`Organisation code ${user?.tenantCode}`}>{user?.tenantName}</span>
        <div className="topbar-user">
          <span>
            {user?.displayName}
            {roles.length > 0 && ` (${roles.join(', ')})`}
          </span>
          <span className="avatar" aria-hidden="true">{initial}</span>
          <button type="button" className="link-button" onClick={() => void logout()}>Sign out</button>
        </div>
      </header>
      <div className="body">
        <nav className="sidenav" aria-label="Main">
          <p className="group">Workspace</p>
          <span className="soon">Dashboard <small>Later phase</small></span>
          <span className="soon">Assets <small>Later phase</small></span>
          <NavLink to="/records" className={link}>Application setting</NavLink>
          <p className="group">Configuration</p>
          {can('Configuration.Forms.View') && <NavLink to="/forms" className={link}>Forms</NavLink>}
          {can('Configuration.Forms.View') && <NavLink to="/lists" className={link}>Dropdown lists</NavLink>}
          <span className="soon">Dynamic API <small>Swagger</small></span>
          <p className="group">Administration</p>
          <span className="soon">Users and roles <small>Later phase</small></span>
          <span className="soon">Logs and audit <small>Later phase</small></span>
        </nav>
        <main className="main" id="main">
          <Outlet />
        </main>
      </div>
    </div>
  );
}
