import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs, type StatusItem, type StatusTypeItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { LookupSelect, SearchSelect, type SelectItem } from '../../components/SearchSelect';
import { ChangedCell, MasterHistory, MasterToolbar, MemoryTree, SortTh, filterByText, sortRows, treeOrder, type MasterView, type SortState } from '../../components/MasterParts';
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
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [open, setOpen] = useState<{ item: StatusItem | null; parent?: StatusItem } | null>(null);
  const types = useQuery({ queryKey: ['status-types'], queryFn: () => api.get<StatusTypeItem[]>('/platform/status-types') });
  const list = useQuery({ queryKey: ['statuses', inactive], queryFn: () => api.get<StatusItem[]>(`/platform/statuses${qs({ includeInactive: inactive })}`) });
  const categories = useLookupList(MASTER_LISTS.categories);
  const categoryName = (code: string) => categories.data?.find((c) => c.code === code)?.label ?? code;
  const [sort, setSort] = useState<SortState>(null);
  const rows = sortRows(filterByText(treeOrder(list.data ?? []), search), sort, (s, by) => ({ name: s.name, code: s.code, type: s.statusTypeName, categories: s.categoryCodes.map(categoryName).join(', '), active: s.isActive, changed: s.changedAt })[by]);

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
      <MasterToolbar plural="statuses" singular="status" views={['table', 'tree', 'history']} view={view} onView={setView} search={search} onSearch={setSearch} busy={list.isFetching} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen({ item: null })}>New status</button>}
      </MasterToolbar>
      <ErrorAlert error={types.error ?? list.error} />
      {view === 'history' && <MasterHistory module="Platform" entityType="Status" noun="statuses" />}
      {view === 'tree' && <MemoryTree items={list.data ?? []} label="Statuses" search={search} maxLevel={2} onOpen={(s) => setOpen({ item: s })} onAddChild={canManage ? (s) => setOpen({ item: null, parent: s }) : undefined}
        badge={(s) => <span className={`chip st-chip st-${s.statusTypeCode.toLowerCase()}`}>{s.statusTypeName}</span>} />}
      {view === 'table' && <div className="table-wrap">
        <table className="t clickable">
          <thead><tr>
            <SortTh label="Status" by="name" sort={sort} onSort={setSort} />
            <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
            <SortTh label="Status type" by="type" sort={sort} onSort={setSort} />
            <SortTh label="Visible for categories" by="categories" sort={sort} onSort={setSort} />
            <SortTh label="Active" by="active" sort={sort} onSort={setSort} />
            <SortTh label="Last changed" by="changed" sort={sort} onSort={setSort} />
            <th><span className="sr-only">Actions</span></th>
          </tr></thead>
          <tbody>
            {rows.map((s) => (
              <tr key={s.code} tabIndex={0} onClick={() => setOpen({ item: s })} onKeyDown={(e) => e.key === 'Enter' && setOpen({ item: s })}>
                <td style={sort ? undefined : { paddingLeft: 16 + (s.level - 1) * 22 }}>{!sort && s.level > 1 && <span className="tree-indent">└ </span>}<strong>{s.name}</strong>{sort && s.parentName && <span className="help"> · under {s.parentName}</span>}{s.description && <div className="help">{s.description}</div>}</td>
                <td className="num">{s.code}</td>
                <td><span className={`chip st-chip st-${s.statusTypeCode.toLowerCase()}`}>{s.statusTypeName}</span></td>
                <td>{s.categoryCodes.length ? s.categoryCodes.map(categoryName).join(', ') : <span className="help">All categories</span>}</td>
                <td>{s.isActive ? <span className="chip published">Active</span> : <span className="chip neutral">Inactive</span>}</td>
                <td><ChangedCell by={s.changedBy} at={s.changedAt} /></td>
                <td className="row-actions">{canManage && s.level < 3 && <button type="button" className="btn tiny" title={`Add a status under ${s.name}`} onClick={(e) => { e.stopPropagation(); setOpen({ item: null, parent: s }); }}>Add below</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.length === 0 && <div className="empty">No statuses yet.</div>}
        {!!list.data?.length && rows.length === 0 && <div className="empty">No status matches "{search.trim()}".</div>}
      </div>}
      {open && <StatusDialog item={open.item} parent={open.parent} all={list.data ?? []} types={types.data ?? []} canManage={canManage} onClose={() => setOpen(null)} />}
    </>
  );
}

export function StatusDialog({ item, parent, all, types, canManage, onClose, onSaved }: { item: StatusItem | null; parent?: StatusItem; all: StatusItem[]; types: StatusTypeItem[]; canManage: boolean; onClose: () => void; onSaved?: (code: string) => void }) {
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [codeTouched, setCodeTouched] = useState(!!item);
  const [f, setF] = useState({
    code: item?.code ?? '',
    name: item?.name ?? '',
    statusTypeCode: item?.statusTypeCode ?? parent?.statusTypeCode ?? '',
    parentCode: item?.parentCode ?? parent?.code ?? '',
    description: item?.description ?? '',
    sortOrder: item?.sortOrder?.toString() ?? '',
    isActive: item?.isActive ?? true,
    categoryCodes: item?.categoryCodes ?? [],
  });
  const save = useMutation({
    mutationFn: () => api.put(`/platform/statuses/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(),
      statusTypeCode: f.statusTypeCode,
      parentCode: f.parentCode || null,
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
      await queryClient.invalidateQueries({ queryKey: ['master-history'] });
      onSaved?.(f.code);
      onClose();
    },
  });
  const codeOk = CODE.test(f.code);
  // A parent: same status type, not this status or anything below it, and itself at most level 2.
  const below = new Set<string>(item ? [item.code] : []);
  for (let grew = true; grew;) {
    grew = false;
    for (const x of all) if (x.parentCode && below.has(x.parentCode) && !below.has(x.code)) { below.add(x.code); grew = true; }
  }
  const levels = new Map(treeOrder(all).map((x) => [x.code, x.level]));
  const parents: SelectItem[] = all
    .filter((x) => x.statusTypeCode === f.statusTypeCode && !below.has(x.code) && (levels.get(x.code) ?? 1) < 3)
    .map((x) => ({ code: x.code, label: x.name, hint: x.parentName ?? null, isActive: x.isActive }));
  const parentRow = all.find((x) => x.code === f.parentCode);
  const ro = !canManage;
  return (
    <Dialog title={item ? item.name : parent ? `New status under ${parent.name}` : 'New status'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !codeOk || !f.name.trim() || !f.statusTypeCode} onClick={() => save.mutate()}>Save</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <div className="field">
              <label htmlFor="st-type"><span className="label">Status type</span><span className="req" aria-hidden="true">*</span></label>
              <span className="help">Allotted statuses make "Transferred to" (a user) required on the asset. Unallotted statuses need no user. Discarded statuses are offered as the reason when discarding an asset.</span>
              <select id="st-type" className="select" value={f.statusTypeCode} disabled={ro || !!f.parentCode} onChange={(e) => setF({ ...f, statusTypeCode: e.target.value })}>
                <option value="">Select an option</option>
                {types.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}
              </select>
            </div>
            <div className="field">
              <label htmlFor="st-parent"><span className="label">Parent status</span></label>
              <span className="help">Select this if the status should be a sub-status of another. It takes the parent's status type.</span>
              <SearchSelect id="st-parent" items={parents} value={f.parentCode} disabled={ro || !f.statusTypeCode} emptyLabel="None (top level)"
                placeholder={f.statusTypeCode ? 'None (top level)' : 'Choose the status type first'}
                onChange={(code) => setF({ ...f, parentCode: code, statusTypeCode: all.find((x) => x.code === code)?.statusTypeCode ?? f.statusTypeCode })} />
              {parentRow && <span className="help">Under {parentRow.name} ({parentRow.statusTypeName}).</span>}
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
