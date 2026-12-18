import { useEffect, useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { api } from '../../api/client';
import {
  PRIORITIES, PriorityChip, SEVERITIES, StateChip, TICKET_STATUSES, dueText, label,
  type TicketCategory, type TicketDashboard, type TicketDetails, type TicketListItem,
} from '../../api/maintenance';
import { qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert, Pager, SearchBox, timeAgo, useDebounced } from '../../components/ui';
import { PrintLabelsDialog } from '../../labels/LazyPrint';
import { ticketRows } from '../../labels/rows';
import { BulkBar, BulkRunDialog, RowCheckbox, SelectAllCheckbox, selCell, useSelection } from '../../components/BulkSelect';
import { useT } from '../../i18n';

type View = 'mine' | 'unassigned' | 'breached' | 'open' | 'all';
const PAGE_SIZE = 25;

/** Shows the time left (or overdue) against an SLA target for open tickets. */
export function SlaCell({ t }: { t: TicketListItem }) {
  if (t.status === 'Resolved' || t.status === 'Closed') return <span className="help">Met{t.resolutionBreached ? ' late' : ''}</span>;
  if (t.status === 'OnHold') return <span className="help">Paused</span>;
  const d = dueText(t.resolutionDueAt);
  return (
    <div className="sla">
      <span className={d.late || t.resolutionBreached ? 'late' : undefined}>{d.text}</span>
      {t.escalationLevel > 0 && <span className="help">Escalated L{t.escalationLevel}</span>}
    </div>
  );
}

export function TicketsPage() {
  const [printing, setPrinting] = useState<TicketListItem[] | null>(null);
  const t = useT();
  const queryClient = useQueryClient();
  const selection = useSelection<TicketListItem>((r) => r.ticketNo);
  const [assigning, setAssigning] = useState(false);
  const [assignee, setAssignee] = useState('');
  const { can, user } = useAuth();
  const navigate = useNavigate();
  const isAgent = can('Ticket.Tickets.Work') || can('Ticket.Tickets.Read');
  const [view, setView] = useState<View>(isAgent ? (can('Ticket.Tickets.Work') ? 'mine' : 'open') : 'all');
  const [status, setStatus] = useState('');
  const [priority, setPriority] = useState('');
  const [category, setCategory] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [raising, setRaising] = useState(false);
  // The menu's "Raise a ticket" quick link opens this page with ?raise=1.
  const [params, setParams] = useSearchParams();
  useEffect(() => {
    if (params.get('raise') !== '1') return;
    setRaising(true);
    setParams({}, { replace: true });
  }, [params, setParams]);
  const term = useDebounced(search.trim());
  const board = useQuery({ queryKey: ['ticket-dashboard'], queryFn: () => api.get<TicketDashboard>('/tickets/dashboard'), enabled: isAgent });
  const categories = useQuery({ queryKey: ['ticket-categories'], queryFn: () => api.get<TicketCategory[]>('/tickets/categories') });
  const filters = {
    search: term,
    status: view === 'all' ? status : view === 'breached' || view === 'unassigned' || view === 'open' || view === 'mine' ? 'Open' : '',
    priority,
    categoryCode: category,
    assignedToMe: view === 'mine',
    unassigned: view === 'unassigned',
    breached: view === 'breached',
  };
  const list = useQuery({
    queryKey: ['tickets', filters, page],
    queryFn: () => api.get<PagedList<TicketListItem>>(`/tickets${qs({ ...filters, page, pageSize: PAGE_SIZE })}`),
    placeholderData: keepPreviousData,
  });
  const totals = board.data?.totals;
  const open = (no: string) => navigate(`/tickets/${encodeURIComponent(no)}`);
  const go = (v: View) => { setView(v); setPage(1); };
  const views: { id: View; label: string }[] = isAgent
    ? [
        ...(can('Ticket.Tickets.Work') ? [{ id: 'mine' as View, label: 'Assigned to me' }] : []),
        { id: 'unassigned', label: 'Unassigned' },
        { id: 'breached', label: 'SLA breached' },
        { id: 'open', label: 'All open' },
        { id: 'all', label: 'All' },
      ]
    : [{ id: 'all', label: 'My tickets' }];

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Tickets</p>
          <h1 className="page-title">{isAgent ? 'Service desk' : 'My tickets'}</h1>
          <p className="sub">Report a fault or request, follow it through to resolution, and see every update in one place.</p>
        </div>
        <div className="actions">
          {can('Ticket.Settings.Manage') && <Link className="btn" to="/tickets/settings">Desk settings</Link>}
          <button type="button" className="btn" disabled={!list.data?.items.length} onClick={() => setPrinting(list.data?.items ?? [])} title="Print barcode labels for the tickets on this page">Print labels</button>
          {can('Ticket.Tickets.Raise') && <button type="button" className="btn primary" onClick={() => setRaising(true)}>Raise ticket</button>}
        </div>
      </div>

      {totals && (
        <div className="kpis">
          <button type="button" className="kpi" onClick={() => go('open')}><div className="kpi-label">Open</div><div className="kpi-value">{totals.openCount}</div></button>
          <button type="button" className="kpi" onClick={() => go('unassigned')}><div className="kpi-label">Unassigned</div><div className="kpi-value">{totals.unassignedCount}</div></button>
          <button type="button" className={totals.breachedCount ? 'kpi alert-kpi' : 'kpi'} onClick={() => go('breached')}><div className="kpi-label">SLA breached</div><div className="kpi-value">{totals.breachedCount}</div></button>
          <div className="kpi"><div className="kpi-label">Open critical / high</div><div className="kpi-value">{totals.openCritical} / {totals.openHigh}</div></div>
          <div className="kpi"><div className="kpi-label">Resolved (30 days)</div><div className="kpi-value">{totals.resolved30Days}</div></div>
          <div className="kpi"><div className="kpi-label">Within SLA (30 days)</div><div className="kpi-value">{totals.slaCompliancePercent != null ? `${totals.slaCompliancePercent}%` : '–'}</div></div>
          <div className="kpi"><div className="kpi-label">Average resolution</div><div className="kpi-value">{totals.avgResolutionHours != null ? `${totals.avgResolutionHours} h` : '–'}</div></div>
        </div>
      )}

      {views.length > 1 && <Tabs tabs={views} value={view} onChange={go} label="Ticket views" />}
      <div className="toolbar">
        <SearchBox busy={list.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search number, title or asset tag" label="Search tickets" />
        {view === 'all' && (
          <select className="select" aria-label="Status" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} style={{ width: 150 }}>
            <option value="">All statuses</option>
            <option value="Open">Any open</option>
            {TICKET_STATUSES.map((s) => <option key={s} value={s}>{label(s)}</option>)}
          </select>
        )}
        <select className="select" aria-label="Priority" value={priority} onChange={(e) => { setPriority(e.target.value); setPage(1); }} style={{ width: 140 }}>
          <option value="">All priorities</option>
          {PRIORITIES.map((p) => <option key={p}>{p}</option>)}
        </select>
        <select className="select" aria-label="Category" value={category} onChange={(e) => { setCategory(e.target.value); setPage(1); }} style={{ width: 180 }}>
          <option value="">All categories</option>
          {categories.data?.map((c) => <option key={c.code} value={c.code}>{c.name}</option>)}
        </select>
      </div>
      <ErrorAlert error={list.error ?? board.error} />
      <BulkBar selection={selection} noun={t('bulk.ticket.noun', 'tickets')} actions={[
        { id: 'assign', label: t('bulk.ticket.assign', 'Assign'), primary: true, hidden: !can('Ticket.Tickets.Work'), onClick: () => setAssigning(true) },
        { id: 'labels', label: t('bulk.labels', 'Generate labels'), onClick: () => setPrinting(selection.items) },
      ]} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th className="sel-col"><SelectAllCheckbox selection={selection} items={list.data?.items ?? []} /></th><th>Ticket</th><th>Category</th><th>Priority</th><th>Status</th><th>Asset</th><th>Assignee</th><th>Resolve by</th><th>Updated</th></tr></thead>
          <tbody>
            {list.data?.items.map((r) => (
              <tr key={r.ticketNo} tabIndex={0} className={selection.has(r) ? 'selected' : undefined} onClick={() => open(r.ticketNo)} onKeyDown={(e) => e.key === 'Enter' && open(r.ticketNo)}>
                <td {...selCell}><RowCheckbox selection={selection} item={r} /></td>
                <td><div className="num">{r.ticketNo}</div><div>{r.title}</div>{r.reportedByName && <div className="help">by {r.reportedByName}</div>}</td>
                <td>{r.categoryName}</td>
                <td><PriorityChip priority={r.priority} /><div className="help">{r.severity}</div></td>
                <td><StateChip status={r.status} /></td>
                <td>{r.assetTag ? <><div className="num">{r.assetTag}</div><div className="help">{r.assetName}</div></> : <span className="help">–</span>}</td>
                <td>{r.assignedUserDisplayName ?? <span className="help">Unassigned</span>}</td>
                <td><SlaCell t={r} /></td>
                <td className="help">{timeAgo(r.modifiedAt ?? r.createdAt)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.items.length === 0 && <div className="empty">{view === 'mine' ? 'Nothing assigned to you.' : view === 'breached' ? 'No open ticket has missed its SLA.' : 'No tickets here.'}</div>}
      </div>
      {list.data && <Pager busy={list.isFetching} page={page} pageSize={PAGE_SIZE} total={list.data.total} onPage={setPage} />}
      {raising && <RaiseTicketDialog onClose={() => setRaising(false)} onCreated={(r) => open(r.ticketNo)} />}
      {printing && <PrintLabelsDialog source="Ticket" rows={ticketRows(printing, user?.tenantName ?? '')} onClose={() => setPrinting(null)} />}
      {assigning && (
        <BulkRunDialog title={t('bulk.ticket.assignTitle', 'Assign {{count}} tickets', { count: selection.count })} verb={(n) => t('bulk.ticket.assignN', 'Assign {{count}}', { count: n })}
          items={selection.items} keyOf={(r) => r.ticketNo} label={(r) => <><span className="num">{r.ticketNo}</span> {r.title}</>}
          skipReason={(r) => (r.status === 'Resolved' || r.status === 'Closed' ? t('bulk.ticket.closed', 'Resolved or closed tickets are not reassigned.') : null)}
          canRun={!!assignee.trim()} run={(r) => api.post(`/tickets/${encodeURIComponent(r.ticketNo)}/assign`, { assignedUserName: assignee.trim(), remarks: null, rowVersion: null })}
          onClose={() => setAssigning(false)} onDone={async (done) => { setAssigning(false); setAssignee(''); selection.remove(done); await queryClient.invalidateQueries({ queryKey: ['tickets'] }); await queryClient.invalidateQueries({ queryKey: ['ticket-dashboard'] }); }}>
          <UserPicker label={t('bulk.ticket.assignTo', 'Assign to')} required value={assignee} onChange={setAssignee} />
        </BulkRunDialog>
      )}
    </>
  );
}

/** Raise a ticket; when opened from an asset page the asset is filled in. */
export function RaiseTicketDialog({ assetTag = '', onClose, onCreated }: { assetTag?: string; onClose: () => void; onCreated: (t: TicketDetails) => void }) {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const categories = useQuery({ queryKey: ['ticket-categories'], queryFn: () => api.get<TicketCategory[]>('/tickets/categories') });
  const [f, setF] = useState({ title: '', description: '', categoryCode: '', priority: '', severity: 'S3', assetTag, assignedUserName: '' });
  const cat = categories.data?.find((c) => c.code === f.categoryCode);
  const create = useMutation({
    mutationFn: () => api.post<TicketDetails>('/tickets', {
      title: f.title.trim(),
      description: f.description.trim() || null,
      categoryCode: f.categoryCode,
      priority: f.priority || null,
      severity: f.severity,
      assetTag: f.assetTag.trim() || null,
      assignedUserName: f.assignedUserName.trim() || null,
    }),
    onSuccess: async (t) => { await queryClient.invalidateQueries({ queryKey: ['tickets'] }); await queryClient.invalidateQueries({ queryKey: ['ticket-dashboard'] }); onCreated(t); },
  });
  return (
    <Dialog title="Raise a ticket" onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={create.isPending || !f.title.trim() || !f.categoryCode} onClick={() => create.mutate()}>Raise ticket</button></>}>
      <ErrorAlert error={create.error ?? categories.error} />
      <label className="field"><span className="label">Summary<span className="req">*</span></span><input className="input" value={f.title} maxLength={200} placeholder="For example: Laptop will not power on" onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
      <label className="field"><span className="label">Details</span><textarea className="textarea" value={f.description} maxLength={4000} placeholder="What happened, when, and what you have tried" onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      <div className="row2">
        <label className="field">
          <span className="label">Category<span className="req">*</span></span>
          <select className="select" value={f.categoryCode} onChange={(e) => setF({ ...f, categoryCode: e.target.value })}>
            <option value="">Choose…</option>
            {categories.data?.filter((c) => c.isActive).map((c) => <option key={c.code} value={c.code}>{c.name}</option>)}
          </select>
          {categories.data?.length === 0 && <span className="help">No categories yet. An administrator adds them in desk settings.</span>}
        </label>
        <label className="field"><span className="label">Asset tag</span><input className="input mono" value={f.assetTag} placeholder="Optional" onChange={(e) => setF({ ...f, assetTag: e.target.value.toUpperCase() })} /></label>
      </div>
      <div className="row2">
        <label className="field">
          <span className="label">Priority</span>
          <select className="select" value={f.priority} onChange={(e) => setF({ ...f, priority: e.target.value })}>
            <option value="">{cat ? `Category default (${cat.defaultPriority})` : 'Category default'}</option>
            {PRIORITIES.map((p) => <option key={p}>{p}</option>)}
          </select>
        </label>
        <label className="field">
          <span className="label">Impact</span>
          <select className="select" value={f.severity} onChange={(e) => setF({ ...f, severity: e.target.value })}>{SEVERITIES.map((s) => <option key={s.code} value={s.code}>{s.label}</option>)}</select>
        </label>
      </div>
      {can('Ticket.Tickets.Work') && <UserPicker label="Assign to (optional)" value={f.assignedUserName} onChange={(v) => setF({ ...f, assignedUserName: v })} />}
    </Dialog>
  );
}
