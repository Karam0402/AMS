import { useEffect, useRef, useState, type ReactNode } from 'react';
import { NavLink, useLocation } from 'react-router';
import { useAuth } from '../auth/AuthContext';

/*
  The main menu: a search box, quick links, then sections that fold open. A section opens by itself when it holds the
  current page; which sections are open is remembered on this device. Typing in the search box shows every matching
  page across sections.
*/

type Item = { to: string; label: string; end?: boolean; show: boolean; children?: Item[] };
type Section = { key: string; label: string; icon: ReactNode; items: Item[] };

const STORE = 'ams.nav.open';

const svg = (d: ReactNode) => (
  <svg className="nav-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">{d}</svg>
);
export const Icons = {
  star: svg(<path d="M12 3.5l2.6 5.3 5.9.9-4.3 4.1 1 5.8-5.2-2.7-5.2 2.7 1-5.8-4.3-4.1 5.9-.9z" fill="currentColor" stroke="none" />),
  ticket: svg(<><path d="M3 8a2 2 0 0 0 2-2h14a2 2 0 0 0 2 2v2a2 2 0 0 0 0 4v2a2 2 0 0 0-2 2H5a2 2 0 0 0-2-2v-2a2 2 0 0 0 0-4z" /><path d="M9 6v12" strokeDasharray="2 2" /></>),
  dashboard: svg(<><rect x="3" y="3" width="8" height="10" rx="1.5" /><rect x="13" y="3" width="8" height="6" rx="1.5" /><rect x="13" y="11" width="8" height="10" rx="1.5" /><rect x="3" y="15" width="8" height="6" rx="1.5" /></>),
  laptop: svg(<><rect x="4" y="5" width="16" height="11" rx="1.5" /><path d="M2 19h20" /></>),
  wrench: svg(<><rect x="3" y="4" width="18" height="17" rx="2" /><path d="M3 9h18M8 2v4M16 2v4" /><path d="m9 15 2 2 4-4" /></>),
  help: svg(<><circle cx="12" cy="12" r="9" /><path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.7.3-1 .9-1 1.7" /><path d="M12 17h.01" /></>),
  scan: svg(<><path d="M4 8V5a1 1 0 0 1 1-1h3M16 4h3a1 1 0 0 1 1 1v3M20 16v3a1 1 0 0 1-1 1h-3M8 20H5a1 1 0 0 1-1-1v-3" /><path d="M7 12h10" /></>),
  report: svg(<><path d="M9 4h6v3H9z" /><path d="M8 5H6a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1h-2" /><path d="M9 17v-3M12 17v-6M15 17v-4" /></>),
  sliders: svg(<><path d="M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M20 18h0" /><circle cx="16" cy="6" r="2" /><circle cx="10" cy="12" r="2" /><circle cx="18" cy="18" r="2" /></>),
  admin: svg(<><circle cx="12" cy="7" r="4" /><path d="M4 21a8 8 0 0 1 16 0" /></>),
  logs: svg(<><path d="M9 4h6v3H9z" /><path d="M8 5H6a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1h-2" /><path d="m9 14 2 2 4-4" /></>),
  building: svg(<><rect x="5" y="3" width="14" height="18" rx="1.5" /><path d="M9 7h2M13 7h2M9 11h2M13 11h2M10 21v-4h4v4" /></>),
  search: <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="m20 20-3.5-3.5" /></svg>,
  chevron: <svg className="nav-chevron" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m9 6 6 6-6 6" /></svg>,
};

function readOpen(): Record<string, boolean> {
  try { return JSON.parse(localStorage.getItem(STORE) ?? '{}') as Record<string, boolean>; } catch { return {}; }
}

/**
  collapsed: the menu is a slim strip of icons. Quick links stay one click away; a section icon opens a small panel
  with that section's pages; the search icon expands the menu and puts the cursor in the search box.
*/
export function SideNav({ collapsed = false, onExpand }: { collapsed?: boolean; onExpand?: () => void }) {
  const { can } = useAuth();
  const location = useLocation();
  const any = (...p: string[]) => p.some(can);

  const quick: (Item & { icon: ReactNode })[] = [
    { to: '/tickets?raise=1', label: 'Raise a ticket', icon: Icons.ticket, show: any('Ticket.Tickets.Raise', 'Ticket.Tickets.Work') },
    { to: '/dashboard', label: 'Dashboard', icon: Icons.dashboard, show: can('Reporting.Reports.View') },
    { to: '/assets', label: 'Asset register', icon: Icons.laptop, end: true, show: can('Asset.Assets.Read') },
  ].filter((i) => i.show);

  const sections: Section[] = ([
    { key: 'assets', label: 'Asset management', icon: Icons.laptop, items: [
      { to: '/assets', label: 'Asset register', end: true, show: can('Asset.Assets.Read') },
      { to: '/assets/setup', label: 'Asset setup', show: can('Asset.Assets.Read') },
    ] },
    { key: 'maintenance', label: 'Schedules & maintenance', icon: Icons.wrench, items: [
      { to: '/maintenance/work-orders', label: 'Work orders', show: any('Maintenance.WorkOrders.Read', 'Maintenance.WorkOrders.Manage', 'Maintenance.WorkOrders.Execute') },
      { to: '/maintenance/plans', label: 'Maintenance plans', show: any('Maintenance.WorkOrders.Read', 'Maintenance.WorkOrders.Manage', 'Maintenance.WorkOrders.Execute') },
    ] },
    { key: 'desk', label: 'Help desk', icon: Icons.help, items: [
      { to: '/tickets', label: 'Tickets', end: true, show: any('Ticket.Tickets.Read', 'Ticket.Tickets.Work', 'Ticket.Tickets.Raise') },
      { to: '/tickets/settings', label: 'Desk settings', show: can('Ticket.Settings.Manage') },
    ] },
    { key: 'audit', label: 'Asset audit', icon: Icons.scan, items: [
      { to: '/audits', label: 'Audit campaigns', show: any('Audit.Campaigns.Read', 'Audit.Campaigns.Manage', 'Audit.Campaigns.Conduct', 'Audit.Campaigns.Approve') },
    ] },
    { key: 'reports', label: 'Reports', icon: Icons.report, items: [
      { to: '/dashboard', label: 'Dashboard', show: can('Reporting.Reports.View') },
      { to: '/reports', label: 'All reports', show: can('Reporting.Reports.View') },
    ] },
    { key: 'config', label: 'Configuration', icon: Icons.sliders, items: [
      { to: '/records', label: 'Application setting', show: true },
      { to: '/forms', label: 'Forms', show: can('Configuration.Forms.View') },
      { to: '/lists', label: 'Dropdown lists', show: can('Configuration.Forms.View') },
    ] },
    { key: 'admin', label: 'Administration', icon: Icons.admin, items: [
      { to: '/admin/users', label: 'Users', show: can('Platform.Users.Read') },
      { to: '/admin/roles', label: 'Roles', show: can('Platform.Roles.Read') },
      { to: '/admin/masters', label: 'Application Master', show: can('Platform.Organization.Read'), children: [
        { to: '/admin/masters/locations', label: 'Locations', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/departments', label: 'Departments', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/categories', label: 'Categories', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/statuses', label: 'Statuses', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/vendors', label: 'Vendors', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/brands', label: 'Brands', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/models', label: 'Models', show: can('Platform.Organization.Read') },
        { to: '/admin/masters/companies', label: 'Companies', show: can('Platform.Organization.Read') },
      ] },
      { to: '/admin/settings', label: 'Organisation settings', show: can('Platform.Tenant.Manage') },
    ] },
    { key: 'logs', label: 'System logs', icon: Icons.logs, items: [
      { to: '/admin/logs', label: 'Logs and audit', show: any('Platform.Logs.Read', 'Platform.Audit.Read') },
    ] },
    { key: 'platform', label: 'Platform', icon: Icons.building, items: [
      { to: '/system/tenants', label: 'Organisations', show: can('System.Tenants.Manage') },
    ] },
  ] as Section[]).map((s) => ({ ...s, items: s.items.map((i) => (i.children ? { ...i, children: i.children.filter((c) => c.show) } : i)).filter((i) => i.show && (!i.children || i.children.length > 0)) })).filter((s) => s.items.length > 0);
  const leaves = (s: Section) => s.items.flatMap((i) => i.children ?? [i]);
  const matchPath = (i: Item) => (i.end ? location.pathname === i.to : location.pathname.startsWith(i.to));

  const [open, setOpen] = useState<Record<string, boolean>>(readOpen);
  const [query, setQuery] = useState('');
  const term = query.trim().toLowerCase();

  // Open the section that holds the current page.
  const current = sections.find((s) => leaves(s).some(matchPath))?.key;
  const currentGroup = sections.flatMap((s) => s.items).find((i) => i.children?.some(matchPath))?.to;
  useEffect(() => {
    if (current && open[current] === undefined) setOpen((o) => ({ ...o, [current]: true }));
    if (currentGroup && open[currentGroup] === undefined) setOpen((o) => ({ ...o, [currentGroup]: true }));
  }, [current, currentGroup, open]);
  useEffect(() => { localStorage.setItem(STORE, JSON.stringify(open)); }, [open]);

  const quickOpen = open.quick ?? true;
  const toggle = (key: string, fallback = false) => setOpen((o) => ({ ...o, [key]: !(o[key] ?? fallback) }));
  const link = ({ isActive }: { isActive: boolean }) => (isActive ? 'nav-item active' : 'nav-item');

  const matches = term
    ? sections.flatMap((s) => s.items.flatMap((i) => (i.children ? i.children.map((c) => ({ ...c, group: i.label })) : [{ ...i, group: '' }]))
      .filter((i) => i.label.toLowerCase().includes(term) || i.group.toLowerCase().includes(term) || s.label.toLowerCase().includes(term)).map((i) => ({ ...i, section: s })))
    : [];

  const [flyout, setFlyout] = useState<string | null>(null);
  const railRef = useRef<HTMLDivElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);
  useEffect(() => setFlyout(null), [location.pathname, collapsed]);
  useEffect(() => {
    if (!flyout) return;
    const close = (e: MouseEvent) => { if (!railRef.current?.contains(e.target as Node)) setFlyout(null); };
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setFlyout(null); };
    document.addEventListener('mousedown', close);
    document.addEventListener('keydown', esc);
    return () => { document.removeEventListener('mousedown', close); document.removeEventListener('keydown', esc); };
  }, [flyout]);
  const [focusSearch, setFocusSearch] = useState(false);
  useEffect(() => {
    if (!collapsed && focusSearch) { searchRef.current?.focus(); setFocusSearch(false); }
  }, [collapsed, focusSearch]);

  if (collapsed) {
    const railLink = ({ isActive }: { isActive: boolean }) => (isActive ? 'rail-btn active' : 'rail-btn');
    return (
      <div className="rail" ref={railRef}>
        <button type="button" className="rail-btn" title="Search the menu" aria-label="Search the menu" onClick={() => { setFocusSearch(true); onExpand?.(); }}>{Icons.search}</button>
        {quick.map((q) => (
          <NavLink key={q.to} to={q.to} end={q.end} className={q.to.includes('?') ? 'rail-btn' : railLink} title={q.label} aria-label={q.label}>{q.icon}</NavLink>
        ))}
        <hr className="nav-divider" />
        {sections.map((s) => (
          <div key={s.key} className="rail-section">
            <button type="button" className={s.key === current ? 'rail-btn current' : 'rail-btn'} title={s.label} aria-label={s.label}
              aria-haspopup="menu" aria-expanded={flyout === s.key} onClick={() => setFlyout(flyout === s.key ? null : s.key)}>
              {s.icon}
            </button>
            {flyout === s.key && (
              <div className="rail-flyout" role="menu" aria-label={s.label}>
                <p className="rail-flyout-title">{s.label}</p>
                {s.items.map((i) => i.children ? (
                  <div key={i.to} className="rail-flyout-group">
                    <p className="rail-flyout-sub">{i.label}</p>
                    {i.children.map((c) => <NavLink key={c.to} to={c.to} end={c.end} className={link} role="menuitem">{c.label}</NavLink>)}
                  </div>
                ) : <NavLink key={i.to} to={i.to} end={i.end} className={link} role="menuitem">{i.label}</NavLink>)}
              </div>
            )}
          </div>
        ))}
      </div>
    );
  }

  return (
    <>
      <label className="nav-search">
        {Icons.search}
        <input ref={searchRef} type="search" value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Search" aria-label="Search the menu"
          onKeyDown={(e) => { if (e.key === 'Escape') setQuery(''); }} />
      </label>

      {term ? (
        <div className="nav-results" role="list" aria-label="Menu search results">
          {matches.length === 0 && <p className="nav-empty">No page matches “{query.trim()}”.</p>}
          {matches.map((m) => (
            <NavLink key={m.section.key + m.to} to={m.to} end={m.end} className={link} role="listitem" onClick={() => setQuery('')}>
              {m.section.icon}<span>{m.label}<small>{m.group ? `${m.section.label} › ${m.group}` : m.section.label}</small></span>
            </NavLink>
          ))}
        </div>
      ) : (
        <>
          {quick.length > 0 && (
            <div className="nav-section">
              <button type="button" className="nav-head quick" aria-expanded={quickOpen} onClick={() => toggle('quick', true)}>
                {Icons.star}<span>Quick links</span>{Icons.chevron}
              </button>
              {quickOpen && (
                <div className="nav-quick">
                  {quick.map((q) => (
                    <NavLink key={q.to} to={q.to} end={q.end} className={q.to.includes('?') ? 'nav-item' : link}>{q.icon}<span>{q.label}</span></NavLink>
                  ))}
                </div>
              )}
            </div>
          )}
          <hr className="nav-divider" />
          {sections.map((s) => {
            const isOpen = open[s.key] ?? false;
            const id = `nav-${s.key}`;
            return (
              <div key={s.key} className={s.key === current ? 'nav-section current' : 'nav-section'}>
                <button type="button" className="nav-head" aria-expanded={isOpen} aria-controls={id} onClick={() => toggle(s.key)}>
                  {s.icon}<span>{s.label}</span>{Icons.chevron}
                </button>
                {isOpen && (
                  <div className="nav-items" id={id}>
                    {s.items.map((i) => {
                      if (!i.children) return <NavLink key={i.to} to={i.to} end={i.end} className={link}>{i.label}</NavLink>;
                      const groupOpen = open[i.to] ?? false;
                      return (
                        <div key={i.to} className="nav-group">
                          <button type="button" className={i.to === currentGroup ? 'nav-sub-head current' : 'nav-sub-head'} aria-expanded={groupOpen} onClick={() => toggle(i.to)}>
                            <span>{i.label}</span>{Icons.chevron}
                          </button>
                          {groupOpen && <div className="nav-items nav-subitems">{i.children.map((c) => <NavLink key={c.to} to={c.to} end={c.end} className={link}>{c.label}</NavLink>)}</div>}
                        </div>
                      );
                    })}
                  </div>
                )}
              </div>
            );
          })}
        </>
      )}
    </>
  );
}
