import { useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router';
import { api } from '../api/client';
import { count, money, monthLabel, type Overview } from '../api/reporting';
import { useAuth } from '../auth/AuthContext';
import { BarList, ChartCard, ColumnChart, LineChart } from '../components/charts';
import { ErrorAlert } from '../components/ui';

const STATUS_LABELS: Record<string, string> = { InStore: 'In store', InRepair: 'In repair' };
const statusLabel = (s: string) => STATUS_LABELS[s] ?? s;

/** Home overview: the numbers a manager checks first, and 12 months of trends. Each tile links to its list. */
export function DashboardPage() {
  const { can, user } = useAuth();
  const navigate = useNavigate();
  const q = useQuery({ queryKey: ['reports-overview'], queryFn: () => api.get<Overview>('/reports/overview') });
  const o = q.data;
  const t = o?.totals;
  const months = o?.months ?? [];
  const labels = months.map((m) => monthLabel(m.month));
  const assets = can('Asset.Assets.Read');

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Overview</p>
          <h1 className="page-title">Dashboard</h1>
          <p className="sub">{user?.displayName ? `Welcome back, ${user.displayName}. ` : ''}Assets, maintenance, service desk and audits at a glance.</p>
        </div>
        <div className="actions"><Link to="/reports" className="btn">All reports</Link></div>
      </div>

      {q.error && <ErrorAlert error={q.error} />}
      {q.isLoading && <p className="help">Loading…</p>}

      {t && o && (
        <div className="stack">
          <div className="kpis">
            <Tile label="Assets" value={count(t.totalAssets)} note={`${count(t.newAssets30)} added in 30 days`} to={assets ? '/assets' : undefined} />
            <Tile label="Purchase value" value={money(t.assetValue)} small />
            <Tile label="Allocated" value={count(t.allocated)} note={`${count(t.inStore)} in store`} to={assets ? '/assets?status=Allocated' : undefined} />
            <Tile label="Warranty ends in 30 days" value={count(t.warrantyExpiring30)} to="/reports?report=warranty-expiry" />
            <Tile label="Open work orders" value={count(t.openWorkOrders)} alert={t.overdueWorkOrders > 0} note={t.overdueWorkOrders ? `${count(t.overdueWorkOrders)} overdue` : 'None overdue'} to="/maintenance/work-orders" />
            <Tile label="Maintenance cost this month" value={money(t.maintenanceCostThisMonth)} small />
            <Tile label="Open tickets" value={count(t.openTickets)} alert={t.breachedTickets > 0} note={t.breachedTickets ? `${count(t.breachedTickets)} past SLA` : 'All within SLA'} to="/tickets" />
            <Tile label="Audit accuracy (12 months)" value={t.auditAccuracyPercent != null ? `${t.auditAccuracyPercent}%` : '–'} note={`${count(t.activeAudits)} audit${t.activeAudits === 1 ? "" : "s"} running`} to="/audits" />
          </div>

          <div className="chart-grid">
            <ChartCard title="Assets by status" table={{ head: ['Status', 'Assets'], rows: o.byStatus.map((s) => [statusLabel(s.status), s.assets]) }}>
              <BarList items={o.byStatus.map((s) => ({ key: s.status, label: statusLabel(s.status), value: s.assets }))} format={count}
                onPick={assets ? (s) => navigate(`/assets?status=${encodeURIComponent(s)}`) : undefined} />
            </ChartCard>
            <ChartCard title="Top categories" sub="By number of assets" table={{ head: ['Category', 'Assets', 'Purchase value'], rows: o.byCategory.map((c) => [c.category, c.assets, money(c.value)]) }}>
              <BarList items={o.byCategory.map((c) => ({ label: c.category, value: c.assets }))} format={count} />
            </ChartCard>
            <ChartCard title="Tickets raised and resolved" sub="Last 12 months"
              table={{ head: ['Month', 'Raised', 'Resolved'], rows: months.map((m, i) => [labels[i]!, m.ticketsRaised, m.ticketsResolved]) }}>
              <LineChart label="Tickets raised and resolved per month" labels={labels}
                series={[{ name: 'Raised', values: months.map((m) => m.ticketsRaised) }, { name: 'Resolved', values: months.map((m) => m.ticketsResolved) }]} />
            </ChartCard>
            <ChartCard title="Maintenance cost" sub="Completed work orders, last 12 months"
              table={{ head: ['Month', 'Cost'], rows: months.map((m, i) => [labels[i]!, money(m.maintenanceCost)]) }}>
              <ColumnChart label="Maintenance cost per month" labels={labels} values={months.map((m) => m.maintenanceCost)} format={money} />
            </ChartCard>
            <ChartCard title="Assets added" sub="Last 12 months" table={{ head: ['Month', 'Assets'], rows: months.map((m, i) => [labels[i]!, m.assetsAdded]) }}>
              <ColumnChart label="Assets added per month" labels={labels} values={months.map((m) => m.assetsAdded)} format={count} />
            </ChartCard>
          </div>
        </div>
      )}
    </>
  );
}

function Tile({ label, value, note, to, alert, small }: { label: string; value: string; note?: string; to?: string; alert?: boolean; small?: boolean }) {
  const body = (
    <>
      <div className="kpi-label">{label}</div>
      <div className={small ? 'kpi-value small' : 'kpi-value'}>{value}</div>
      {note && <div className={alert ? 'kpi-note alert' : 'kpi-note'}>{note}</div>}
    </>
  );
  return to ? <Link to={to} className="kpi kpi-link">{body}</Link> : <div className="kpi">{body}</div>;
}
