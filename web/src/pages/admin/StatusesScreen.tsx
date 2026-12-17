import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs, type StatusItem, type StatusTypeItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { LookupSelect } from '../../components/SearchSelect';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { MASTER_LISTS, useLookupList } from '../../forms/masters';

const CODE = /^[A-Z0-9][A-Z0-9._/-]{0,49}$/;

/** A code from a name: "In repair" → "IN_REPAIR". */
const codeFrom = (name: string) => name.trim().toUpperCase().replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 50);

/** Statuses (Core.Status), grouped by their fixed status type (Core.StatusType). */
export function StatusesScreen() {
  const { can } = useAuth();
  const canManage = can('Platform.Organization.Manage');
  const [inactive, setInactive] = useState(false);
  const [open, setOpen] = useState<StatusItem | 'new' | null>(null);
  const types = useQuery({ queryKey: ['status-types'], queryFn: () => api.get<StatusTypeItem[]>('/platform/status-types') });
  const list = useQuery({ queryKey: ['statuses', inactive], queryFn: () => api.get<StatusItem[]>(`/platform/statuses${qs({ includeInactive: inactive })}`) });
  const categories = useLookupList(MASTER_LISTS.categories);
  const categoryName = (code: string) => categories.data?.find((c) => c.code === code)?.label ?? code;

  return (
    <>
      <div className="status-types">
        {types.data?.map((t) => (
          <div key={t.code} className={`status-type st-${t.code.toLowerCase()}`}>
            <div className="st-head"><strong>{t.name}</strong><span className="chip-mini" title="Status types are fixed business data">Fixed</span></div>
            <p className="help">{t.description}</p>
            <span className="st-count">{t.statusCount} active status{t.statusCount === 1 ? '' : 'es'}</span>
          </div>
        ))}
      </div>
      <div className="toolbar">
        <label className="check"><input type="checkbox" checked={inactive} onChange={(e) => setInactive(e.target.checked)} /> Show inactive</label>
        {canManage && <button type="button" className="btn primary" style={{ marginLeft: 'auto' }} onClick={() => setOpen('new')}>New status</button>}
      </div>
      <ErrorAlert error={types.error ?? list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Status</th><th>Code</th><th>Status type</th><th>Visible for categories</th><th>Active</th></tr></thead>
          <tbody>
            {list.data?.map((s) => (
              <tr key={s.code} tabIndex={0} onClick={() => setOpen(s)} onKeyDown={(e) => e.key === 'Enter' && setOpen(s)}>
                <td><strong>{s.name}</strong>{s.description && <div className="help">{s.description}</div>}</td>
                <td className="num">{s.code}</td>
                <td><span className={`chip st-chip st-${s.statusTypeCode.toLowerCase()}`}>{s.statusTypeName}</span></td>
                <td>{s.categoryCodes.length ? s.categoryCodes.map(categoryName).join(', ') : <span className="help">All categories</span>}</td>
                <td>{s.isActive ? <span className="chip published">Active</span> : <span className="chip neutral">Inactive</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.length === 0 && <div className="empty">No statuses yet.</div>}
      </div>
      {open && <StatusDialog item={open === 'new' ? null : open} types={types.data ?? []} canManage={canManage} onClose={() => setOpen(null)} />}
    </>
  );
}

function StatusDialog({ item, types, canManage, onClose }: { item: StatusItem | null; types: StatusTypeItem[]; canManage: boolean; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [codeTouched, setCodeTouched] = useState(!!item);
  const [f, setF] = useState({
    code: item?.code ?? '',
    name: item?.name ?? '',
    statusTypeCode: item?.statusTypeCode ?? '',
    description: item?.description ?? '',
    sortOrder: item?.sortOrder?.toString() ?? '',
    isActive: item?.isActive ?? true,
    categoryCodes: item?.categoryCodes ?? [],
  });
  const save = useMutation({
    mutationFn: () => api.put(`/platform/statuses/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(),
      statusTypeCode: f.statusTypeCode,
      description: f.description.trim() || null,
      sortOrder: f.sortOrder ? Number(f.sortOrder) : null,
      isActive: f.isActive,
      categoryCodes: f.categoryCodes,
      rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['statuses'] });
      await queryClient.invalidateQueries({ queryKey: ['status-types'] });
      await queryClient.invalidateQueries({ queryKey: ['lookup'] });
      onClose();
    },
  });
  const codeOk = CODE.test(f.code);
  const ro = !canManage;
  return (
    <Dialog title={item ? item.name : 'New status'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !codeOk || !f.name.trim() || !f.statusTypeCode} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <div className="field">
              <label htmlFor="st-type"><span className="label">Status type</span><span className="req" aria-hidden="true">*</span></label>
              <span className="help">Allotted statuses make "Transferred to" (a user) required on the asset. Unallotted statuses need no user. Discarded statuses are offered as the reason when discarding an asset.</span>
              <select id="st-type" className="select" value={f.statusTypeCode} disabled={ro} onChange={(e) => setF({ ...f, statusTypeCode: e.target.value })}>
                <option value="">Select an option</option>
                {types.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}
              </select>
            </div>
            <label className="field"><span className="label">Status name<span className="req">*</span></span>
              <input className="input" value={f.name} disabled={ro} maxLength={100}
                onChange={(e) => setF({ ...f, name: e.target.value, code: codeTouched ? f.code : codeFrom(e.target.value) })} />
            </label>
            <label className="field"><span className="label">Code<span className="req">*</span></span>
              <input className="input mono" value={f.code} disabled={ro || !!item} maxLength={50} aria-invalid={!!f.code && !codeOk}
                onChange={(e) => { setCodeTouched(true); setF({ ...f, code: e.target.value.toUpperCase() }); }} />
              {!item && <span className="help">Filled in from the name; change it if you like. It cannot change later.</span>}
            </label>
            <label className="field"><span className="label">Sort order</span>
              <input className="input" type="number" min={0} max={100000} value={f.sortOrder} disabled={ro} onChange={(e) => setF({ ...f, sortOrder: e.target.value })} />
            </label>
          </div>
          <div className="field">
            <label htmlFor="st-cats"><span className="label">Only visible for categories</span></label>
            <span className="help">Choose the categories where this status applies. It won't show when updating assets of other categories. Leave blank to show it for all categories.</span>
            <LookupSelect multiple id="st-cats" listCode={MASTER_LISTS.categories} value={f.categoryCodes} disabled={ro} onChange={(codes) => setF({ ...f, categoryCodes: codes })} placeholder="All categories" />
          </div>
          <label className="field"><span className="label">Description</span>
            <textarea className="textarea" value={f.description} disabled={ro} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} />
          </label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={ro} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="Status" entityId={item.code} />}
    </Dialog>
  );
}
