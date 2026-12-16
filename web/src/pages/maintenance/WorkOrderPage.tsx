import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { api } from '../../api/client';
import { money } from '../../api/asset';
import { PriorityChip, StateChip, minutesText, parseChecklist, type ChecklistLine, type WorkOrderDetails } from '../../api/maintenance';
import { localTime } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { DocumentsPanel } from '../../components/Documents';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert } from '../../components/ui';

const ACTION_LABELS: Record<string, string> = { Start: 'Start work', Hold: 'Put on hold', Complete: 'Complete', Assign: 'Assign', Cancel: 'Cancel work order' };

export function WorkOrderPage() {
  const { no = '' } = useParams();
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'work' | 'files' | 'history'>('work');
  const [assigning, setAssigning] = useState(false);
  const key = ['work-order', no];
  const wo = useQuery({ queryKey: key, queryFn: () => api.get<WorkOrderDetails>(`/maintenance/work-orders/${encodeURIComponent(no)}`) });
  const w = wo.data;

  const [lines, setLines] = useState<ChecklistLine[]>([]);
  const [costs, setCosts] = useState({ laborCost: '', partsCost: '', otherCost: '', downtimeMinutes: '', completionNotes: '' });
  useEffect(() => {
    if (!w) return;
    setLines(parseChecklist(w.checklistJson));
    setCosts({
      laborCost: w.laborCost?.toString() ?? '',
      partsCost: w.partsCost?.toString() ?? '',
      otherCost: w.otherCost?.toString() ?? '',
      downtimeMinutes: w.downtimeMinutes?.toString() ?? '',
      completionNotes: w.completionNotes ?? '',
    });
  }, [w]);

  const num = (s: string) => (s.trim() === '' ? null : Number(s));
  const act = useMutation({
    mutationFn: (action: string) =>
      api.post<WorkOrderDetails>(`/maintenance/work-orders/${encodeURIComponent(no)}/${action.toLowerCase()}`, {
        checklist: lines.length ? lines.map((l) => ({ done: l.done, note: l.note ?? null })) : null,
        laborCost: num(costs.laborCost),
        partsCost: num(costs.partsCost),
        otherCost: num(costs.otherCost),
        downtimeMinutes: num(costs.downtimeMinutes),
        completionNotes: costs.completionNotes.trim() || null,
        rowVersion: w?.rowVersion,
      }),
    onSuccess: async (saved) => {
      queryClient.setQueryData(key, saved);
      await queryClient.invalidateQueries({ queryKey: ['work-orders'] });
      await queryClient.invalidateQueries({ queryKey: ['maintenance-dashboard'] });
    },
  });

  if (wo.isLoading) return <div className="empty">Loading work order…</div>;
  if (!w) return <><ErrorAlert error={wo.error} /><p><Link to="/maintenance/work-orders">Back to work orders</Link></p></>;

  const editable = w.allowedActions.includes('Save');
  const steps = w.allowedActions.filter((a) => a !== 'Save' && a !== 'Assign');
  const total = (num(costs.laborCost) ?? 0) + (num(costs.partsCost) ?? 0) + (num(costs.otherCost) ?? 0);
  const allDone = lines.every((l) => l.done);

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/maintenance/work-orders">Work orders</Link></p>
          <div className="title-row"><h1 className="page-title">{w.title}</h1><StateChip status={w.status} /><PriorityChip priority={w.priority} /></div>
          <p className="sub">
            <span className="num">{w.workOrderNo}</span> · {w.workType} · asset <Link to={`/assets/${encodeURIComponent(w.assetTag)}`}>{w.assetTag}</Link> {w.assetName}
            {w.planCode && <> · plan {w.planCode}</>}{w.ticketNo && <> · ticket <Link to={`/tickets/${encodeURIComponent(w.ticketNo)}`}>{w.ticketNo}</Link></>}
          </p>
        </div>
        <div className="actions">
          {w.allowedActions.includes('Assign') && <button type="button" className="btn" onClick={() => setAssigning(true)}>Assign</button>}
          {editable && <button type="button" className="btn" disabled={act.isPending} onClick={() => act.mutate('Save')}>Save progress</button>}
          {steps.map((a) => (
            <button key={a} type="button" className={a === 'Cancel' ? 'btn danger' : 'btn primary'} disabled={act.isPending || (a === 'Complete' && !allDone)}
              title={a === 'Complete' && !allDone ? 'Tick every checklist item first' : undefined}
              onClick={() => { if (a !== 'Cancel' || window.confirm('Cancel this work order?')) act.mutate(a); }}>{ACTION_LABELS[a] ?? a}</button>
          ))}
        </div>
      </div>
      <ErrorAlert error={act.error} />
      <Tabs tabs={[{ id: 'work', label: 'Work' }, { id: 'files', label: 'Files' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Work order sections" />

      {tab === 'work' && (
        <div className="split">
          <div className="stack">
            {w.description && <section className="panel"><h2 className="panel-title">What needs doing</h2><p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{w.description}</p></section>}
            <section className="panel stack">
              <h2 className="panel-title">Checklist</h2>
              {lines.length === 0 && <p className="help">No checklist for this work order.</p>}
              <ul className="checklist">
                {lines.map((l, i) => (
                  <li key={i} className={l.done ? 'done' : undefined}>
                    <input type="checkbox" aria-label={l.item} checked={l.done} disabled={!editable} onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, done: e.target.checked } : x)))} />
                    <span>{l.item}</span>
                    <input className="input" placeholder="Note" value={l.note ?? ''} disabled={!editable} maxLength={500} onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, note: e.target.value } : x)))} />
                  </li>
                ))}
              </ul>
              {lines.length > 0 && <p className="help">{lines.filter((l) => l.done).length} of {lines.length} done</p>}
            </section>
            <section className="panel stack">
              <h2 className="panel-title">Costs and downtime</h2>
              <div className="row3">
                {(['laborCost', 'partsCost', 'otherCost'] as const).map((k) => (
                  <label key={k} className="field"><span className="label">{k === 'laborCost' ? 'Labour' : k === 'partsCost' ? 'Parts' : 'Other'}</span>
                    <input className="input" type="number" min={0} value={costs[k]} disabled={!editable} onChange={(e) => setCosts({ ...costs, [k]: e.target.value })} /></label>
                ))}
                <label className="field"><span className="label">Downtime (minutes)</span><input className="input" type="number" min={0} value={costs.downtimeMinutes} disabled={!editable} onChange={(e) => setCosts({ ...costs, downtimeMinutes: e.target.value })} /></label>
              </div>
              <p className="help">Total {money(total)}</p>
              <label className="field"><span className="label">Notes</span><textarea className="textarea" value={costs.completionNotes} disabled={!editable} maxLength={2000} onChange={(e) => setCosts({ ...costs, completionNotes: e.target.value })} /></label>
            </section>
          </div>
          <section className="panel">
            <h2 className="panel-title">Summary</h2>
            <dl className="kv">
              <dt>Due</dt><dd className={w.isOverdue ? 'late' : undefined}>{w.dueDate.slice(0, 10)}{w.isOverdue && ' (overdue)'}</dd>
              <dt>Technician</dt><dd>{w.assignedUserDisplayName ?? 'Unassigned'}</dd>
              {w.startedAt && <><dt>Started</dt><dd>{localTime(w.startedAt)}</dd></>}
              {w.completedAt && <><dt>{w.status === 'Cancelled' ? 'Cancelled' : 'Completed'}</dt><dd>{localTime(w.completedAt)}</dd></>}
              {w.downtimeMinutes != null && <><dt>Downtime</dt><dd>{minutesText(w.downtimeMinutes)}</dd></>}
              <dt>Cost</dt><dd>{money(w.totalCost)}</dd>
              <dt>Created</dt><dd>{localTime(w.createdAt)}{w.createdByName && <div className="help">by {w.createdByName}</div>}</dd>
            </dl>
          </section>
        </div>
      )}
      {tab === 'files' && <div className="panel"><DocumentsPanel basePath={`/maintenance/work-orders/${encodeURIComponent(w.workOrderNo)}`} canManage={editable && (can('Maintenance.WorkOrders.Execute') || can('Maintenance.WorkOrders.Manage'))} defaultCategory="Evidence" /></div>}
      {tab === 'history' && <div className="panel"><HistoryPanel module="Maintenance" entityType="WorkOrder" entityId={w.workOrderNo} /></div>}
      {assigning && <AssignDialog w={w} onClose={() => setAssigning(false)} onSaved={(saved) => { queryClient.setQueryData(key, saved); setAssigning(false); }} />}
    </>
  );
}

function AssignDialog({ w, onClose, onSaved }: { w: WorkOrderDetails; onClose: () => void; onSaved: (w: WorkOrderDetails) => void }) {
  const [user, setUser] = useState(w.assignedUserName ?? '');
  const [due, setDue] = useState(w.dueDate.slice(0, 10));
  const save = useMutation({
    mutationFn: () => api.post<WorkOrderDetails>(`/maintenance/work-orders/${encodeURIComponent(w.workOrderNo)}/assign`, { assignedUserName: user.trim() || null, dueDate: due || null, rowVersion: w.rowVersion }),
    onSuccess: onSaved,
  });
  return (
    <Dialog title={`Assign ${w.workOrderNo}`} onClose={onClose} footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending} onClick={() => save.mutate()}>Save</button></>}>
      <ErrorAlert error={save.error} />
      <UserPicker label="Technician" value={user} onChange={setUser} />
      <label className="field"><span className="label">Due</span><input className="input" type="date" value={due} onChange={(e) => setDue(e.target.value)} /></label>
    </Dialog>
  );
}
