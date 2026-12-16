import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import { money } from '../../api/asset';
import {
  PriorityChip, StateChip, minutesText,
  type AssetMaintenanceSummary, type PlanListItem, type TicketListItem, type WorkOrderListItem,
} from '../../api/maintenance';
import { qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { ErrorAlert } from '../../components/ui';
import { RaiseTicketDialog, SlaCell } from '../tickets/TicketsPage';
import { PlanDialog, every } from './PlansPage';
import { NewWorkOrderDialog } from './WorkOrdersPage';

/** The asset's service picture: ticket and work order counts, downtime, cost, plans and recent items. */
export function AssetMaintenance({ tag, editable }: { tag: string; editable: boolean }) {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [dialog, setDialog] = useState<null | 'ticket' | 'workorder' | { plan: string | null }>(null);
  const enc = encodeURIComponent(tag);
  const canWo = can('Maintenance.WorkOrders.Read') || can('Maintenance.WorkOrders.Manage') || can('Maintenance.WorkOrders.Execute');
  const canTickets = can('Ticket.Tickets.Read') || can('Ticket.Tickets.Work') || can('Ticket.Tickets.Raise');
  const summary = useQuery({ queryKey: ['asset-maintenance', tag], queryFn: () => api.get<AssetMaintenanceSummary>(`/maintenance/assets/${enc}/summary`), enabled: canWo });
  const plans = useQuery({ queryKey: ['plans', { assetTag: tag }], queryFn: () => api.get<PagedList<PlanListItem>>(`/maintenance/plans${qs({ assetTag: tag, includeInactive: true, pageSize: 50 })}`), enabled: canWo });
  const orders = useQuery({ queryKey: ['work-orders', { assetTag: tag }], queryFn: () => api.get<PagedList<WorkOrderListItem>>(`/maintenance/work-orders${qs({ assetTag: tag, pageSize: 10 })}`), enabled: canWo });
  const tickets = useQuery({ queryKey: ['tickets', { assetTag: tag }], queryFn: () => api.get<PagedList<TicketListItem>>(`/tickets${qs({ assetTag: tag, pageSize: 10 })}`), enabled: canTickets });
  const s = summary.data;

  if (!canWo && !canTickets) return <div className="empty">You do not have access to maintenance or tickets.</div>;

  return (
    <div className="stack">
      <div className="toolbar" style={{ justifyContent: 'flex-end' }}>
        {editable && can('Ticket.Tickets.Raise') && <button type="button" className="btn" onClick={() => setDialog('ticket')}>Raise ticket</button>}
        {editable && can('Maintenance.WorkOrders.Manage') && <button type="button" className="btn" onClick={() => setDialog('workorder')}>New work order</button>}
        {editable && can('Maintenance.Plans.Manage') && <button type="button" className="btn primary" onClick={() => setDialog({ plan: null })}>Add maintenance plan</button>}
      </div>
      <ErrorAlert error={summary.error ?? plans.error ?? orders.error ?? tickets.error} />
      {s && (
        <div className="kpis">
          <div className="kpi"><div className="kpi-label">Tickets (open / resolved)</div><div className="kpi-value">{s.totalTickets}<span className="help"> · {s.openTickets} / {s.resolvedTickets}</span></div></div>
          <div className="kpi"><div className="kpi-label">Work orders (open / done)</div><div className="kpi-value">{s.totalWorkOrders}<span className="help"> · {s.openWorkOrders} / {s.completedWorkOrders}</span></div></div>
          <div className="kpi"><div className="kpi-label">Downtime</div><div className="kpi-value">{s.downtimeMinutes ? minutesText(s.downtimeMinutes) : '0'}</div></div>
          <div className="kpi"><div className="kpi-label">Maintenance cost</div><div className="kpi-value">{money(s.maintenanceCost)}</div></div>
          <div className="kpi"><div className="kpi-label">Last serviced</div><div className="kpi-value small">{s.lastMaintenanceAt ? new Date(s.lastMaintenanceAt.endsWith('Z') ? s.lastMaintenanceAt : s.lastMaintenanceAt + 'Z').toLocaleDateString() : '–'}</div></div>
          <div className="kpi"><div className="kpi-label">Next planned</div><div className="kpi-value small">{s.nextPlannedDate?.slice(0, 10) ?? '–'}</div></div>
        </div>
      )}

      {canWo && (
        <section className="panel">
          <h2 className="panel-title">Maintenance plans</h2>
          {plans.data?.items.length === 0 ? <p className="help">No preventive maintenance is planned for this asset.</p> : (
            <table className="t clickable">
              <thead><tr><th>Plan</th><th>Every</th><th>Next due</th><th>Technician</th><th>Status</th></tr></thead>
              <tbody>
                {plans.data?.items.map((p) => (
                  <tr key={p.code} tabIndex={0} onClick={() => setDialog({ plan: p.code })} onKeyDown={(e) => e.key === 'Enter' && setDialog({ plan: p.code })}>
                    <td><div>{p.name}</div><div className="num help">{p.code}</div></td>
                    <td>{every(p.frequency, p.intervalCount)}</td>
                    <td>{p.nextDueDate.slice(0, 10)}</td>
                    <td>{p.assignedUserDisplayName ?? <span className="help">Unassigned</span>}</td>
                    <td>{p.isActive ? 'Active' : <span className="help">Paused</span>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>
      )}

      <div className="stack">
        {canWo && (
          <section className="panel">
            <h2 className="panel-title">Recent work orders</h2>
            {orders.data?.items.length === 0 ? <p className="help">No work orders yet.</p> : (
              <table className="t clickable">
                <thead><tr><th>Work order</th><th>Status</th><th>Due</th><th>Cost</th></tr></thead>
                <tbody>
                  {orders.data?.items.map((w) => (
                    <tr key={w.workOrderNo} tabIndex={0} onClick={() => navigate(`/maintenance/work-orders/${encodeURIComponent(w.workOrderNo)}`)}>
                      <td><div className="num">{w.workOrderNo}</div><div>{w.title}</div><div className="help">{w.workType}</div></td>
                      <td><StateChip status={w.status} /></td>
                      <td className={w.isOverdue ? 'late' : undefined}>{w.dueDate.slice(0, 10)}</td>
                      <td>{money(w.totalCost)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>
        )}
        {canTickets && (
          <section className="panel">
            <h2 className="panel-title">Recent tickets</h2>
            {tickets.data?.items.length === 0 ? <p className="help">No tickets for this asset.</p> : (
              <table className="t clickable">
                <thead><tr><th>Ticket</th><th>Priority</th><th>Status</th><th>Resolve by</th></tr></thead>
                <tbody>
                  {tickets.data?.items.map((t) => (
                    <tr key={t.ticketNo} tabIndex={0} onClick={() => navigate(`/tickets/${encodeURIComponent(t.ticketNo)}`)}>
                      <td><div className="num">{t.ticketNo}</div><div>{t.title}</div></td>
                      <td><PriorityChip priority={t.priority} /></td>
                      <td><StateChip status={t.status} /></td>
                      <td><SlaCell t={t} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>
        )}
      </div>

      {dialog === 'ticket' && <RaiseTicketDialog assetTag={tag} onClose={() => setDialog(null)} onCreated={(t) => navigate(`/tickets/${encodeURIComponent(t.ticketNo)}`)} />}
      {dialog === 'workorder' && <NewWorkOrderDialog assetTag={tag} onClose={() => setDialog(null)} onCreated={(w) => navigate(`/maintenance/work-orders/${encodeURIComponent(w.workOrderNo)}`)} />}
      {dialog && typeof dialog === 'object' && <PlanDialog code={dialog.plan} assetTag={tag} onClose={() => setDialog(null)} />}
    </div>
  );
}
