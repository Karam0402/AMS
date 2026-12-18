import { Suspense, useEffect, useRef, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import { useIsFetching, useIsMutating, useMutation, useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { loadLanguages, setDeviceLanguage, useT } from '../i18n';
import { useAuth } from '../auth/AuthContext';
import { useCompanyLogo } from '../api/logo';
import { useCurrencies, useCurrencySync } from '../api/currency';
import { ChangePasswordDialog, MySessionsDialog } from './AccountDialogs';
import { MyProfileDialog } from './MyProfileDialog';
import { SideNav } from './SideNav';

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
  const t = useT();
  return <div className={shown ? 'loading-bar on' : 'loading-bar'} role="progressbar" aria-label={t('common.loading', 'Loading')} aria-hidden={!shown} />;
}

/** The organisation's logo beside its name, on a light tile so dark logos stay visible. Nothing when none is set. */
function CompanyLogo({ name }: { name?: string }) {
  const t = useT();
  const logo = useCompanyLogo();
  if (!logo) return null;
  return (
    <span className="company-logo">
      <img src={logo} alt={t('layout.companyLogo', '{{name}} logo', { name: name ?? '' })} />
    </span>
  );
}

/** The user's own screen language: saved on their user record, so it follows them to every device. */
function LanguagePicker() {
  const t = useT();
  const { preferences, reloadPermissions } = useAuth();
  const languages = useQuery({ queryKey: ['languages', 'active'], queryFn: () => loadLanguages(), staleTime: 10 * 60_000 });
  const choose = useMutation({
    mutationFn: (code: string) => api.put('/me/language', { languageCode: code }),
    onSuccess: async (_, code) => { setDeviceLanguage(code); await reloadPermissions(); },
  });
  const list = languages.data ?? [];
  if (list.length < 2) return null;
  return (
    <label className="menu-lang">
      <span className="help">{t('layout.language', 'Language')}</span>
      <select className="input" value={preferences.languageCode} disabled={choose.isPending} onChange={(e) => choose.mutate(e.target.value)}>
        {list.map((l) => <option key={l.code} value={l.code}>{l.nativeName}{l.nativeName !== l.name ? ` · ${l.name}` : ''}</option>)}
      </select>
      {choose.isError && <span className="help" role="alert" style={{ color: 'var(--danger, #b42318)' }}>{t('layout.languageFailed', 'The language could not be changed. Try again.')}</span>}
    </label>
  );
}

/**
  The user's own display currency, from the currencies master: amounts show its symbol. Saved on their user record.
  Amounts are not converted; an amount saved in another currency keeps that currency's symbol.
*/
function CurrencyPicker() {
  const t = useT();
  const { preferences, reloadPermissions } = useAuth();
  const currencies = useCurrencies();
  const choose = useMutation({
    mutationFn: (code: string) => api.put('/me/currency', { currencyCode: code }),
    onSuccess: async () => { await reloadPermissions(); },
  });
  const list = currencies.data ?? [];
  if (list.length === 0) return null;
  const current = preferences.currencyCode ?? '';
  return (
    <label className="menu-lang">
      <span className="help">{t('layout.currency', 'Currency')}</span>
      <select className="input" value={current} disabled={choose.isPending} onChange={(e) => choose.mutate(e.target.value)}>
        {current && !list.some((c) => c.code === current) && <option value={current}>{current}</option>}
        {list.map((c) => <option key={c.code} value={c.code}>{c.symbol !== c.code ? `${c.symbol}  ` : ''}{c.code} · {c.name}</option>)}
      </select>
      {choose.isError && <span className="help" role="alert" style={{ color: 'var(--danger, #b42318)' }}>{t('layout.currencyFailed', 'The currency could not be changed. Try again.')}</span>}
    </label>
  );
}

/** The signed-in user's menu: account actions and sign out. */
function UserMenu() {
  const t = useT();
  const { user, roles, logout } = useAuth();
  const [open, setOpen] = useState(false);
  const [dialog, setDialog] = useState<'profile' | 'password' | 'sessions' | null>(null);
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
          <button type="button" role="menuitem" onClick={() => { setDialog('profile'); setOpen(false); }}>{t('layout.myProfile', 'My Profile')}</button>
          <button type="button" role="menuitem" onClick={() => { setDialog('password'); setOpen(false); }}>{t('layout.changePassword', 'Change password')}</button>
          <button type="button" role="menuitem" onClick={() => { setDialog('sessions'); setOpen(false); }}>{t('layout.sessions', "Where I'm signed in")}</button>
          <button type="button" role="menuitem" onClick={() => void logout()}>{t('layout.signOut', 'Sign out')}</button>
          <LanguagePicker />
          <CurrencyPicker />
        </div>
      )}
      {dialog === 'profile' && <MyProfileDialog onClose={() => setDialog(null)} />}
      {dialog === 'password' && <ChangePasswordDialog onClose={() => setDialog(null)} />}
      {dialog === 'sessions' && <MySessionsDialog onClose={() => setDialog(null)} />}
    </div>
  );
}

export function Layout() {
  const t = useT();
  const { user, preferences } = useAuth();
  // Currency symbols and the user's display currency for every amount on screen (formatMoney).
  useCurrencySync(preferences.currencyCode);
  // On wide screens the menu folds to a strip of icons; the choice is remembered on this device.
  const [collapsed, setCollapsed] = useState(() => localStorage.getItem('ams.nav.collapsed') === '1');
  useEffect(() => { localStorage.setItem('ams.nav.collapsed', collapsed ? '1' : '0'); }, [collapsed]);
  const narrow = () => window.matchMedia('(max-width: 860px)').matches;

  // Below 860px the menu becomes a drawer opened from the top bar; it closes on every page change.
  const [menuOpen, setMenuOpen] = useState(false);
  const location = useLocation();
  useEffect(() => setMenuOpen(false), [location.pathname, location.search]);
  useFocusFirstField(location.pathname);
  useEffect(() => {
    if (!menuOpen) return;
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setMenuOpen(false); };
    document.addEventListener('keydown', esc);
    return () => document.removeEventListener('keydown', esc);
  }, [menuOpen]);

  return (
    <div className={`shell${menuOpen ? ' menu-open' : ''}${collapsed ? ' nav-collapsed' : ''}`}>
      <header className="topbar">
        <button type="button" className="menu-toggle" aria-controls="sidenav"
          aria-label={narrow() ? (menuOpen ? t('layout.closeMenu', 'Close menu') : t('layout.openMenu', 'Open menu')) : (collapsed ? t('layout.expandMenu', 'Expand menu') : t('layout.collapseMenu', 'Collapse menu'))}
          aria-expanded={narrow() ? menuOpen : !collapsed} title={collapsed ? t('layout.expandMenu', 'Expand menu') : t('layout.collapseMenu', 'Collapse menu')}
          onClick={() => (narrow() ? setMenuOpen(!menuOpen) : setCollapsed(!collapsed))}>
          <span aria-hidden="true" />
        </button>
        <NavLink to="/" className="brand" aria-label={t('layout.home', 'AMS home')}>
          <img className="brand-logo" src="/brand/ams-logo.png" alt="AMS" width={155} height={36} />
        </NavLink>
        <span className="tenant-chip" title={t('layout.orgCode', 'Organisation code {{code}}', { code: user?.tenantCode })}>{user?.tenantName}</span>
        <CompanyLogo name={user?.tenantName} />
        <UserMenu />
        <LoadingBar />
      </header>
      <div className="body">
        <nav className="sidenav" id="sidenav" aria-label={t('layout.mainMenu', 'Main')}>
          <SideNav collapsed={collapsed && !menuOpen} onExpand={() => setCollapsed(false)} />
          <button type="button" className="nav-collapse" onClick={() => setCollapsed(!collapsed)} aria-label={collapsed ? t('layout.expandMenu', 'Expand menu') : t('layout.collapseMenu', 'Collapse menu')} title={collapsed ? t('layout.expandMenu', 'Expand menu') : t('layout.collapseMenu', 'Collapse menu')}>
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m15 6-6 6 6 6" /></svg>
            <span>{t('layout.collapseMenu', 'Collapse menu')}</span>
          </button>
        </nav>
        {menuOpen && <div className="scrim" aria-hidden="true" onClick={() => setMenuOpen(false)} />}
        <main className="main" id="main">
          <Suspense fallback={<p className="help">{t('common.loadingDots', 'Loading…')}</p>}>
            <Outlet />
          </Suspense>
        </main>
      </div>
    </div>
  );
}

const FIELD = 'input:not([type=checkbox]):not([type=radio]):not([type=file]):not([type=hidden]):not([disabled]):not([readonly]), textarea:not([disabled]):not([readonly]), select:not([disabled])';

/**
  Opening a page from the menu scrolls to the top and puts the cursor in the page's first field (usually its search
  box), so the user can type straight away. Pages load lazily, so it waits up to two seconds for the field to appear.
  Skipped on touch screens, where focusing a field would pop up the keyboard.
*/
function useFocusFirstField(pathname: string) {
  useEffect(() => {
    window.scrollTo({ top: 0 });
    if (window.matchMedia('(pointer: coarse)').matches) return;
    const main = document.getElementById('main');
    if (!main) return;
    let tries = 0;
    const timer = window.setInterval(() => {
      tries += 1;
      if (main.contains(document.activeElement) && document.activeElement !== main) { window.clearInterval(timer); return; }
      const field = [...main.querySelectorAll<HTMLElement>(FIELD)].find((el) => el.offsetParent !== null);
      if (field) { field.focus({ preventScroll: true }); window.clearInterval(timer); }
      else if (tries >= 20) window.clearInterval(timer);
    }, 100);
    return () => window.clearInterval(timer);
  }, [pathname]);
}
