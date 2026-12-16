import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import { api } from '../../api/client';
import {
  PRIORITIES, PriorityChip, SEVERITIES, StateChip, dueText, label, minutesText,
  type TicketActivity, type TicketCategory, type TicketDetails,
} from '../../api/maintenance';
import { localTime } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { DocumentsPanel } from '../../components/Documents';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert } from '../../components/ui';
import { NewWorkOrderDialog } from '../maintenance/WorkOrdersPage';

const STEP_LABELS: Record<string, string> = {
  Assigned: 'Back to assigned', InProgress: 'Start work', OnHold: 'Put on hold', Resolved: 'Resolve', Closed: 'Close', New: 'Back to new',
};

function stepLabel(from: string, to: string) {
  if ((from === 'Resolved' || from === 'Closed') && to !== 'Closed') return 'Reopen';
  if (from === 'OnHold' && to === 'InProgress') return 'Resume work';
  return STEP_LABELS[to] ?? label(to);
}

function SlaTarget({ title, due, metAt, breached, paused }: { title: string; due: string; metAt?: string | null; breached: boolean; paused: boolean }) {
  let text: React.ReactNode;
  if (metAt) text = <span className={breached ? 'late' : undefined}>{breached ? 'Met late' : 'Met'} · {localTime(metAt)}</span>;
  else if (paused) text = <span className="help">Paused while on hold</span>;
  else { const d = dueText(due); text = <span className={d.late ? 'late' : undefined}>{d.late ? 'Overdue by ' + d.text.replace(' late', '') : 'Due ' + d.text}</span>; }
  return <><dt>{title}</dt><dd>{text}<div className="help">Target {localTime(due)}</div></dd></>;
}

export function TicketPage() {
  const { no = '' } = useParams();
  const { can } = useAuth();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'conversation' | 'files' | 'history'>('conversation');
  const [dialog, setDialog] = useState<null | { kind: 'status'; to: string } | { kind: 'assign' } | { kind: 'edit' } | { kind: 'escalate' } | { kind: 'workorder' }>(null);
  const key = ['ticket', no];
  const ticket = useQuery({ queryKey: key, queryFn: () => api.get<TicketDetails>(`/tickets/${encodeURIComponent(no)}`) });
  const activity = useQuery({ queryKey: ['ticket-activity', no], queryFn: () => api.get<TicketActivity>(`/tickets/${encodeURIComponent(no)}/activity`) });
  const t = ticket.data;

  const refresh = async (saved?: TicketDetails) => {
    if (saved) queryClient.setQueryData(key, saved);
    setDialog(null);
    await Promise.all([
      ...(saved ? [] : [queryClient.invalidateQueries({ queryKey: key })]),
      queryClient.invalidateQueries({ queryKey: ['ticket-activity', no] }),
      queryClient.invalidateQueries({ queryKey: ['tickets'] }),
      queryClient.invalidateQueries({ queryKey: ['ticket-dashboard'] }),
    ]);
  };

  if (ticket.isLoading) return <div className="empty">Loading ticket…</div>;
  if (!t) return <><ErrorAlert error={ticket.error} /><p><Link to="/tickets">Back to tickets</Link></p></>;

  const open = t.status !== 'Resolved' && t.status !== 'Closed';
  const paused = t.status === 'OnHold';

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/tickets">Tickets</Link></p>
          <div className="title-row"><h1 className="page-title">{t.title}</h1><StateChip status={t.status} /><PriorityChip priority={t.priority} /></div>
          <p className="sub">
            <span className="num">{t.ticketNo}</span> · {t.categoryName} · {SEVERITIES.find((s) => s.code === t.severity)?.label ?? t.severity}
            {t.assetTag && <> · asset <Link to={`/assets/${encodeURIComponent(t.assetTag)}`}>{t.assetTag}</Link> {t.assetName}</>}
            {t.escalationLevel > 0 && <> · <span className="late">escalated level {t.escalationLevel}</span></>}
          </p>
        </div>
        <div className="actions">
          {t.canWork && open && <button type="button" className="btn" onClick={() => setDialog({ kind: 'assign' })}>Assign</button>}
          {t.canWork && open && <button type="button" className="btn" onClick={() => setDialog({ kind: 'edit' })}>Edit</button>}
          {t.canWork && open && t.escalationLevel < 3 && <button type="button" className="btn" onClick={() => setDialog({ kind: 'escalate' })}>Escalate</button>}
          {t.canWork && can('Maintenance.WorkOrders.Manage') && open && <button type="button" className="btn" onClick={() => setDialog({ kind: 'workorder' })}>Create work order</button>}
          {t.nextStatuses.map((s) => (
            <button key={s} type="button" className="btn primary" onClick={() => setDialog({ kind: 'status', to: s })}>{stepLabel(t.status, s)}</button>
          ))}
        </div>
      </div>
      <Tabs tabs={[{ id: 'conversation', label: 'Conversation' }, { id: 'files', label: 'Files' }, { id: 'history', label: 'Change history' }]} value={tab} onChange={setTab} label="Ticket sections" />

      {tab === 'conversation' && (
        <div className="split">
          <div className="stack">
            <section className="panel">
              <h2 className="panel-title">Reported problem</h2>
              <p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{t.description || <span className="help">No details given.</span>}</p>
            </section>
            {(t.resolution || t.rootCause) && (
              <section className="panel">
                <h2 className="panel-title">Resolution</h2>
                {t.resolution && <p style={{ whiteSpace: 'pre-wrap', marginTop: 0 }}>{t.resolution}</p>}
                {t.rootCause && <><div className="label">Root cause</div><p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{t.rootCause}</p></>}
              </section>
            )}
            <section className="panel stack">
              <h2 className="panel-title">Updates</h2>
              <ErrorAlert error={activity.error} />
              <Timeline activity={activity.data} />
              <CommentBox ticketNo={t.ticketNo} canWork={t.canWork} onPosted={() => void refresh()} />
            </section>
          </div>
          <section className="panel">
            <h2 className="panel-title">Details</h2>
            <dl className="kv">
              <dt>Reported by</dt><dd>{t.reportedByName ?? '–'}<div className="help">{localTime(t.createdAt)}</div></dd>
              <dt>Assignee</dt><dd>{t.assignedUserDisplayName ?? 'Unassigned'}</dd>
              <SlaTarget title="First response" due={t.responseDueAt} metAt={t.firstRespondedAt} breached={t.responseBreached} paused={paused} />
              <SlaTarget title="Resolution" due={t.resolutionDueAt} metAt={t.resolvedAt} breached={t.resolutionBreached} paused={paused} />
              {t.onHoldMinutes > 0 && <><dt>Time on hold</dt><dd>{minutesText(t.onHoldMinutes)}</dd></>}
              {t.escalatedToName && <><dt>Escalated to</dt><dd>{t.escalatedToName}{t.escalatedAt && <div className="help">{localTime(t.escalatedAt)}</div>}</dd></>}
              {t.reopenCount > 0 && <><dt>Reopened</dt><dd>{t.reopenCount} time{t.reopenCount === 1 ? '' : 's'}</dd></>}
              {t.closedAt && <><dt>Closed</dt><dd>{localTime(t.closedAt)}</dd></>}
            </dl>
          </section>
        </div>
      )}
      {tab === 'files' && <div className="panel"><DocumentsPanel basePath={`/tickets/${encodeURIComponent(t.ticketNo)}`} canManage={open && (t.canWork || t.isReporter)} defaultCategory="Screenshot" /></div>}
      {tab === 'history' && <div className="panel"><HistoryPanel module="Ticket" entityType="Ticket" entityId={t.ticketNo} /></div>}

      {dialog?.kind === 'status' && <StatusDialog t={t} to={dialog.to} onClose={() => setDialog(null)} onSaved={refresh} />}
      {dialog?.kind === 'assign' && <AssignDialog t={t} onClose={() => setDialog(null)} onSaved={refresh} />}
      {dialog?.kind === 'edit' && <EditDialog t={t} onClose={() => setDialog(null)} onSaved={refresh} />}
      {dialog?.kind === 'escalate' && <EscalateDialog t={t} onClose={() => setDialog(null)} onSaved={refresh} />}
      {dialog?.kind === 'workorder' && (
        <NewWorkOrderDialog ticketNo={t.ticketNo} assetTag={t.assetTag ?? ''} defaultTitle={t.title} onClose={() => setDialog(null)}
          onCreated={(w) => { void queryClient.invalidateQueries({ queryKey: key }); navigate(`/maintenance/work-orders/${encodeURIComponent(w.workOrderNo)}`); }} />
      )}
    </>
  );
}

const EVENT_TEXT: Record<string, string> = {
  Created: 'raised the ticket', Assigned: 'assigned', StatusChanged: 'changed status', Escalated: 'escalated', AutoEscalated: 'Escalated automatically',
  Updated: 'updated the ticket', Reopened: 'reopened', WorkOrderCreated: 'created a work order',
};

/** Comments and events in time order; internal notes are highlighted. */
function Timeline({ activity }: { activity?: TicketActivity }) {
  if (!activity) return <p className="help">Loading…</p>;
  const items = [
    ...activity.comments.map((c) => ({ at: c.createdAt, node: (
      <div key={`c${c.commentId}`} className={c.isInternal ? 'bubble internal' : 'bubble'}>
        <div className="meta">{c.authorName ?? 'Someone'} · {localTime(c.createdAt)}{c.isInternal && ' · internal note'}</div>
        <div className="body">{c.body}</div>
      </div>
    ) })),
    ...activity.events.map((e) => ({ at: e.createdAt, node: (
      <div key={`e${e.eventId}`} className="event-line">
        {e.eventType === 'AutoEscalated' ? EVENT_TEXT.AutoEscalated : <><strong>{e.byName ?? 'System'}</strong> {EVENT_TEXT[e.eventType] ?? e.eventType}</>}
        {e.fromStatus && e.toStatus && <> from {label(e.fromStatus)} to {label(e.toStatus)}</>}
        {!e.fromStatus && e.toStatus && e.eventType !== 'Created' && <> to {label(e.toStatus)}</>}
        {e.toUserName && <>{e.eventType === 'Created' ? ' and assigned it' : ''} to {e.toUserName}</>}
        {e.remarks && <> · {e.remarks}</>}
        {' · '}{localTime(e.createdAt)}
      </div>
    ) })),
  ].sort((a, b) => a.at.localeCompare(b.at));
  if (items.length === 0) return <p className="help">No updates yet.</p>;
  return <div className="thread">{items.map((i) => i.node)}</div>;
}

function CommentBox({ ticketNo, canWork, onPosted }: { ticketNo: string; canWork: boolean; onPosted: () => void }) {
  const [body, setBody] = useState('');
  const [internal, setInternal] = useState(false);
  const post = useMutation({
    mutationFn: () => api.post(`/tickets/${encodeURIComponent(ticketNo)}/comments`, { body: body.trim(), isInternal: internal }),
    onSuccess: () => { setBody(''); setInternal(false); onPosted(); },
  });
  return (
    <div className="stack">
      <ErrorAlert error={post.error} />
      <label className="field"><span className="label">Add an update</span><textarea className="textarea" value={body} maxLength={4000} onChange={(e) => setBody(e.target.value)} placeholder={canWork ? 'Reply to the reporter, or add an internal note' : 'Add more information'} /></label>
      <div className="toolbar" style={{ justifyContent: 'space-between' }}>
        {canWork ? <label className="check"><input type="checkbox" checked={internal} onChange={(e) => setInternal(e.target.checked)} /> Internal note (only the service team sees it)</label> : <span />}
        <button type="button" className="btn primary" disabled={post.isPending || !body.trim()} onClick={() => post.mutate()}>Post</button>
      </div>
    </div>
  );
}

function StatusDialog({ t, to, onClose, onSaved }: { t: TicketDetails; to: string; onClose: () => void; onSaved: (t: TicketDetails) => void }) {
  const [remarks, setRemarks] = useState('');
  const [resolution, setResolution] = useState(t.resolution ?? '');
  const [rootCause, setRootCause] = useState(t.rootCause ?? '');
  const resolving = to === 'Resolved';
  const reopening = (t.status === 'Resolved' || t.status === 'Closed') && to !== 'Closed';
  const save = useMutation({
    mutationFn: () => api.post<TicketDetails>(`/tickets/${encodeURIComponent(t.ticketNo)}/status`, {
      status: to, remarks: remarks.trim() || null, resolution: resolving ? resolution.trim() : null, rootCause: resolving ? rootCause.trim() || null : null, rowVersion: t.rowVersion,
    }),
    onSuccess: onSaved,
  });
  const title = stepLabel(t.status, to);
  return (
    <Dialog title={`${title} · ${t.ticketNo}`} onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || (resolving && !resolution.trim()) || (reopening && !remarks.trim())} onClick={() => save.mutate()}>{title}</button></>}>
      <ErrorAlert error={save.error} />
      {resolving && (
        <>
          <label className="field"><span className="label">What fixed it<span className="req">*</span></span><textarea className="textarea" value={resolution} maxLength={4000} onChange={(e) => setResolution(e.target.value)} /></label>
          <label className="field"><span className="label">Root cause</span><textarea className="textarea" value={rootCause} maxLength={4000} placeholder="Why it happened, so it can be prevented" onChange={(e) => setRootCause(e.target.value)} /></label>
        </>
      )}
      {to === 'OnHold' && <p className="help">The SLA clock stops while the ticket is on hold.</p>}
      <label className="field"><span className="label">{reopening ? 'Why reopen' : 'Remarks'}{reopening && <span className="req">*</span>}</span><textarea className="textarea" value={remarks} maxLength={500} onChange={(e) => setRemarks(e.target.value)} /></label>
    </Dialog>
  );
}

function AssignDialog({ t, onClose, onSaved }: { t: TicketDetails; onClose: () => void; onSaved: (t: TicketDetails) => void }) {
  const [user, setUser] = useState(t.assignedUserName ?? '');
  const [remarks, setRemarks] = useState('');
  const save = useMutation({
    mutationFn: () => api.post<TicketDetails>(`/tickets/${encodeURIComponent(t.ticketNo)}/assign`, { assignedUserName: user.trim() || null, remarks: remarks.trim() || null, rowVersion: t.rowVersion }),
    onSuccess: onSaved,
  });
  return (
    <Dialog title={`Assign ${t.ticketNo}`} onClose={onClose} footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending} onClick={() => save.mutate()}>Save</button></>}>
      <ErrorAlert error={save.error} />
      <UserPicker label="Assignee (leave empty to unassign)" value={user} onChange={setUser} />
      <label className="field"><span className="label">Remarks</span><input className="input" value={remarks} maxLength={500} onChange={(e) => setRemarks(e.target.value)} /></label>
    </Dialog>
  );
}

function EditDialog({ t, onClose, onSaved }: { t: TicketDetails; onClose: () => void; onSaved: (t: TicketDetails) => void }) {
  const categories = useQuery({ queryKey: ['ticket-categories'], queryFn: () => api.get<TicketCategory[]>('/tickets/categories') });
  const [f, setF] = useState({ title: t.title, description: t.description ?? '', categoryCode: t.categoryCode, priority: t.priority, severity: t.severity, assetTag: t.assetTag ?? '' });
  const save = useMutation({
    mutationFn: () => api.put<TicketDetails>(`/tickets/${encodeURIComponent(t.ticketNo)}`, {
      title: f.title.trim(), description: f.description.trim() || null, categoryCode: f.categoryCode, priority: f.priority, severity: f.severity, assetTag: f.assetTag.trim() || null, rowVersion: t.rowVersion,
    }),
    onSuccess: onSaved,
  });
  return (
    <Dialog title={`Edit ${t.ticketNo}`} onClose={onClose} footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !f.title.trim()} onClick={() => save.mutate()}>Save</button></>}>
      <ErrorAlert error={save.error} />
      <label className="field"><span className="label">Summary<span className="req">*</span></span><input className="input" value={f.title} maxLength={200} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
      <label className="field"><span className="label">Details</span><textarea className="textarea" value={f.description} maxLength={4000} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      <div className="row2">
        <label className="field"><span className="label">Category</span>
          <select className="select" value={f.categoryCode} onChange={(e) => setF({ ...f, categoryCode: e.target.value })}>
            {categories.data?.map((c) => <option key={c.code} value={c.code}>{c.name}</option>)}
          </select></label>
        <label className="field"><span className="label">Asset tag</span><input className="input mono" value={f.assetTag} onChange={(e) => setF({ ...f, assetTag: e.target.value.toUpperCase() })} /></label>
      </div>
      <div className="row2">
        <label className="field"><span className="label">Priority</span><select className="select" value={f.priority} onChange={(e) => setF({ ...f, priority: e.target.value })}>{PRIORITIES.map((p) => <option key={p}>{p}</option>)}</select></label>
        <label className="field"><span className="label">Impact</span><select className="select" value={f.severity} onChange={(e) => setF({ ...f, severity: e.target.value })}>{SEVERITIES.map((s) => <option key={s.code} value={s.code}>{s.label}</option>)}</select></label>
      </div>
      {f.priority !== t.priority && <p className="help">Changing the priority recalculates the SLA targets from when the ticket was raised.</p>}
    </Dialog>
  );
}

function EscalateDialog({ t, onClose, onSaved }: { t: TicketDetails; onClose: () => void; onSaved: (t: TicketDetails) => void }) {
  const [remarks, setRemarks] = useState('');
  const save = useMutation({
    mutationFn: () => api.post<TicketDetails>(`/tickets/${encodeURIComponent(t.ticketNo)}/escalate`, { remarks: remarks.trim() || null }),
    onSuccess: onSaved,
  });
  return (
    <Dialog title={`Escalate ${t.ticketNo}`} onClose={onClose} footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !remarks.trim()} onClick={() => save.mutate()}>Escalate to level {t.escalationLevel + 1}</button></>}>
      <ErrorAlert error={save.error} />
      <p className="help">The category's escalation contact is recorded on the ticket.</p>
      <label className="field"><span className="label">Reason<span className="req">*</span></span><textarea className="textarea" value={remarks} maxLength={500} onChange={(e) => setRemarks(e.target.value)} /></label>
    </Dialog>
  );
}
