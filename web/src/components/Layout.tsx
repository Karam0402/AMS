import { Suspense, useEffect, useRef, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import { useIsFetching, useIsMutating } from '@tanstack/react-query';
import { useAuth } from '../auth/AuthContext';
import { ChangePasswordDialog, MySessionsDialog } from './AccountDialogs';

/**
  A thin bar under the top bar that runs while anything is loading or saving. It waits 150 ms before showing, so quick
  responses do not flicker, and stays at least 300 ms once shown so it never just blinks.
*/
function LoadingBar() {
  const active = useIsFetching() + useIsMutating() > 0;
  const [shown, setShown] = useState(false);
  useEffect(() => {
    const t = setTimeout(() => setShown(active), active ? 150 : 300);
    return () => clearTimeout(t);
  }, [active]);
  return <div className={shown ? 'loading-bar on' : 'loading-bar'} role="progressbar" aria-label="Loading" aria-hidden={!shown} />;
}

/** The signed-in user's menu: account actions and sign out. */
function UserMenu() {
  const { user, roles, logout } = useAuth();
  const [open, setOpen] = useState(false);
  const [dialog, setDialog] = useState<'password' | 'sessions' | null>(null);
  const ref = useRef<HTMLDivElement>(null);
  const initial = (user?.displayName ?? '?').trim().charAt(0).toUpperCase();

  useEffect(() => {
    if (!open) return;
    const close = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setOpen(false); };
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false); };
    document.addEventListener('mousedown', close);
    document.addEventListener('keydown', esc);
    return () => { document.removeEventListener('mousedown', close); document.removeEventListener('keydown', esc); };
  }, [open]);

  return (
    <div className="topbar-user" ref={ref}>
      <button type="button" className="user-button" aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(!open)}>
        <span>{user?.displayName}</span>
        <span className="avatar" aria-hidden="true">{initial}</span>
      </button>
      {open && (
        <div className="menu" role="menu">
          <div className="menu-head">
            <strong>{user?.displayName}</strong>
            <span className="help">{user?.userName} · {user?.tenantCode}</span>
            {roles.length > 0 && <span className="help">{roles.join(', ')}</span>}
          </div>
          <button type="button" role="menuitem" onClick={() => { setDialog('password'); setOpen(false); }}>Change password</button>
          <button type="button" role="menuitem" onClick={() => { setDialog('sessions'); setOpen(false); }}>Where I'm signed in</button>
          <button type="button" role="menuitem" onClick={() => void logout()}>Sign out</button>
        </div>
      )}
      {dialog === 'password' && <ChangePasswordDialog onClose={() => setDialog(null)} />}
      {dialog === 'sessions' && <MySessionsDialog onClose={() => setDialog(null)} />}
    </div>
  );
}

export function Layout() {
  const { user, can } = useAuth();
  const link = ({ isActive }: { isActive: boolean }) => (isActive ? 'active' : undefined);
  const admin = [
    can('Platform.Users.Read') && <NavLink key="u" to="/admin/users" className={link}>Users</NavLink>,
    can('Platform.Roles.Read') && <NavLink key="r" to="/admin/roles" className={link}>Roles</NavLink>,
    can('Platform.Organization.Read') && <NavLink key="o" to="/admin/organisation" className={link}>Organisation</NavLink>,
    can('Platform.Tenant.Manage') && <NavLink key="s" to="/admin/settings" className={link}>Organisation settings</NavLink>,
    (can('Platform.Logs.Read') || can('Platform.Audit.Read')) && <NavLink key="l" to="/admin/logs" className={link}>Logs and audit</NavLink>,
  ].filter(Boolean);
  const wo = can('Maintenance.WorkOrders.Read') || can('Maintenance.WorkOrders.Manage') || can('Maintenance.WorkOrders.Execute');
  const audit = can('Audit.Campaigns.Read') || can('Audit.Campaigns.Manage') || can('Audit.Campaigns.Conduct') || can('Audit.Campaigns.Approve');
  const tickets = can('Ticket.Tickets.Read') || can('Ticket.Tickets.Work') || can('Ticket.Tickets.Raise');

  // Below 860px the menu becomes a drawer opened from the top bar; it closes on every page change.
  const [menuOpen, setMenuOpen] = useState(false);
  const location = useLocation();
  useEffect(() => setMenuOpen(false), [location.pathname, location.search]);
  useEffect(() => {
    if (!menuOpen) return;
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setMenuOpen(false); };
    document.addEventListener('keydown', esc);
    return () => document.removeEventListener('keydown', esc);
  }, [menuOpen]);

  return (
    <div className={menuOpen ? 'shell menu-open' : 'shell'}>
      <header className="topbar">
        <button type="button" className="menu-toggle" aria-label={menuOpen ? 'Close menu' : 'Open menu'} aria-expanded={menuOpen} aria-controls="sidenav" onClick={() => setMenuOpen(!menuOpen)}>
          <span aria-hidden="true" />
        </button>
        <NavLink to="/" className="brand" aria-label="AMS home">
          <img className="brand-logo" src="/brand/ams-logo.png" alt="AMS" width={155} height={36} />
        </NavLink>
        <span className="tenant-chip" title={`Organisation code ${user?.tenantCode}`}>{user?.tenantName}</span>
        <UserMenu />
        <LoadingBar />
      </header>
      <div className="body">
        <nav className="sidenav" id="sidenav" aria-label="Main">
          {can('Reporting.Reports.View') && <NavLink to="/dashboard" className={link}>Dashboard</NavLink>}
          {can('Asset.Assets.Read') && <p className="group">Assets</p>}
          {can('Asset.Assets.Read') && <NavLink to="/assets" end className={link}>Asset register</NavLink>}
          {can('Asset.Assets.Read') && <NavLink to="/assets/setup" className={link}>Asset setup</NavLink>}
          {wo && <p className="group">Maintenance</p>}
          {wo && <NavLink to="/maintenance/work-orders" className={link}>Work orders</NavLink>}
          {wo && <NavLink to="/maintenance/plans" className={link}>Maintenance plans</NavLink>}
          {tickets && <p className="group">Service desk</p>}
          {tickets && <NavLink to="/tickets" end className={link}>Tickets</NavLink>}
          {can('Ticket.Settings.Manage') && <NavLink to="/tickets/settings" className={link}>Desk settings</NavLink>}
          {audit && <p className="group">Asset audit</p>}
          {audit && <NavLink to="/audits" className={link}>Audit campaigns</NavLink>}
          {can('Reporting.Reports.View') && <p className="group">Insights</p>}
          {can('Reporting.Reports.View') && <NavLink to="/reports" className={link}>Reports</NavLink>}
          <p className="group">Workspace</p>
          <NavLink to="/records" className={link}>Application setting</NavLink>
          {(can('Configuration.Forms.View')) && <p className="group">Configuration</p>}
          {can('Configuration.Forms.View') && <NavLink to="/forms" className={link}>Forms</NavLink>}
          {can('Configuration.Forms.View') && <NavLink to="/lists" className={link}>Dropdown lists</NavLink>}
          {admin.length > 0 && <p className="group">Administration</p>}
          {admin}
          {can('System.Tenants.Manage') && <p className="group">Platform</p>}
          {can('System.Tenants.Manage') && <NavLink to="/system/tenants" className={link}>Organisations</NavLink>}
        </nav>
        {menuOpen && <div className="scrim" aria-hidden="true" onClick={() => setMenuOpen(false)} />}
        <main className="main" id="main">
          <Suspense fallback={<p className="help">Loading…</p>}>
            <Outlet />
          </Suspense>
        </main>
      </div>
    </div>
  );
}
