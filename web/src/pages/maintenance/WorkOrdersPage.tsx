import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import { money } from '../../api/asset';
import { PRIORITIES, PriorityChip, StateChip, WO_STATUSES, label, type MaintenanceDashboard, type WorkOrderDetails, type WorkOrderListItem } from '../../api/maintenance';
import { qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';
import { BulkBar, BulkRunDialog, RowCheckbox, SelectAllCheckbox, selCell, useSelection } from '../../components/BulkSelect';
import { useT } from '../../i18n';

type View = 'mine' | 'active' | 'overdue' | 'all';
const PAGE_SIZE = 25;

export function WorkOrdersPage() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [view, setView] = useState<View>(can('Maintenance.WorkOrders.Execute') && !can('Maintenance.WorkOrders.Manage') ? 'mine' : 'active');
  const [status, setStatus] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const t = useT();
  const queryClient = useQueryClient();
  const selection = useSelection<WorkOrderListItem>((w) => w.workOrderNo);
  const [bulk, setBulk] = useState<'assign' | 'cancel' | null>(null);
  const [technician, setTechnician] = useState('');
  const finished = (w: WorkOrderListItem) => (w.status === 'Completed' || w.status === 'Cancelled' ? t('bulk.wo.finished', 'Already completed or cancelled.') : null);
  const bulkDone = async (done: string[]) => { setBulk(null); setTechnician(''); selection.remove(done); await queryClient.invalidateQueries({ queryKey: ['work-orders'] }); await queryClient.invalidateQueries({ queryKey: ['maintenance-dashboard'] }); };
  const term = useDebounced(search.trim());
  const board = useQuery({ queryKey: ['maintenance-dashboard'], queryFn: () => api.get<MaintenanceDashboard>('/maintenance/dashboard') });
  const filters = {
    search: term,
    status: view === 'all' ? status : 'Active',
    assignedToMe: view === 'mine',
    overdue: view === 'overdue',
  };
  const list = useQuery({
    queryKey: ['work-orders', filters, page],
    queryFn: () => api.get<PagedList<WorkOrderListItem>>(`/maintenance/work-orders${qs({ ...filters, page, pageSize: PAGE_SIZE })}`),
    placeholderData: keepPreviousData,
  });
  const totals = board.data?.totals;
  const open = (no: string) => navigate(`/maintenance/work-orders/${encodeURIComponent(no)}`);

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Maintenance</p>
          <h1 className="page-title">Work orders</h1>
          <p className="sub">Preventive work orders appear automatically from maintenance plans; corrective ones are raised here or from a ticket.</p>
        </div>
        {can('Maintenance.WorkOrders.Manage') && <div className="actions"><button type="button" className="btn primary" onClick={() => setCreating(true)}>New work order</button></div>}
      </div>

      {totals && (
        <div className="kpis">
          <button type="button" className="kpi" onClick={() => { setView('active'); setPage(1); }}><div className="kpi-label">Open and in progress</div><div className="kpi-value">{totals.openCount + totals.inProgressCount + totals.onHoldCount}</div></button>
          <button type="button" className={totals.overdueCount ? 'kpi alert-kpi' : 'kpi'} onClick={() => { setView('overdue'); setPage(1); }}><div className="kpi-label">Overdue</div><div className="kpi-value">{totals.overdueCount}</div></button>
          <div className="kpi"><div className="kpi-label">Due in 7 days</div><div className="kpi-value">{totals.dueSoonCount}</div></div>
          <div className="kpi"><div className="kpi-label">Completed this month</div><div className="kpi-value">{totals.completedThisMonth}</div></div>
          <div className="kpi"><div className="kpi-label">Cost this month</div><div className="kpi-value">{money(totals.costThisMonth)}</div></div>
          <div className="kpi"><div className="kpi-label">On-time preventive (90 days)</div><div className="kpi-value">{totals.preventiveCompliancePercent != null ? `${totals.preventiveCompliancePercent}%` : '–'}</div></div>
        </div>
      )}

      <Tabs tabs={[{ id: 'mine', label: 'My work' }, { id: 'active', label: 'Active' }, { id: 'overdue', label: 'Overdue' }, { id: 'all', label: 'All' }]} value={view} onChange={(v) => { setView(v); setPage(1); }} label="Work order views" />
      <div className="toolbar">
        <SearchBox busy={list.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search number, title or asset tag" label="Search work orders" />
        {view === 'all' && (
          <select className="select" aria-label="Status" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} style={{ width: 160 }}>
            <option value="">All statuses</option>
            {WO_STATUSES.map((s) => <option key={s} value={s}>{label(s)}</option>)}
          </select>
        )}
      </div>
      <ErrorAlert error={list.error ?? board.error} />
      <BulkBar selection={selection} noun={t('bulk.wo.noun', 'work orders')} actions={[
        { id: 'assign', label: t('bulk.wo.assign', 'Assign technician'), primary: true, hidden: !can('Maintenance.WorkOrders.Manage'), onClick: () => setBulk('assign') },
        { id: 'cancel', label: t('bulk.wo.cancel', 'Cancel work orders'), danger: true, hidden: !can('Maintenance.WorkOrders.Manage'), onClick: () => setBulk('cancel') },
      ]} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th className="sel-col"><SelectAllCheckbox selection={selection} items={list.data?.items ?? []} /></th><th>Work order</th><th>Asset</th><th>Type</th><th>Priority</th><th>Status</th><th>Due</th><th>Technician</th></tr></thead>
          <tbody>
            {list.data?.items.map((w) => (
              <tr key={w.workOrderNo} tabIndex={0} className={selection.has(w) ? 'selected' : undefined} onClick={() => open(w.workOrderNo)} onKeyDown={(e) => e.key === 'Enter' && open(w.workOrderNo)}>
                <td {...selCell}><RowCheckbox selection={selection} item={w} /></td>
                <td><div className="num">{w.workOrderNo}</div><div>{w.title}</div></td>
                <td><div className="num">{w.assetTag}</div><div className="help">{w.assetName}</div></td>
                <td>{w.workType}{w.planCode && <div className="help">Plan {w.planCode}</div>}{w.ticketNo && <div className="help">Ticket {w.ticketNo}</div>}</td>
                <td><PriorityChip priority={w.priority} /></td>
                <td><StateChip status={w.status} /></td>
                <td className={w.isOverdue ? 'late' : undefined}>{w.dueDate.slice(0, 10)}{w.isOverdue && <div className="help">Overdue</div>}</td>
                <td>{w.assignedUserDisplayName ?? <span className="help">Unassigned</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.items.length === 0 && <div className="empty">{view === 'mine' ? 'Nothing assigned to you right now.' : view === 'overdue' ? 'Nothing is overdue.' : 'No work orders here.'}</div>}
      </div>
      {list.data && <Pager busy={list.isFetching} page={page} pageSize={PAGE_SIZE} total={list.data.total} onPage={setPage} />}
      {bulk && (
        <BulkRunDialog title={bulk === 'assign' ? t('bulk.wo.assignTitle', 'Assign {{count}} work orders', { count: selection.count }) : t('bulk.wo.cancelTitle', 'Cancel {{count}} work orders', { count: selection.count })}
          verb={(n) => (bulk === 'assign' ? t('bulk.wo.assignN', 'Assign {{count}}', { count: n }) : t('bulk.wo.cancelN', 'Cancel {{count}}', { count: n }))} danger={bulk === 'cancel'}
          items={selection.items} keyOf={(w) => w.workOrderNo} label={(w) => <><span className="num">{w.workOrderNo}</span> {w.title}</>} skipReason={finished}
          canRun={bulk === 'cancel' || !!technician.trim()}
          run={(w) => api.post(`/maintenance/work-orders/${encodeURIComponent(w.workOrderNo)}/${bulk}`, { assignedUserName: bulk === 'assign' ? technician.trim() : null, rowVersion: null })}
          onClose={() => setBulk(null)} onDone={bulkDone}>
          {bulk === 'assign' ? <UserPicker label={t('bulk.wo.technician', 'Technician')} required value={technician} onChange={setTechnician} /> : <p className="help">{t('bulk.wo.cancelHelp', 'Cancelled work orders cannot be reopened.')}</p>}
        </BulkRunDialog>
      )}
      {creating && <NewWorkOrderDialog onClose={() => setCreating(false)} onCreated={(w) => open(w.workOrderNo)} />}
    </>
  );
}

/** Corrective work order for an asset, optionally from a ticket. */
export function NewWorkOrderDialog({ assetTag = '', ticketNo, defaultTitle = '', onClose, onCreated }: { assetTag?: string; ticketNo?: string; defaultTitle?: string; onClose: () => void; onCreated: (w: WorkOrderDetails) => void }) {
  const queryClient = useQueryClient();
  const [f, setF] = useState({ assetTag, title: defaultTitle, description: '', priority: 'Medium', dueDate: new Date().toISOString().slice(0, 10), assignedUserName: '' });
  const create = useMutation({
    mutationFn: () => api.post<WorkOrderDetails>(ticketNo ? `/tickets/${encodeURIComponent(ticketNo)}/work-order` : '/maintenance/work-orders', {
      assetTag: f.assetTag.trim() || null,
      title: f.title.trim(),
      description: f.description.trim() || null,
      priority: f.priority,
      dueDate: f.dueDate || null,
      assignedUserName: f.assignedUserName.trim() || null,
    }),
    onSuccess: async (w) => { await queryClient.invalidateQueries({ queryKey: ['work-orders'] }); onCreated(w); },
  });
  return (
    <Dialog title={ticketNo ? `Work order for ${ticketNo}` : 'New work order'} onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={create.isPending || !f.title.trim() || (!ticketNo && !f.assetTag.trim())} onClick={() => create.mutate()}>Create</button></>}>
      <ErrorAlert error={create.error} />
      <div className="row2">
        <label className="field"><span className="label">Asset tag{!ticketNo && <span className="req">*</span>}</span><input className="input mono" value={f.assetTag} placeholder={ticketNo ? "The ticket's asset" : ''} onChange={(e) => setF({ ...f, assetTag: e.target.value.toUpperCase() })} /></label>
        <label className="field">
          <span className="label">Priority</span>
          <select className="select" value={f.priority} onChange={(e) => setF({ ...f, priority: e.target.value })}>{PRIORITIES.map((p) => <option key={p}>{p}</option>)}</select>
        </label>
      </div>
      <label className="field"><span className="label">Title<span className="req">*</span></span><input className="input" value={f.title} maxLength={200} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
      <label className="field"><span className="label">What needs doing</span><textarea className="textarea" value={f.description} maxLength={2000} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      <div className="row2">
        <label className="field"><span className="label">Due</span><input className="input" type="date" value={f.dueDate} onChange={(e) => setF({ ...f, dueDate: e.target.value })} /></label>
        <UserPicker label="Technician" value={f.assignedUserName} onChange={(v) => setF({ ...f, assignedUserName: v })} />
      </div>
    </Dialog>
  );
}
