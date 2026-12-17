import { Link } from 'react-router';
import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { AssetTypeItem, CategoryItem, VendorItem } from '../../api/asset';
import { qs } from '../../api/platform';
import type { FormSummary, PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { MasterSelect } from '../../components/SearchSelect';
import { ChangedCell, MasterHistory, MasterToolbar, MemoryTree, SortTh, filterByText, sortRows, treeOrder, type MasterView, type SortState } from '../../components/MasterParts';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';

type SetupTab = 'types' | 'vendors';
const CODE = /^[A-Z0-9][A-Z0-9._-]{0,49}$/;

/** Asset types and vendors. Categories are an organisation master (Administration › Organisation › Categories). */
export function AssetSetupPage() {
  const [tab, setTab] = useState<SetupTab>('types');
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Assets</p>
          <h1 className="page-title">Asset setup</h1>
          <p className="sub">Each type belongs to a category (kept under <Link to="/admin/organisation?tab=categories">Organisation › Categories</Link>) and can have its own custom fields from a form. Vendors are who you buy from.</p>
        </div>
      </div>
      <Tabs tabs={[{ id: 'types', label: 'Asset types' }, { id: 'vendors', label: 'Vendors' }]} value={tab} onChange={setTab} label="Asset setup" />
      {tab === 'types' && <Types />}
      {tab === 'vendors' && <Vendors />}
    </>
  );
}

function ActiveChip({ active }: { active: boolean }) {
  return active ? <span className="chip published">Active</span> : <span className="chip neutral">Inactive</span>;
}

function CodeField({ value, onChange, locked }: { value: string; onChange: (v: string) => void; locked: boolean }) {
  const invalid = !locked && !!value && !CODE.test(value);
  return (
    <label className="field">
      <span className="label">Code<span className="req">*</span></span>
      <input className="input mono" value={value} disabled={locked} aria-invalid={invalid} onChange={(e) => onChange(e.target.value.toUpperCase())} maxLength={50} />
      {invalid && <span className="error-text">Letters, digits and . _ - (up to 50).</span>}
    </label>
  );
}

// ---------- Categories ----------

/** The category master (Core.Category), shown on the Organisation page. */
export function CategoriesScreen() {
  const { can } = useAuth();
  const canManage = can('Asset.Masters.Manage');
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [open, setOpen] = useState<{ item: CategoryItem | null; parent?: string } | null>(null);
  const list = useQuery({ queryKey: ['asset-categories', inactive], queryFn: () => api.get<CategoryItem[]>(`/asset/categories${qs({ includeInactive: inactive })}`) });
  const [sort, setSort] = useState<SortState>(null);
  const rows = sortRows(filterByText(treeOrder(list.data ?? []), search), sort, (c, by) => ({ name: c.name, code: c.code, life: c.usefulLifeMonths, assets: c.assetCount, active: c.isActive, changed: c.changedAt })[by]);
  return (
    <>
      <MasterToolbar plural="categories" singular="category" views={['table', 'tree', 'history']} view={view} onView={setView} search={search} onSearch={setSearch} busy={list.isFetching} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen({ item: null })}>New category</button>}
      </MasterToolbar>
      {view === 'tree' && <MemoryTree items={list.data ?? []} label="Categories" search={search} maxLevel={4} onOpen={(c) => setOpen({ item: c })} onAddChild={canManage ? (c) => setOpen({ item: null, parent: c.code }) : undefined} />}
      {view === 'history' && <MasterHistory module="Asset" entityType="Category" noun="categories" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label="Category" by="name" sort={sort} onSort={setSort} />
                <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
                <SortTh label="Useful life" by="life" sort={sort} onSort={setSort} />
                <SortTh label="Assets" by="assets" sort={sort} onSort={setSort} />
                <SortTh label="Active" by="active" sort={sort} onSort={setSort} />
                <SortTh label="Last changed" by="changed" sort={sort} onSort={setSort} />
                <th><span className="sr-only">Actions</span></th>
              </tr></thead>
              <tbody>
                {rows.map((c) => (
                  <tr key={c.code} tabIndex={0} onClick={() => setOpen({ item: c })} onKeyDown={(e) => e.key === 'Enter' && setOpen({ item: c })}>
                    {sort
                      ? <td>{c.name}{c.parentCode && <span className="help"> · under {list.data?.find((p) => p.code === c.parentCode)?.name ?? c.parentCode}</span>}</td>
                      : <td style={{ paddingLeft: 16 + (c.level - 1) * 22 }}>{c.level > 1 && <span className="tree-indent">└ </span>}{c.name}</td>}
                    <td className="num">{c.code}</td>
                    <td>{c.usefulLifeMonths ? `${c.usefulLifeMonths} months` : ''}</td>
                    <td>{c.assetCount}</td>
                    <td><ActiveChip active={c.isActive} /></td>
                    <td><ChangedCell by={c.changedBy} at={c.changedAt} /></td>
                    <td className="row-actions">{canManage && c.level < 5 && <button type="button" className="btn tiny" title={`Add a category under ${c.name}`} onClick={(e) => { e.stopPropagation(); setOpen({ item: null, parent: c.code }); }}>Add below</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {list.data?.length === 0 && <div className="empty">No categories yet. Start with broad groups such as IT, Furniture and Vehicles.</div>}
            {!!list.data?.length && rows.length === 0 && <div className="empty">No category matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <CategoryDialog item={open.item} parent={open.parent} all={list.data ?? []} onClose={() => setOpen(null)} />}
    </>
  );
}

function CategoryDialog({ item, parent, all, onClose }: { item: CategoryItem | null; parent?: string; all: CategoryItem[]; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can('Asset.Masters.Manage');
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({
    code: item?.code ?? '',
    name: item?.name ?? '',
    parentCode: item?.parentCode ?? parent ?? '',
    usefulLifeMonths: item?.usefulLifeMonths?.toString() ?? '',
    description: item?.description ?? '',
    isActive: item?.isActive ?? true,
  });
  const save = useMutation({
    mutationFn: () => api.put(`/asset/categories/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(),
      parentCode: f.parentCode || null,
      usefulLifeMonths: f.usefulLifeMonths ? Number(f.usefulLifeMonths) : null,
      description: f.description.trim() || null,
      isActive: f.isActive,
      rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['asset-categories'] }); await queryClient.invalidateQueries({ queryKey: ['lookup'] }); await queryClient.invalidateQueries({ queryKey: ['master-history'] }); onClose(); },
  });
  // A category cannot sit under itself or its own children, and the tree stops at five levels.
  const descendants = new Set<string>();
  if (item) {
    descendants.add(item.code);
    let grew = true;
    while (grew) {
      grew = false;
      for (const c of all) if (c.parentCode && descendants.has(c.parentCode) && !descendants.has(c.code)) { descendants.add(c.code); grew = true; }
    }
  }
  const notParents = new Set([...descendants, ...all.filter((c) => c.depth >= 5).map((c) => c.code)]);
  return (
    <Dialog title={item ? item.name : parent ? `New category under ${all.find((c) => c.code === parent)?.name ?? parent}` : 'New category'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <MasterSelect master="categories" label="Parent category" emptyLabel="None (top level)" exclude={notParents} value={f.parentCode} disabled={!canManage} onChange={(v) => setF({ ...f, parentCode: v })} />
            <label className="field"><span className="label">Useful life (months)</span><input className="input" type="number" min={1} max={1200} value={f.usefulLifeMonths} disabled={!canManage} onChange={(e) => setF({ ...f, usefulLifeMonths: e.target.value })} /></label>
          </div>
          <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} disabled={!canManage} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Asset" entityType="Category" entityId={item.code} />}
    </Dialog>
  );
}

// ---------- Types ----------

function Types() {
  const { can } = useAuth();
  const [inactive, setInactive] = useState(false);
  const [open, setOpen] = useState<AssetTypeItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['asset-types', inactive], queryFn: () => api.get<AssetTypeItem[]>(`/asset/types${qs({ includeInactive: inactive })}`) });
  return (
    <>
      <div className="toolbar">
        <label className="check"><input type="checkbox" checked={inactive} onChange={(e) => setInactive(e.target.checked)} /> Show inactive</label>
        {can('Asset.Masters.Manage') && <button type="button" className="btn primary" style={{ marginLeft: 'auto' }} onClick={() => setOpen('new')}>New asset type</button>}
      </div>
      <ErrorAlert error={list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Type</th><th>Code</th><th>Category</th><th>Custom fields form</th><th>Assets</th><th>Status</th></tr></thead>
          <tbody>
            {list.data?.map((t) => (
              <tr key={t.code} tabIndex={0} onClick={() => setOpen(t)} onKeyDown={(e) => e.key === 'Enter' && setOpen(t)}>
                <td>{t.name}</td><td className="num">{t.code}</td><td>{t.categoryName}</td><td className="num">{t.formCode}</td><td>{t.assetCount}</td><td><ActiveChip active={t.isActive} /></td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.length === 0 && <div className="empty">No asset types yet. Add a category first, then types such as Laptop, Desk or Forklift.</div>}
      </div>
      {open && <TypeDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function TypeDialog({ item, onClose }: { item: AssetTypeItem | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can('Asset.Masters.Manage');
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({ code: item?.code ?? '', name: item?.name ?? '', categoryCode: item?.categoryCode ?? '', formCode: item?.formCode ?? '', description: item?.description ?? '', isActive: item?.isActive ?? true });
  const forms = useQuery({ queryKey: ['forms'], queryFn: () => api.get<FormSummary[]>('/forms'), enabled: can('Configuration.Forms.View') });
  const save = useMutation({
    mutationFn: () => api.put(`/asset/types/${encodeURIComponent(f.code)}`, { name: f.name.trim(), categoryCode: f.categoryCode, formCode: f.formCode || null, description: f.description.trim() || null, isActive: f.isActive, rowVersion: item?.rowVersion ?? null }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['asset-types'] }); onClose(); },
  });
  return (
    <Dialog title={item ? item.name : 'New asset type'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim() || !f.categoryCode} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <MasterSelect master="categories" label="Category" required value={f.categoryCode} disabled={!canManage} onChange={(v) => setF({ ...f, categoryCode: v })} />
            <label className="field">
              <span className="label">Custom fields form</span>
              {forms.data ? (
                <select className="select" value={f.formCode} disabled={!canManage} onChange={(e) => setF({ ...f, formCode: e.target.value })}>
                  <option value="">None</option>
                  {forms.data.map((x) => <option key={x.code} value={x.code}>{x.name} ({x.code})</option>)}
                </select>
              ) : (
                <input className="input mono" value={f.formCode} disabled={!canManage} onChange={(e) => setF({ ...f, formCode: e.target.value.toUpperCase() })} />
              )}
              <span className="help">Build the form under Configuration → Forms, publish it, then pick it here.</span>
            </label>
          </div>
          <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} disabled={!canManage} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Asset" entityType="AssetType" entityId={item.code} />}
    </Dialog>
  );
}

// ---------- Vendors ----------

function Vendors() {
  const { can } = useAuth();
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<VendorItem | 'new' | null>(null);
  const term = useDebounced(search.trim());
  const list = useQuery({
    queryKey: ['asset-vendors', term, inactive, page],
    queryFn: () => api.get<PagedList<VendorItem>>(`/asset/vendors${qs({ search: term, includeInactive: inactive, page, pageSize: 25 })}`),
    placeholderData: keepPreviousData,
  });
  return (
    <>
      <div className="toolbar">
        <SearchBox busy={list.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search code, name or tax number" label="Search vendors" />
        <label className="check"><input type="checkbox" checked={inactive} onChange={(e) => setInactive(e.target.checked)} /> Show inactive</label>
        {can('Asset.Masters.Manage') && <button type="button" className="btn primary" style={{ marginLeft: 'auto' }} onClick={() => setOpen('new')}>New vendor</button>}
      </div>
      <ErrorAlert error={list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Vendor</th><th>Code</th><th>Contact</th><th>Tax number</th><th>Assets</th><th>Status</th></tr></thead>
          <tbody>
            {list.data?.items.map((v) => (
              <tr key={v.code} tabIndex={0} onClick={() => setOpen(v)} onKeyDown={(e) => e.key === 'Enter' && setOpen(v)}>
                <td>{v.name}</td><td className="num">{v.code}</td><td>{v.contactName}<div className="help">{[v.email, v.phone].filter(Boolean).join(' · ')}</div></td><td className="num">{v.taxNumber}</td><td>{v.assetCount}</td><td><ActiveChip active={v.isActive} /></td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.items.length === 0 && <div className="empty">{term ? 'No vendors match.' : 'No vendors yet.'}</div>}
      </div>
      {list.data && <Pager busy={list.isFetching} page={page} pageSize={25} total={list.data.total} onPage={setPage} />}
      {open && <VendorDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function VendorDialog({ item, onClose }: { item: VendorItem | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can('Asset.Masters.Manage');
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({ code: item?.code ?? '', name: item?.name ?? '', contactName: item?.contactName ?? '', email: item?.email ?? '', phone: item?.phone ?? '', taxNumber: item?.taxNumber ?? '', address: item?.address ?? '', isActive: item?.isActive ?? true });
  const blank = (s: string) => s.trim() || null;
  const save = useMutation({
    mutationFn: () => api.put(`/asset/vendors/${encodeURIComponent(f.code)}`, { name: f.name.trim(), contactName: blank(f.contactName), email: blank(f.email), phone: blank(f.phone), taxNumber: blank(f.taxNumber), address: blank(f.address), isActive: f.isActive, rowVersion: item?.rowVersion ?? null }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['asset-vendors'] }); await queryClient.invalidateQueries({ queryKey: ['asset-vendors-all'] }); onClose(); },
  });
  const text = (key: 'contactName' | 'email' | 'phone' | 'taxNumber', label: string, type = 'text') => (
    <label className="field"><span className="label">{label}</span><input className="input" type={type} value={f[key]} disabled={!canManage} onChange={(e) => setF({ ...f, [key]: e.target.value })} /></label>
  );
  return (
    <Dialog title={item ? item.name : 'New vendor'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            {text('contactName', 'Contact person')}
            {text('email', 'Email', 'email')}
            {text('phone', 'Phone', 'tel')}
            {text('taxNumber', 'Tax number (GSTIN, VAT)')}
          </div>
          <label className="field"><span className="label">Address</span><textarea className="textarea" value={f.address} disabled={!canManage} maxLength={500} onChange={(e) => setF({ ...f, address: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Asset" entityType="Vendor" entityId={item.code} />}
    </Dialog>
  );
}
