import { useEffect, useRef, useState, type ReactNode } from 'react';
import { NavLink, useLocation } from 'react-router';
import { useAuth } from '../auth/AuthContext';

/*
  The main menu: a search box, quick links, then sections that fold open. A section opens by itself when it holds the
  current page; which sections are open is remembered on this device. Typing in the search box shows every matching
  page across sections.
*/

type Item = { to: string; label: string; icon?: ReactNode; end?: boolean; show: boolean; children?: Item[] };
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
  laptopPlus: svg(<><rect x="4" y="5" width="16" height="11" rx="1.5" /><path d="M2 19h20M12 8v5M9.5 10.5h5" /></>),
  wrench: svg(<><rect x="3" y="4" width="18" height="17" rx="2" /><path d="M3 9h18M8 2v4M16 2v4" /><path d="m9 15 2 2 4-4" /></>),
  help: svg(<><circle cx="12" cy="12" r="9" /><path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.7.3-1 .9-1 1.7" /><path d="M12 17h.01" /></>),
  scan: svg(<><path d="M4 8V5a1 1 0 0 1 1-1h3M16 4h3a1 1 0 0 1 1 1v3M20 16v3a1 1 0 0 1-1 1h-3M8 20H5a1 1 0 0 1-1-1v-3" /><path d="M7 12h10" /></>),
  report: svg(<><path d="M9 4h6v3H9z" /><path d="M8 5H6a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1h-2" /><path d="M9 17v-3M12 17v-6M15 17v-4" /></>),
  sliders: svg(<><path d="M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M20 18h0" /><circle cx="16" cy="6" r="2" /><circle cx="10" cy="12" r="2" /><circle cx="18" cy="18" r="2" /></>),
  admin: svg(<><circle cx="12" cy="7" r="4" /><path d="M4 21a8 8 0 0 1 16 0" /></>),
  logs: svg(<><path d="M9 4h6v3H9z" /><path d="M8 5H6a1 1 0 0 0-1 1v14a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1h-2" /><path d="m9 14 2 2 4-4" /></>),
  building: svg(<><rect x="5" y="3" width="14" height="18" rx="1.5" /><path d="M9 7h2M13 7h2M9 11h2M13 11h2M10 21v-4h4v4" /></>),
  shield: svg(<><path d="M12 3 4 6v6c0 4.5 3.4 8.3 8 9 4.6-.7 8-4.5 8-9V6z" /><path d="m9 12 2 2 4-4" /></>),
  gear: svg(<><circle cx="12" cy="12" r="3" /><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z" /></>),
  spanner: svg(<path d="M14.7 6.3a4 4 0 0 0-5.4 5.2L3.5 17.3a1.4 1.4 0 0 0 2 2l5.8-5.8a4 4 0 0 0 5.2-5.4l-2.4 2.4-2-.5-.5-2z" />),
  clipboardCheck: svg(<><rect x="5" y="4" width="14" height="17" rx="2" /><path d="M9 3h6v3H9z" /><path d="m9 13 2 2 4-4" /></>),
  calendar: svg(<><rect x="3" y="5" width="18" height="16" rx="2" /><path d="M3 10h18M8 3v4M16 3v4" /></>),
  headset: svg(<><path d="M4 14v-2a8 8 0 0 1 16 0v2" /><rect x="3" y="14" width="4" height="6" rx="1.5" /><rect x="17" y="14" width="4" height="6" rx="1.5" /></>),
  chart: svg(<><path d="M4 20V10M10 20V4M16 20v-7M22 20H2" /></>),
  form: svg(<><path d="M6 3h9l4 4v14H6z" /><path d="M14 3v5h5" /><path d="M9 12h6M9 16h6" /></>),
  list: svg(<><path d="M9 6h11M9 12h11M9 18h11" /><circle cx="4.5" cy="6" r="1" /><circle cx="4.5" cy="12" r="1" /><circle cx="4.5" cy="18" r="1" /></>),
  appSetting: svg(<><rect x="3" y="3" width="18" height="18" rx="2" /><path d="M7 8h10M7 12h10M7 16h6" /></>),
  user: svg(<><circle cx="12" cy="8" r="4" /><path d="M4 21a8 8 0 0 1 16 0" /></>),
  key: svg(<><circle cx="8" cy="15" r="4" /><path d="m11 12 9-9M17 6l3 3M14 9l2 2" /></>),
  database: svg(<><ellipse cx="12" cy="5" rx="8" ry="3" /><path d="M4 5v14c0 1.7 3.6 3 8 3s8-1.3 8-3V5" /><path d="M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3" /></>),
  pin: svg(<><path d="M12 21s-7-6.2-7-12a7 7 0 0 1 14 0c0 5.8-7 12-7 12z" /><circle cx="12" cy="9" r="2.5" /></>),
  team: svg(<><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20a6.5 6.5 0 0 1 13 0" /><path d="M16 4.5a3.5 3.5 0 0 1 0 7M18 14a6.5 6.5 0 0 1 3.5 6" /></>),
  tag: svg(<><path d="M3 12V4a1 1 0 0 1 1-1h8l9 9-9 9z" /><circle cx="7.5" cy="7.5" r="1.5" /></>),
  flag: svg(<><path d="M5 21V4" /><path d="M5 4h11l-2 4 2 4H5" /></>),
  truck: svg(<><path d="M3 6h11v10H3z" /><path d="M14 9h4l3 3v4h-7" /><circle cx="7" cy="18" r="2" /><circle cx="17" cy="18" r="2" /></>),
  award: svg(<><circle cx="12" cy="9" r="6" /><path d="m8.5 14-1.5 7 5-3 5 3-1.5-7" /></>),
  cube: svg(<><path d="M12 3 4 7v10l8 4 8-4V7z" /><path d="m4 7 8 4 8-4M12 11v10" /></>),
  globe: svg(<><circle cx="12" cy="12" r="9" /><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" /></>),
  taxSearch: svg(<><circle cx="11" cy="11" r="7" /><path d="m20 20-3.5-3.5" /><path d="M9 13l4-4" /><circle cx="9.2" cy="9.2" r=".6" fill="currentColor" /><circle cx="12.8" cy="12.8" r=".6" fill="currentColor" /></>),
  percent: svg(<><rect x="3" y="6" width="18" height="12" rx="2" /><path d="m9.5 14.5 5-5" /><circle cx="9.5" cy="9.8" r=".8" fill="currentColor" /><circle cx="14.5" cy="14.2" r=".8" fill="currentColor" /></>),
  layers: svg(<><path d="m12 3 9 5-9 5-9-5z" /><path d="m3 13 9 5 9-5" /></>),
  userCog: svg(<><circle cx="10" cy="8" r="4" /><path d="M3 21a7 7 0 0 1 10.5-6" /><circle cx="18" cy="17" r="2.5" /><path d="M18 13v1.5M18 19.5V21M14 17h1.5M20.5 17H22M15.2 14.2l1 1M19.8 18.8l1 1M15.2 19.8l1-1M19.8 15.2l1-1" /></>),
  template: svg(<><rect x="3" y="3" width="18" height="18" rx="2" /><path d="M3 9h18M9 21V9" /></>),
  barcode: svg(<><path d="M4 5v14M7 5v14M11 5v14M14 5v14M17 5v14M20 5v14" strokeWidth="1.6" /><path d="M8.5 5v14M18.5 5v14" strokeWidth="1" /></>),
  timer: svg(<><circle cx="12" cy="13" r="8" /><path d="M12 9v4l2.5 2.5M9 2h6M12 2v3" /></>),
  workflow: svg(<><rect x="3" y="3" width="6" height="6" rx="1.5" /><rect x="15" y="15" width="6" height="6" rx="1.5" /><path d="M6 9v4a3 3 0 0 0 3 3h6" /><path d="m13 14 2 2-2 2" /></>),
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
      { to: '/assets', label: 'Asset register', end: true, icon: Icons.laptop, show: can('Asset.Assets.Read') },
      { to: '/assets/new', label: 'Add asset', icon: Icons.laptopPlus, show: can('Asset.Assets.Manage') },
    ] },
    { key: 'maintenance', label: 'Schedules & maintenance', icon: Icons.spanner, items: [
      { to: '/maintenance/work-orders', label: 'Work orders', icon: Icons.clipboardCheck, show: any('Maintenance.WorkOrders.Read', 'Maintenance.WorkOrders.Manage', 'Maintenance.WorkOrders.Execute') },
      { to: '/maintenance/plans', label: 'Maintenance plans', icon: Icons.calendar, show: any('Maintenance.WorkOrders.Read', 'Maintenance.WorkOrders.Manage', 'Maintenance.WorkOrders.Execute') },
    ] },
    { key: 'desk', label: 'Help desk', icon: Icons.help, items: [
      { to: '/tickets', label: 'Tickets', end: true, icon: Icons.ticket, show: any('Ticket.Tickets.Read', 'Ticket.Tickets.Work', 'Ticket.Tickets.Raise') },
      { to: '/tickets/settings', label: 'Desk Settings', icon: Icons.headset, show: can('Ticket.Settings.Manage'), children: [
        { to: '/tickets/settings/sla', label: 'SLA Targets', icon: Icons.timer, show: can('Ticket.Settings.Manage') },
        { to: '/tickets/settings/workflow', label: 'Workflow', icon: Icons.workflow, show: can('Ticket.Settings.Manage') },
      ] },
    ] },
    { key: 'audit', label: 'Asset audit', icon: Icons.scan, items: [
      { to: '/audits', label: 'Audit campaigns', icon: Icons.scan, show: any('Audit.Campaigns.Read', 'Audit.Campaigns.Manage', 'Audit.Campaigns.Conduct', 'Audit.Campaigns.Approve') },
    ] },
    { key: 'reports', label: 'Reports', icon: Icons.report, items: [
      { to: '/dashboard', label: 'Dashboard', icon: Icons.dashboard, show: can('Reporting.Reports.View') },
      { to: '/reports', label: 'All reports', icon: Icons.chart, show: can('Reporting.Reports.View') },
    ] },
    { key: 'config', label: 'Configuration', icon: Icons.sliders, items: [
      { to: '/records', label: 'Application setting', icon: Icons.appSetting, show: true },
      { to: '/forms', label: 'Forms', icon: Icons.form, show: can('Configuration.Forms.View') },
      { to: '/lists', label: 'Dropdown lists', icon: Icons.list, show: can('Configuration.Forms.View') },
    ] },
    { key: 'admin', label: 'Administration', icon: Icons.shield, items: [
      { to: '/admin/manage-user', label: 'Manage User', icon: Icons.userCog, show: any('Platform.Users.Read', 'Platform.Roles.Read'), children: [
        { to: '/admin/users', label: 'Users', icon: Icons.user, show: can('Platform.Users.Read') },
        { to: '/admin/roles', label: 'Roles', icon: Icons.key, show: can('Platform.Roles.Read') },
      ] },
      { to: '/admin/masters', label: 'Application Master', icon: Icons.database, show: can('Platform.Organization.Read'), children: [
        { to: '/admin/masters/locations', label: 'Locations', icon: Icons.pin, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/departments', label: 'Departments', icon: Icons.team, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/categories', label: 'Categories', icon: Icons.tag, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/statuses', label: 'Statuses', icon: Icons.flag, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/vendors', label: 'Vendors', icon: Icons.truck, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/brands', label: 'Brands', icon: Icons.award, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/models', label: 'Models', icon: Icons.cube, show: can('Platform.Organization.Read') },
        { to: '/admin/masters/companies', label: 'Companies', icon: Icons.building, show: can('Platform.Organization.Read') },
      ] },
      { to: '/admin/tax', label: 'Manage Tax', icon: Icons.taxSearch, show: can('Platform.Organization.Read'), children: [
        { to: '/admin/tax/rates', label: 'Tax Rates', icon: Icons.percent, show: can('Platform.Organization.Read') },
        { to: '/admin/tax/groups', label: 'Tax Groups', icon: Icons.layers, show: can('Platform.Organization.Read') },
      ] },
      { to: '/admin/templates', label: 'Template', icon: Icons.template, show: can('Platform.Organization.Read'), children: [
        { to: '/admin/templates/barcode', label: 'Barcode Templates', icon: Icons.barcode, show: can('Platform.Organization.Read') },
      ] },
      { to: '/admin/settings', label: 'Organisation settings', icon: Icons.gear, show: can('Platform.Tenant.Manage') },
    ] },
    { key: 'logs', label: 'System logs', icon: Icons.logs, items: [
      { to: '/admin/logs', label: 'Logs and audit', icon: Icons.logs, show: any('Platform.Logs.Read', 'Platform.Audit.Read') },
    ] },
    { key: 'platform', label: 'Platform', icon: Icons.building, items: [
      { to: '/system/tenants', label: 'Organisations', icon: Icons.globe, show: can('System.Tenants.Manage') },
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
                    {i.children.map((c) => <NavLink key={c.to} to={c.to} end={c.end} className={link} role="menuitem">{c.icon}<span>{c.label}</span></NavLink>)}
                  </div>
                ) : <NavLink key={i.to} to={i.to} end={i.end} className={link} role="menuitem">{i.icon}<span>{i.label}</span></NavLink>)}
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
              {m.icon ?? m.section.icon}<span>{m.label}<small>{m.group ? `${m.section.label} › ${m.group}` : m.section.label}</small></span>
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
                      if (!i.children) return <NavLink key={i.to} to={i.to} end={i.end} className={link}>{i.icon}<span>{i.label}</span></NavLink>;
                      const groupOpen = open[i.to] ?? false;
                      return (
                        <div key={i.to} className="nav-group">
                          <button type="button" className={i.to === currentGroup ? 'nav-sub-head current' : 'nav-sub-head'} aria-expanded={groupOpen} onClick={() => toggle(i.to)}>
                            {i.icon}<span>{i.label}</span>{Icons.chevron}
                          </button>
                          {groupOpen && <div className="nav-items nav-subitems">{i.children.map((c) => <NavLink key={c.to} to={c.to} end={c.end} className={link}>{c.icon}<span>{c.label}</span></NavLink>)}</div>}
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
