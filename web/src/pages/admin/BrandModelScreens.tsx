import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs, type BrandItem, type ModelItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { ChangedCell, MasterHistory, MasterToolbar, SortTh, sortRows, type MasterView, type SortState } from '../../components/MasterParts';
import { MasterSelect } from '../../components/SearchSelect';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { ActiveChip, CODE, CodeField } from '../asset/AssetSetupPage';

const MANAGE = 'Platform.Organization.Manage';

/** Rows where any of the given texts contains the term (any case). */
function hit(term: string, ...texts: (string | null | undefined)[]): boolean {
  const t = term.trim().toLocaleLowerCase();
  return !t || texts.some((x) => !!x && x.toLocaleLowerCase().includes(t));
}

async function refreshMasters(queryClient: ReturnType<typeof useQueryClient>, key: string) {
  await queryClient.invalidateQueries({ queryKey: [key] });
  await queryClient.invalidateQueries({ queryKey: ['lookup'] });
  await queryClient.invalidateQueries({ queryKey: ['master-history'] });
}

// ---------- Brands ----------

/** The brand master (Core.Brand). Flat: no parent/child. Models belong to a brand. */
export function BrandsScreen() {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<BrandItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['brands', inactive], queryFn: () => api.get<BrandItem[]>(`/platform/brands${qs({ includeInactive: inactive })}`) });
  const all = list.data ?? [];
  const rows = sortRows(all.filter((b) => hit(search, b.code, b.name, b.description, b.website)), sort, (b, by) => ({
    name: b.name, code: b.code, website: b.website, models: b.modelCount, active: b.isActive, changed: b.changedAt,
  })[by]);
  return (
    <>
      <MasterToolbar plural="brands" singular="brand" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>New brand</button>}
      </MasterToolbar>
      {view === 'history' && <MasterHistory module="Platform" entityType="Brand" noun="brands" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label="Brand" by="name" sort={sort} onSort={setSort} />
                <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
                <SortTh label="Website" by="website" sort={sort} onSort={setSort} />
                <SortTh label="Models" by="models" sort={sort} onSort={setSort} />
                <SortTh label="Status" by="active" sort={sort} onSort={setSort} />
                <SortTh label="Last changed" by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((b) => (
                  <tr key={b.code} tabIndex={0} onClick={() => setOpen(b)} onKeyDown={(e) => e.key === 'Enter' && setOpen(b)}>
                    <td><strong>{b.name}</strong>{b.description && <div className="help">{b.description}</div>}</td>
                    <td className="num">{b.code}</td>
                    <td>{b.website}</td>
                    <td>{b.modelCount}</td>
                    <td><ActiveChip active={b.isActive} /></td>
                    <td><ChangedCell by={b.changedBy} at={b.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">No brands yet. Add makes such as Dell, HP or Lenovo.</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No brand matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <BrandDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function BrandDialog({ item, onClose }: { item: BrandItem | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({ code: item?.code ?? '', name: item?.name ?? '', description: item?.description ?? '', website: item?.website ?? '', isActive: item?.isActive ?? true });
  const blank = (s: string) => s.trim() || null;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/brands/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), description: blank(f.description), website: blank(f.website), isActive: f.isActive, rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await refreshMasters(queryClient, 'brands'); onClose(); },
  });
  return (
    <Dialog title={item ? item.name : 'New brand'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">Brand name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} placeholder="For example Dell" onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
          </div>
          <label className="field"><span className="label">Website</span><input className="input" type="url" value={f.website} disabled={!canManage} maxLength={256} placeholder="https://" onChange={(e) => setF({ ...f, website: e.target.value })} /></label>
          <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} disabled={!canManage} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="Brand" entityId={item.code} />}
    </Dialog>
  );
}

// ---------- Models ----------

/** The asset model master (Core.Model): optionally of one brand and one category. Flat: no parent/child. */
export function ModelsScreen() {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<ModelItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['models', inactive], queryFn: () => api.get<ModelItem[]>(`/platform/models${qs({ includeInactive: inactive })}`) });
  const all = list.data ?? [];
  const rows = sortRows(all.filter((m) => hit(search, m.code, m.name, m.brandName, m.modelNumber, m.categoryName)), sort, (m, by) => ({
    name: m.name, code: m.code, brand: m.brandName, number: m.modelNumber, category: m.categoryName, active: m.isActive, changed: m.changedAt,
  })[by]);
  return (
    <>
      <MasterToolbar plural="models" singular="model" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} searchHint="Find a model by code, name, brand, model number or category" inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>New model</button>}
      </MasterToolbar>
      {view === 'history' && <MasterHistory module="Platform" entityType="Model" noun="models" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label="Model" by="name" sort={sort} onSort={setSort} />
                <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
                <SortTh label="Brand" by="brand" sort={sort} onSort={setSort} />
                <SortTh label="Model number" by="number" sort={sort} onSort={setSort} />
                <SortTh label="Category" by="category" sort={sort} onSort={setSort} />
                <SortTh label="Status" by="active" sort={sort} onSort={setSort} />
                <SortTh label="Last changed" by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((m) => (
                  <tr key={m.code} tabIndex={0} onClick={() => setOpen(m)} onKeyDown={(e) => e.key === 'Enter' && setOpen(m)}>
                    <td><strong>{m.name}</strong>{m.description && <div className="help">{m.description}</div>}</td>
                    <td className="num">{m.code}</td>
                    <td>{m.brandName}</td>
                    <td className="num">{m.modelNumber}</td>
                    <td>{m.categoryName}</td>
                    <td><ActiveChip active={m.isActive} /></td>
                    <td><ChangedCell by={m.changedBy} at={m.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">No models yet.</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No model matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <ModelDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function ModelDialog({ item, onClose }: { item: ModelItem | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const t = (v: string | null | undefined) => v ?? '';
  const [f, setF] = useState({
    code: t(item?.code), name: t(item?.name), categoryCode: t(item?.categoryCode), brandCode: t(item?.brandCode),
    modelNumber: t(item?.modelNumber), description: t(item?.description), isActive: item?.isActive ?? true,
  });
  const blank = (s: string) => s.trim() || null;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/models/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), categoryCode: blank(f.categoryCode), brandCode: blank(f.brandCode), modelNumber: blank(f.modelNumber),
      description: blank(f.description), isActive: f.isActive, rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await refreshMasters(queryClient, 'models'); onClose(); },
  });
  return (
    <Dialog title={item ? item.name : 'New model'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">Model name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <MasterSelect master="brands" label="Brand" emptyLabel="No brand" value={f.brandCode} disabled={!canManage} onChange={(v) => setF({ ...f, brandCode: v })} />
            <label className="field"><span className="label">Model number</span><input className="input mono" value={f.modelNumber} disabled={!canManage} maxLength={100} onChange={(e) => setF({ ...f, modelNumber: e.target.value })} /></label>
          </div>
          <MasterSelect master="categories" label="Category" emptyLabel="Any category" value={f.categoryCode} disabled={!canManage} onChange={(v) => setF({ ...f, categoryCode: v })} />
          <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} disabled={!canManage} maxLength={1000} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="Model" entityId={item.code} />}
    </Dialog>
  );
}
