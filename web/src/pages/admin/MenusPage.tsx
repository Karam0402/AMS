import { useEffect, useMemo, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { PermissionInfo, TenantSummary } from '../../api/platform';
import { HistoryPanel } from '../../components/History';
import { ChangedCell } from '../../components/MasterParts';
import { Icons } from '../../components/SideNav';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { ActiveChip } from './CategoriesScreen';

/** A menu option on the Menus screen (Core.Menu). */
export interface MenuItem {
  code: string; parentCode?: string | null; parentLabel?: string | null; label: string; route?: string | null; icon?: string | null;
  sortOrder: number; exactMatch: boolean; isActive: boolean; permissionCodes: string[]; productCodes: string[];
  changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

/** A product (Core.Product) with its menus and the organisations that have it. */
export interface ProductItem {
  code: string; name: string; description?: string | null; sortOrder: number; isActive: boolean; menus: string[]; tenants: string[];
  changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

const MENU_CODE = /^[A-Z0-9][A-Z0-9_]{0,49}$/;
const ICON_NAMES = Object.keys(Icons).filter((k) => k !== 'search' && k !== 'chevron').sort();
const iconOf = (name?: string | null) => (name ? (Icons as Record<string, React.ReactNode>)[name] : null);

/** Menus in tree order (parents first, then their children), each with its depth. */
function treeOrder(all: MenuItem[]): { item: MenuItem; depth: number }[] {
  const byParent = new Map<string, MenuItem[]>();
  for (const m of all) {
    const key = m.parentCode ?? '';
    byParent.set(key, [...(byParent.get(key) ?? []), m]);
  }
  const out: { item: MenuItem; depth: number }[] = [];
  const seen = new Set<string>();
  const walk = (parent: string, depth: number) => {
    for (const m of (byParent.get(parent) ?? []).sort((a, b) => a.sortOrder - b.sortOrder || a.label.localeCompare(b.label))) {
      if (seen.has(m.code)) continue;
      seen.add(m.code);
      out.push({ item: m, depth });
      walk(m.code, depth + 1);
    }
  };
  walk('', 0);
  return out;
}

/** The codes of a menu and everything below it (a menu cannot move under these). */
function selfAndBelow(all: MenuItem[], code: string): Set<string> {
  const out = new Set([code]);
  let grew = true;
  while (grew) {
    grew = false;
    for (const m of all) if (m.parentCode && out.has(m.parentCode) && !out.has(m.code)) { out.add(m.code); grew = true; }
  }
  return out;
}

const useMenus = () => useQuery({ queryKey: ['system-menus'], queryFn: () => api.get<MenuItem[]>('/system/menus') });
const useProducts = () => useQuery({ queryKey: ['system-products'], queryFn: () => api.get<ProductItem[]>('/system/products') });

async function refresh(queryClient: ReturnType<typeof useQueryClient>) {
  await queryClient.invalidateQueries({ queryKey: ['system-menus'] });
  await queryClient.invalidateQueries({ queryKey: ['system-products'] });
  await queryClient.invalidateQueries({ queryKey: ['my-menu'] });
}

// ---------- Menus ----------

/** Platform › Menus: every menu option, as a tree. A top-level menu is a sidebar section; QUICK is Quick links. */
export function MenusPage() {
  const menus = useMenus();
  const [search, setSearch] = useState('');
  const [open, setOpen] = useState<MenuItem | 'new' | null>(null);
  const rows = useMemo(() => treeOrder(menus.data ?? []), [menus.data]);
  const term = search.trim().toLowerCase();
  const shown = term ? rows.filter((r) => [r.item.code, r.item.label, r.item.route, r.item.parentLabel].some((x) => x?.toLowerCase().includes(term))) : rows;
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Platform</p>
          <h1 className="page-title">Menus</h1>
          <p className="sub">Every menu option. The Parent menu sets where it sits: a menu with no parent is a section of the sidebar. A page shows when the organisation has one of its products and the user holds one of its permissions.</p>
        </div>
        <div className="actions"><button type="button" className="btn primary" onClick={() => setOpen('new')}>New menu</button></div>
      </div>
      <label className="field" style={{ maxWidth: 360 }}><span className="label">Search</span><input className="input" type="search" value={search} placeholder="Find a menu by code, label or address" onChange={(e) => setSearch(e.target.value)} /></label>
      <ErrorAlert error={menus.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Menu</th><th>Code</th><th>Address</th><th>Order</th><th>Products</th><th>Permissions (any of)</th><th>Status</th><th>Last changed</th></tr></thead>
          <tbody>
            {shown.map(({ item: m, depth }) => (
              <tr key={m.code} tabIndex={0} onClick={() => setOpen(m)} onKeyDown={(e) => e.key === 'Enter' && setOpen(m)}>
                <td><span style={{ paddingLeft: depth * 22, display: 'inline-flex', alignItems: 'center', gap: 6 }}>{iconOf(m.icon)}<strong>{m.label}</strong></span></td>
                <td className="num">{m.code}</td>
                <td className="mono">{m.route ?? (depth === 0 ? 'Section' : 'Group')}</td>
                <td>{m.sortOrder}</td>
                <td>{m.productCodes.join(', ')}</td>
                <td className="help">{m.permissionCodes.length ? m.permissionCodes.join(', ') : 'Everyone'}</td>
                <td><ActiveChip active={m.isActive} /></td>
                <td><ChangedCell by={m.changedBy} at={m.changedAt} /></td>
              </tr>
            ))}
          </tbody>
        </table>
        {!menus.isLoading && shown.length === 0 && <div className="empty">{term ? `No menu matches "${search.trim()}".` : 'No menus yet.'}</div>}
      </div>
      {open && menus.data && <MenuDialog item={open === 'new' ? null : open} all={menus.data} onClose={() => setOpen(null)} />}
    </>
  );
}

function MenuDialog({ item, all, onClose }: { item: MenuItem | null; all: MenuItem[]; onClose: () => void }) {
  const queryClient = useQueryClient();
  const catalogue = useQuery({ queryKey: ['permissions'], queryFn: () => api.get<PermissionInfo[]>('/platform/permissions') });
  const [tab, setTab] = useState<'details' | 'permissions' | 'history'>('details');
  const [f, setF] = useState({
    code: item?.code ?? '', label: item?.label ?? '', parentCode: item?.parentCode ?? '', route: item?.route ?? '', icon: item?.icon ?? '',
    sortOrder: String(item?.sortOrder ?? 100), exactMatch: item?.exactMatch ?? false, isActive: item?.isActive ?? true,
    permissions: new Set(item?.permissionCodes ?? []),
  });
  const blocked = item ? selfAndBelow(all, item.code) : new Set<string>();
  const order = Number(f.sortOrder);
  const valid = MENU_CODE.test(f.code) && !!f.label.trim() && Number.isInteger(order) && order >= 0 && (!f.route.trim() || f.route.trim().startsWith('/'));
  const save = useMutation({
    mutationFn: () => api.put(`/system/menus/${encodeURIComponent(f.code)}`, {
      label: f.label.trim(), parentCode: f.parentCode || null, route: f.route.trim() || null, icon: f.icon || null, sortOrder: order,
      exactMatch: f.exactMatch, isActive: f.isActive, permissions: [...f.permissions], rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await refresh(queryClient); onClose(); },
  });
  const modules = useMemo(() => {
    const map = new Map<string, PermissionInfo[]>();
    for (const p of catalogue.data ?? []) map.set(p.module, [...(map.get(p.module) ?? []), p]);
    return [...map.entries()].sort((a, b) => a[0].localeCompare(b[0]));
  }, [catalogue.data]);
  const toggle = (code: string) => { const next = new Set(f.permissions); if (next.has(code)) next.delete(code); else next.add(code); setF({ ...f, permissions: next }); };
  return (
    <Dialog title={item ? item.label : 'New menu'} onClose={onClose} variant="drawer"
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !valid} onClick={() => save.mutate()}>Save</button></>}>
      <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'permissions', label: `Permissions (${f.permissions.size})` }, ...(item ? [{ id: 'history' as const, label: 'History' }] : [])]} value={tab} onChange={setTab} label="Sections" />
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <label className="field"><span className="label">Code<span className="req">*</span></span><input className="input mono" value={f.code} disabled={!!item} maxLength={50} placeholder="For example ADM_CONDITIONS" onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} /><span className="help">Capital letters, digits and _. Cannot change later.</span></label>
            <label className="field"><span className="label">Label<span className="req">*</span></span><input className="input" value={f.label} maxLength={100} onChange={(e) => setF({ ...f, label: e.target.value })} /></label>
            <div className="field" style={{ gridColumn: '1 / -1' }}>
              <span className="label">Parent menu</span>
              <ParentMenuPicker all={all} blocked={blocked} value={f.parentCode} onChange={(parentCode) => setF({ ...f, parentCode })} />
            </div>
            <label className="field"><span className="label">Page address</span><input className="input mono" value={f.route} maxLength={200} placeholder="/admin/masters/conditions" onChange={(e) => setF({ ...f, route: e.target.value })} /><span className="help">Leave empty for a section. A group with an address opens when one of its pages is open.</span></label>
            <label className="field">
              <span className="label">Icon</span>
              <select className="select" value={f.icon} onChange={(e) => setF({ ...f, icon: e.target.value })}>
                <option value="">No icon</option>
                {ICON_NAMES.map((n) => <option key={n} value={n}>{n}</option>)}
              </select>
              <span className="help" style={{ display: 'inline-flex', gap: 6, alignItems: 'center' }}>{iconOf(f.icon)}{f.icon ? 'Preview' : ''}</span>
            </label>
            <label className="field"><span className="label">Display order</span><input className="input" type="number" min={0} step={1} value={f.sortOrder} onChange={(e) => setF({ ...f, sortOrder: e.target.value })} /></label>
          </div>
          <label className="check"><input type="checkbox" checked={f.exactMatch} onChange={(e) => setF({ ...f, exactMatch: e.target.checked })} /> Highlight only on this exact address (not on pages below it)</label>
          <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
          {item && <p className="help">Products: {item.productCodes.join(', ') || 'none (it shows when its parent belongs to a product)'}. Change them on Platform › Products.</p>}
        </>
      )}
      {tab === 'permissions' && (
        <>
          <p className="help">The menu shows to users who hold any ticked permission. Tick none to show it to everyone.</p>
          <ErrorAlert error={catalogue.error} />
          {modules.map(([module, perms]) => (
            <fieldset key={module} className="field">
              <legend className="label">{module}</legend>
              {perms.map((p) => <label key={p.code} className="check"><input type="checkbox" checked={f.permissions.has(p.code)} onChange={() => toggle(p.code)} /> <span className="mono">{p.code}</span> <span className="help">{p.description}</span></label>)}
            </fieldset>
          ))}
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="System" entityType="Menu" entityId={item.code} />}
    </Dialog>
  );
}

/** The path of a menu from its section down, such as "Administration › Application Master". */
function pathOf(all: MenuItem[], code: string): string {
  const byCode = new Map(all.map((m) => [m.code, m]));
  const parts: string[] = [];
  for (let m = byCode.get(code), i = 0; m && i < 20; m = m.parentCode ? byCode.get(m.parentCode) : undefined, i++) parts.unshift(m.label);
  return parts.join(' › ');
}

/**
 * The Parent menu picker: the menus as a tree that folds open, with a search box. The menu being edited and
 * everything below it cannot be picked (a menu cannot sit under itself).
 */
function ParentMenuPicker({ all, blocked, value, onChange }: { all: MenuItem[]; blocked: Set<string>; value: string; onChange: (code: string) => void }) {
  const [open, setOpen] = useState(false);
  const [term, setTerm] = useState('');
  const box = useRef<HTMLDivElement>(null);
  const kids = useMemo(() => {
    const map = new Map<string, MenuItem[]>();
    for (const m of all) map.set(m.parentCode ?? '', [...(map.get(m.parentCode ?? '') ?? []), m]);
    for (const list of map.values()) list.sort((a, b) => a.sortOrder - b.sortOrder || a.label.localeCompare(b.label));
    return map;
  }, [all]);
  // Open down to the chosen parent.
  const [expanded, setExpanded] = useState<Set<string>>(() => {
    const out = new Set<string>();
    const byCode = new Map(all.map((m) => [m.code, m]));
    for (let m = byCode.get(value), i = 0; m && i < 20; m = m.parentCode ? byCode.get(m.parentCode) : undefined, i++) out.add(m.code);
    return out;
  });
  useEffect(() => {
    if (!open) return;
    const close = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false); };
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false); };
    document.addEventListener('mousedown', close);
    document.addEventListener('keydown', esc);
    return () => { document.removeEventListener('mousedown', close); document.removeEventListener('keydown', esc); };
  }, [open]);
  const q = term.trim().toLowerCase();
  const hit = (m: MenuItem): boolean => m.label.toLowerCase().includes(q) || m.code.toLowerCase().includes(q) || (kids.get(m.code) ?? []).some(hit);
  const pick = (code: string) => { onChange(code); setOpen(false); setTerm(''); };
  const toggle = (code: string) => setExpanded((s) => { const n = new Set(s); if (n.has(code)) n.delete(code); else n.add(code); return n; });

  const row = (m: MenuItem, depth: number): React.ReactNode => {
    if (q && !hit(m)) return null;
    const children = kids.get(m.code) ?? [];
    const isOpen = !!q || expanded.has(m.code);
    const disabled = blocked.has(m.code);
    const chosen = value === m.code;
    return (
      <div key={m.code} role="treeitem" aria-expanded={children.length ? isOpen : undefined} aria-selected={chosen}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 4, paddingLeft: 6 + depth * 20, minHeight: 32, borderRadius: 6, background: chosen ? 'var(--accent-soft)' : undefined }}>
          <button type="button" aria-label={isOpen ? `Fold ${m.label}` : `Open ${m.label}`} onClick={() => toggle(m.code)} disabled={!children.length}
            style={{ width: 22, height: 22, border: 0, background: 'none', cursor: children.length ? 'pointer' : 'default', color: 'var(--muted)', visibility: children.length ? 'visible' : 'hidden' }}>
            {isOpen ? '▾' : '▸'}
          </button>
          <button type="button" disabled={disabled} onClick={() => pick(m.code)} title={disabled ? 'A menu cannot sit under itself or its own sub-menus' : undefined}
            style={{ flex: 1, display: 'flex', alignItems: 'center', gap: 8, border: 0, background: 'none', textAlign: 'left', padding: '4px 6px', cursor: disabled ? 'not-allowed' : 'pointer', opacity: disabled ? 0.45 : 1, color: 'var(--ink)', fontWeight: depth === 0 ? 600 : 400 }}>
            {iconOf(m.icon)}<span>{m.label}</span><span className="help mono">{m.code}</span>
          </button>
        </div>
        {children.length > 0 && isOpen && <div role="group">{children.map((c) => row(c, depth + 1))}</div>}
      </div>
    );
  };

  return (
    <div ref={box} style={{ position: 'relative' }}>
      <button type="button" className="select" aria-haspopup="tree" aria-expanded={open} onClick={() => setOpen(!open)}
        style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', textAlign: 'left', cursor: 'pointer' }}>
        <span>{value ? pathOf(all, value) : 'None (a sidebar section)'}</span><span aria-hidden="true">▾</span>
      </button>
      {open && (
        <div style={{ position: 'absolute', zIndex: 50, top: 'calc(100% + 4px)', left: 0, right: 0, background: '#fff', border: '1px solid var(--line-2)', borderRadius: 'var(--radius)', boxShadow: '0 8px 24px rgba(0,0,0,.12)', padding: 6 }}>
          <input className="input" type="search" autoFocus placeholder="Find a menu" value={term} onChange={(e) => setTerm(e.target.value)} style={{ marginBottom: 6 }} />
          <div role="tree" aria-label="Parent menu" style={{ maxHeight: 360, overflowY: 'auto', overflowX: 'hidden' }}>
            <button type="button" onClick={() => pick('')} style={{ width: '100%', textAlign: 'left', border: 0, borderRadius: 6, padding: '6px 10px', cursor: 'pointer', background: value === '' ? 'var(--accent-soft)' : 'none', color: 'var(--ink)' }}>
              None (a sidebar section)
            </button>
            {(kids.get('') ?? []).map((m) => row(m, 0))}
          </div>
        </div>
      )}
    </div>
  );
}

// ---------- Products ----------

/** Platform › Products: what an organisation can have, the menus each brings and the organisations that have it. */
export function ProductsPage() {
  const products = useProducts();
  const [open, setOpen] = useState<ProductItem | 'new' | null>(null);
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Platform</p>
          <h1 className="page-title">Products</h1>
          <p className="sub">An organisation sees the menus of the products it has. Mapping a section to a product brings every menu below it.</p>
        </div>
        <div className="actions"><button type="button" className="btn primary" onClick={() => setOpen('new')}>New product</button></div>
      </div>
      <ErrorAlert error={products.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Product</th><th>Code</th><th>Order</th><th>Menus</th><th>Organisations</th><th>Status</th><th>Last changed</th></tr></thead>
          <tbody>
            {products.data?.map((p) => (
              <tr key={p.code} tabIndex={0} onClick={() => setOpen(p)} onKeyDown={(e) => e.key === 'Enter' && setOpen(p)}>
                <td><strong>{p.name}</strong>{p.description && <div className="help">{p.description}</div>}</td>
                <td className="num">{p.code}</td>
                <td>{p.sortOrder}</td>
                <td className="help">{p.menus.join(', ')}</td>
                <td>{p.tenants.join(', ')}</td>
                <td><ActiveChip active={p.isActive} /></td>
                <td><ChangedCell by={p.changedBy} at={p.changedAt} /></td>
              </tr>
            ))}
          </tbody>
        </table>
        {products.data?.length === 0 && <div className="empty">No products yet.</div>}
      </div>
      {open && <ProductDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function ProductDialog({ item, onClose }: { item: ProductItem | null; onClose: () => void }) {
  const queryClient = useQueryClient();
  const menus = useMenus();
  const tenants = useQuery({ queryKey: ['tenants'], queryFn: () => api.get<TenantSummary[]>('/system/tenants') });
  const [tab, setTab] = useState<'details' | 'menus' | 'tenants' | 'history'>('details');
  const [f, setF] = useState({
    code: item?.code ?? '', name: item?.name ?? '', description: item?.description ?? '', sortOrder: String(item?.sortOrder ?? 100), isActive: item?.isActive ?? true,
    menus: new Set(item?.menus ?? []), tenants: new Set(item?.tenants ?? []),
  });
  const order = Number(f.sortOrder);
  const valid = MENU_CODE.test(f.code) && !!f.name.trim() && Number.isInteger(order) && order >= 0;
  const save = useMutation({
    mutationFn: () => api.put(`/system/products/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), description: f.description.trim() || null, sortOrder: order, isActive: f.isActive,
      menus: [...f.menus], tenants: [...f.tenants], rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await refresh(queryClient); onClose(); },
  });
  const flip = (key: 'menus' | 'tenants', code: string) => { const next = new Set(f[key]); if (next.has(code)) next.delete(code); else next.add(code); setF({ ...f, [key]: next }); };
  const rows = useMemo(() => treeOrder(menus.data ?? []), [menus.data]);
  /** The label of the nearest ticked parent of a menu, if any: ticking a section brings everything below it. */
  const inheritedFrom = (code: string): string | null => {
    const byCode = new Map((menus.data ?? []).map((m) => [m.code, m]));
    for (let m = byCode.get(byCode.get(code)?.parentCode ?? ''), i = 0; m && i < 20; m = m.parentCode ? byCode.get(m.parentCode) : undefined, i++)
      if (f.menus.has(m.code)) return m.label;
    return null;
  };
  return (
    <Dialog title={item ? item.name : 'New product'} onClose={onClose} variant="drawer"
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !valid} onClick={() => save.mutate()}>Save</button></>}>
      <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'menus', label: `Menus (${f.menus.size})` }, { id: 'tenants', label: `Organisations (${f.tenants.size})` }, ...(item ? [{ id: 'history' as const, label: 'History' }] : [])]} value={tab} onChange={setTab} label="Sections" />
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <label className="field"><span className="label">Code<span className="req">*</span></span><input className="input mono" value={f.code} disabled={!!item} maxLength={50} onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} /></label>
            <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} maxLength={100} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <label className="field"><span className="label">Display order</span><input className="input" type="number" min={0} step={1} value={f.sortOrder} onChange={(e) => setF({ ...f, sortOrder: e.target.value })} /></label>
          </div>
          <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active (an inactive product shows no menus to anyone)</label>
        </>
      )}
      {tab === 'menus' && (
        <>
          <p className="help">Tick a section to bring everything below it, or tick single pages.</p>
          <ErrorAlert error={menus.error} />
          {rows.map(({ item: m, depth }) => {
            const viaParent = !f.menus.has(m.code) && inheritedFrom(m.code);
            return (
              <label key={m.code} className="check" style={{ paddingLeft: depth * 22 }} title={viaParent ? `Included with ${viaParent}` : undefined}>
                <input type="checkbox" checked={f.menus.has(m.code) || !!viaParent} disabled={!!viaParent} onChange={() => flip('menus', m.code)} /> {m.label} <span className="help mono">{m.code}</span>
                {viaParent && <span className="help">included with {viaParent}</span>}
              </label>
            );
          })}
        </>
      )}
      {tab === 'tenants' && (
        <>
          <p className="help">Organisations that have this product.</p>
          <ErrorAlert error={tenants.error} />
          {tenants.data?.map((t) => (
            <label key={t.code} className="check"><input type="checkbox" checked={f.tenants.has(t.code)} onChange={() => flip('tenants', t.code)} /> {t.name} <span className="help mono">{t.code}</span></label>
          ))}
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="System" entityType="Product" entityId={item.code} />}
    </Dialog>
  );
}
