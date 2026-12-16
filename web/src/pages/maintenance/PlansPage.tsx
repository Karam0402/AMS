import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import { FREQUENCIES, PRIORITIES, PriorityChip, parseChecklist, type PlanDetails, type PlanListItem } from '../../api/maintenance';
import { localTime, qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';

const CODE = /^[A-Z0-9][A-Z0-9._-]{0,49}$/;
const UNIT: Record<string, [string, string]> = { Daily: ['day', 'days'], Weekly: ['week', 'weeks'], Monthly: ['month', 'months'], Quarterly: ['quarter', 'quarters'], Yearly: ['year', 'years'] };
export const every = (f: string, n: number) => (n === 1 ? f : `Every ${n} ${UNIT[f]?.[1] ?? f}`);

export function PlansPage() {
  const { can } = useAuth();
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<string | 'new' | null>(null);
  const term = useDebounced(search.trim());
  const list = useQuery({
    queryKey: ['plans', term, inactive, page],
    queryFn: () => api.get<PagedList<PlanListItem>>(`/maintenance/plans${qs({ search: term, includeInactive: inactive, page, pageSize: 25 })}`),
    placeholderData: keepPreviousData,
  });
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Maintenance</p>
          <h1 className="page-title">Maintenance plans</h1>
          <p className="sub">Each plan services one asset on a schedule. Its work order is created automatically the chosen number of days before it is due.</p>
        </div>
        {can('Maintenance.Plans.Manage') && <div className="actions"><button type="button" className="btn primary" onClick={() => setOpen('new')}>New plan</button></div>}
      </div>
      <div className="toolbar">
        <SearchBox busy={list.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search plan code, name or asset tag" label="Search plans" />
        <label className="check"><input type="checkbox" checked={inactive} onChange={(e) => setInactive(e.target.checked)} /> Show inactive</label>
      </div>
      <ErrorAlert error={list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Plan</th><th>Asset</th><th>Schedule</th><th>Next due</th><th>Priority</th><th>Technician</th><th>Open work orders</th></tr></thead>
          <tbody>
            {list.data?.items.map((p) => (
              <tr key={p.code} tabIndex={0} onClick={() => setOpen(p.code)} onKeyDown={(e) => e.key === 'Enter' && setOpen(p.code)} className={p.isActive ? undefined : 'muted'}>
                <td><div className="num">{p.code}</div><div>{p.name}</div>{!p.isActive && <span className="chip neutral">Inactive</span>}</td>
                <td><div className="num">{p.assetTag}</div><div className="help">{p.assetName}</div></td>
                <td>{every(p.frequency, p.intervalCount)}{p.leadDays > 0 && <div className="help">{p.leadDays} days ahead</div>}</td>
                <td>{p.nextDueDate.slice(0, 10)}</td>
                <td><PriorityChip priority={p.priority} /></td>
                <td>{p.assignedUserDisplayName ?? <span className="help">Unassigned</span>}</td>
                <td>{p.openWorkOrders}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.items.length === 0 && <div className="empty">{term ? 'No plans match.' : 'No maintenance plans yet.'}</div>}
      </div>
      {list.data && <Pager busy={list.isFetching} page={page} pageSize={25} total={list.data.total} onPage={setPage} />}
      {open && <PlanDialog code={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

export function PlanDialog({ code, assetTag, onClose }: { code: string | null; assetTag?: string; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can('Maintenance.Plans.Manage');
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const details = useQuery({ queryKey: ['plan', code], queryFn: () => api.get<PlanDetails>(`/maintenance/plans/${encodeURIComponent(code!)}`), enabled: !!code });
  const d = details.data;
  const [f, setF] = useState<null | { code: string; name: string; assetTag: string; frequency: string; intervalCount: string; startDate: string; leadDays: string; priority: string; assignedUserName: string; estimatedMinutes: string; estimatedCost: string; instructions: string; checklist: string[]; isActive: boolean }>(null);
  if (!f && (!code || d)) {
    setF({
      code: d?.code ?? '',
      name: d?.name ?? '',
      assetTag: d?.assetTag ?? assetTag ?? '',
      frequency: d?.frequency ?? 'Monthly',
      intervalCount: String(d?.intervalCount ?? 1),
      startDate: d?.startDate.slice(0, 10) ?? new Date().toISOString().slice(0, 10),
      leadDays: String(d?.leadDays ?? 3),
      priority: d?.priority ?? 'Medium',
      assignedUserName: d?.assignedUserName ?? '',
      estimatedMinutes: d?.estimatedMinutes?.toString() ?? '',
      estimatedCost: d?.estimatedCost?.toString() ?? '',
      instructions: d?.instructions ?? '',
      checklist: parseChecklist(d?.checklistJson).map((l) => l.item),
      isActive: d?.isActive ?? true,
    });
  }
  const save = useMutation({
    mutationFn: () => api.put(`/maintenance/plans/${encodeURIComponent(f!.code)}`, {
      name: f!.name.trim(),
      assetTag: f!.assetTag.trim(),
      frequency: f!.frequency,
      intervalCount: Number(f!.intervalCount) || 1,
      startDate: f!.startDate,
      leadDays: Number(f!.leadDays) || 0,
      priority: f!.priority,
      assignedUserName: f!.assignedUserName.trim() || null,
      estimatedMinutes: f!.estimatedMinutes ? Number(f!.estimatedMinutes) : null,
      estimatedCost: f!.estimatedCost ? Number(f!.estimatedCost) : null,
      instructions: f!.instructions.trim() || null,
      checklist: f!.checklist.map((c) => c.trim()).filter(Boolean),
      isActive: f!.isActive,
      rowVersion: d?.rowVersion ?? null,
    }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['plans'] }); await queryClient.invalidateQueries({ queryKey: ['plan'] }); onClose(); },
  });
  const generate = useMutation({
    mutationFn: () => api.post<{ workOrderNumbers: string[] }>(`/maintenance/plans/${encodeURIComponent(code!)}/generate`),
    onSuccess: (r) => { const no = r.workOrderNumbers[0]; if (no) navigate(`/maintenance/work-orders/${encodeURIComponent(no)}`); },
  });

  const footer = canManage && f ? (
    <>
      {code && can('Maintenance.WorkOrders.Manage') && d?.isActive && <button type="button" className="btn" style={{ marginRight: 'auto' }} disabled={generate.isPending} onClick={() => generate.mutate()}>Create next work order now</button>}
      <button type="button" className="btn" onClick={onClose}>Cancel</button>
      <button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim() || !f.assetTag.trim()} onClick={() => save.mutate()}>Save</button>
    </>
  ) : undefined;

  return (
    <Dialog title={d ? d.name : 'New maintenance plan'} onClose={onClose} variant="drawer" footer={footer}>
      {code && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={details.error ?? save.error ?? generate.error} />
      {tab === 'details' && f && (
        <>
          <div className="row2">
            <label className="field"><span className="label">Code<span className="req">*</span></span><input className="input mono" value={f.code} disabled={!!code} maxLength={50} onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} /></label>
            <label className="field"><span className="label">Asset tag<span className="req">*</span></span><input className="input mono" value={f.assetTag} disabled={!canManage} onChange={(e) => setF({ ...f, assetTag: e.target.value.toUpperCase() })} /></label>
          </div>
          <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
          <div className="row3">
            <label className="field"><span className="label">Frequency</span><select className="select" value={f.frequency} disabled={!canManage} onChange={(e) => setF({ ...f, frequency: e.target.value })}>{FREQUENCIES.map((x) => <option key={x}>{x}</option>)}</select></label>
            <label className="field"><span className="label">Every</span><input className="input" type="number" min={1} max={365} value={f.intervalCount} disabled={!canManage} onChange={(e) => setF({ ...f, intervalCount: e.target.value })} /></label>
            <label className="field"><span className="label">Starts</span><input className="input" type="date" value={f.startDate} disabled={!canManage} onChange={(e) => setF({ ...f, startDate: e.target.value })} /></label>
            <label className="field"><span className="label">Create work order (days before)</span><input className="input" type="number" min={0} max={90} value={f.leadDays} disabled={!canManage} onChange={(e) => setF({ ...f, leadDays: e.target.value })} /></label>
            <label className="field"><span className="label">Priority</span><select className="select" value={f.priority} disabled={!canManage} onChange={(e) => setF({ ...f, priority: e.target.value })}>{PRIORITIES.map((x) => <option key={x}>{x}</option>)}</select></label>
            <label className="field"><span className="label">Estimated minutes</span><input className="input" type="number" min={1} value={f.estimatedMinutes} disabled={!canManage} onChange={(e) => setF({ ...f, estimatedMinutes: e.target.value })} /></label>
            <label className="field"><span className="label">Estimated cost</span><input className="input" type="number" min={0} value={f.estimatedCost} disabled={!canManage} onChange={(e) => setF({ ...f, estimatedCost: e.target.value })} /></label>
          </div>
          <UserPicker label="Technician" value={f.assignedUserName} onChange={(v) => setF({ ...f, assignedUserName: v })} />
          <label className="field"><span className="label">Instructions</span><textarea className="textarea" value={f.instructions} disabled={!canManage} maxLength={2000} onChange={(e) => setF({ ...f, instructions: e.target.value })} /></label>
          <div className="field">
            <span className="label">Checklist</span>
            <div className="list-editor">
              {f.checklist.map((item, i) => (
                <div key={i} className="row">
                  <input className="input" value={item} disabled={!canManage} maxLength={300} aria-label={`Checklist item ${i + 1}`} onChange={(e) => setF({ ...f, checklist: f.checklist.map((x, j) => (j === i ? e.target.value : x)) })} />
                  {canManage && <button type="button" className="icon-btn" aria-label="Remove item" onClick={() => setF({ ...f, checklist: f.checklist.filter((_, j) => j !== i) })}>✕</button>}
                </div>
              ))}
              {canManage && <button type="button" className="btn small" style={{ alignSelf: 'flex-start' }} onClick={() => setF({ ...f, checklist: [...f.checklist, ''] })}>Add item</button>}
            </div>
          </div>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
          {d && (
            <div className="note">
              Next due {d.nextDueDate.slice(0, 10)}. Then {d.upcomingDates?.split(',').slice(1).join(', ')}.
              {d.lastGeneratedAt && <> Last work order created {localTime(d.lastGeneratedAt)}.</>}
            </div>
          )}
        </>
      )}
      {tab === 'history' && code && <HistoryPanel module="Maintenance" entityType="Plan" entityId={code} />}
    </Dialog>
  );
}
