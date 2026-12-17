import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs, type BranchItem, type ModelItem, type OrganizationItem } from '../../api/platform';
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

// ---------- Branches ----------

/** The branch master (Core.Branch). Flat: no parent/child. */
export function BranchesScreen() {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<BranchItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['branches', inactive], queryFn: () => api.get<BranchItem[]>(`/platform/branches${qs({ includeInactive: inactive })}`) });
  const all = list.data ?? [];
  const rows = sortRows(all.filter((b) => hit(search, b.code, b.name, b.city, b.organizationName, b.locationName, b.contactName)), sort, (b, by) => ({
    name: b.name, code: b.code, company: b.organizationName, location: b.locationName, city: b.city, contact: b.contactName, active: b.isActive, changed: b.changedAt,
  })[by]);
  return (
    <>
      <MasterToolbar plural="branches" singular="branch" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} searchHint="Find a branch by code, name, city, company or location" inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>New branch</button>}
      </MasterToolbar>
      {view === 'history' && <MasterHistory module="Platform" entityType="Branch" noun="branches" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label="Branch" by="name" sort={sort} onSort={setSort} />
                <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
                <SortTh label="Company" by="company" sort={sort} onSort={setSort} />
                <SortTh label="Location" by="location" sort={sort} onSort={setSort} />
                <SortTh label="City" by="city" sort={sort} onSort={setSort} />
                <SortTh label="Contact" by="contact" sort={sort} onSort={setSort} />
                <SortTh label="Status" by="active" sort={sort} onSort={setSort} />
                <SortTh label="Last changed" by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((b) => (
                  <tr key={b.code} tabIndex={0} onClick={() => setOpen(b)} onKeyDown={(e) => e.key === 'Enter' && setOpen(b)}>
                    <td><strong>{b.name}</strong></td>
                    <td className="num">{b.code}</td>
                    <td>{b.organizationName}</td>
                    <td>{b.locationName}</td>
                    <td>{b.city}{b.state && <div className="help">{b.state}</div>}</td>
                    <td>{b.contactName}<div className="help">{[b.email, b.phone].filter(Boolean).join(' · ')}</div></td>
                    <td><ActiveChip active={b.isActive} /></td>
                    <td><ChangedCell by={b.changedBy} at={b.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">No branches yet.</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No branch matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <BranchDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

type BranchText = 'name' | 'contactName' | 'email' | 'phone' | 'addressLine1' | 'addressLine2' | 'city' | 'state' | 'postalCode' | 'country';

function BranchDialog({ item, onClose }: { item: BranchItem | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const companies = useQuery({ queryKey: ['organizations'], queryFn: () => api.get<OrganizationItem[]>('/platform/organizations') });
  const t = (v: string | null | undefined) => v ?? '';
  const [f, setF] = useState({
    code: t(item?.code), name: t(item?.name), organizationCode: t(item?.organizationCode), locationCode: t(item?.locationCode),
    contactName: t(item?.contactName), email: t(item?.email), phone: t(item?.phone), addressLine1: t(item?.addressLine1),
    addressLine2: t(item?.addressLine2), city: t(item?.city), state: t(item?.state), postalCode: t(item?.postalCode),
    country: t(item?.country), isActive: item?.isActive ?? true,
  });
  const blank = (s: string) => s.trim() || null;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/branches/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), organizationCode: blank(f.organizationCode), locationCode: blank(f.locationCode), contactName: blank(f.contactName),
      email: blank(f.email), phone: blank(f.phone), addressLine1: blank(f.addressLine1), addressLine2: blank(f.addressLine2),
      city: blank(f.city), state: blank(f.state), postalCode: blank(f.postalCode), country: blank(f.country), isActive: f.isActive,
      rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await refreshMasters(queryClient, 'branches'); onClose(); },
  });
  const text = (key: BranchText, label: string, opts: { type?: string; max?: number; required?: boolean } = {}) => (
    <label className="field">
      <span className="label">{label}{opts.required && <span className="req">*</span>}</span>
      <input className="input" type={opts.type ?? 'text'} value={f[key]} disabled={!canManage} maxLength={opts.max ?? 200} onChange={(e) => setF({ ...f, [key]: e.target.value })} />
    </label>
  );
  return (
    <Dialog title={item ? item.name : 'New branch'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <h3 className="form-group-title">Branch</h3>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            {text('name', 'Branch name', { required: true })}
            <label className="field">
              <span className="label">Company</span>
              <select className="input" value={f.organizationCode} disabled={!canManage} onChange={(e) => setF({ ...f, organizationCode: e.target.value })}>
                <option value="">No company</option>
                {companies.data?.filter((o) => o.isActive || o.code === f.organizationCode).map((o) => <option key={o.code} value={o.code}>{o.name}</option>)}
              </select>
            </label>
            <MasterSelect master="locations" label="Location" emptyLabel="No location" value={f.locationCode} disabled={!canManage} onChange={(v) => setF({ ...f, locationCode: v })} />
          </div>
          <h3 className="form-group-title">Contact</h3>
          <div className="row2">
            {text('contactName', 'Contact person name')}
            {text('email', 'Email address', { type: 'email', max: 256 })}
            {text('phone', 'Contact phone number', { type: 'tel', max: 50 })}
          </div>
          <h3 className="form-group-title">Address</h3>
          <div className="row2">
            {text('addressLine1', 'Address line 1')}
            {text('addressLine2', 'Address line 2')}
            {text('city', 'City', { max: 100 })}
            {text('state', 'State', { max: 100 })}
            {text('postalCode', 'ZIP / postal code', { max: 20 })}
            {text('country', 'Country', { max: 100 })}
          </div>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="Branch" entityId={item.code} />}
    </Dialog>
  );
}

// ---------- Models ----------

/** The asset model master (Core.Model): make and model number, optionally of one category. Flat: no parent/child. */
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
  const rows = sortRows(all.filter((m) => hit(search, m.code, m.name, m.manufacturer, m.modelNumber, m.categoryName)), sort, (m, by) => ({
    name: m.name, code: m.code, manufacturer: m.manufacturer, number: m.modelNumber, category: m.categoryName, active: m.isActive, changed: m.changedAt,
  })[by]);
  return (
    <>
      <MasterToolbar plural="models" singular="model" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} searchHint="Find a model by code, name, manufacturer, model number or category" inactive={inactive} onInactive={setInactive}>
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
                <SortTh label="Manufacturer" by="manufacturer" sort={sort} onSort={setSort} />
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
                    <td>{m.manufacturer}</td>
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
    code: t(item?.code), name: t(item?.name), categoryCode: t(item?.categoryCode), manufacturer: t(item?.manufacturer),
    modelNumber: t(item?.modelNumber), description: t(item?.description), isActive: item?.isActive ?? true,
  });
  const blank = (s: string) => s.trim() || null;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/models/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), categoryCode: blank(f.categoryCode), manufacturer: blank(f.manufacturer), modelNumber: blank(f.modelNumber),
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
            <label className="field"><span className="label">Manufacturer</span><input className="input" value={f.manufacturer} disabled={!canManage} maxLength={200} placeholder="For example Dell, HP, Lenovo" onChange={(e) => setF({ ...f, manufacturer: e.target.value })} /></label>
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
