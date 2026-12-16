import { useState, type ReactNode } from 'react';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { api, download } from '../../api/client';
import { localTime, qs, type ApiLogRow, type AuditRow, type DbLogRow, type LogPage, type RequestTrace, type RetentionStatus, type SecurityEventRow } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { AuditChanges } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert, useDebounced } from '../../components/ui';

type LogTab = 'audit' | 'api' | 'database' | 'security' | 'retention';
type Range = '1h' | '24h' | '7d' | '30d' | '90d' | 'custom';

const RANGE_HOURS: Record<Exclude<Range, 'custom'>, number> = { '1h': 1, '24h': 24, '7d': 168, '30d': 720, '90d': 2160 };
const EVENT_TYPES = ['LoginSucceeded', 'LoginFailed', 'LockedOut', 'Logout', 'TokenReuseDetected', 'PasswordChanged', 'PasswordReset', 'AccountUnlocked', 'RolesChanged', 'RoleSaved', 'RoleDeleted', 'SessionRevoked', 'LogsExported', 'PermissionDenied'];

/** Turns the range picker into from/to (UTC ISO). */
function periodOf(range: Range, from: string, to: string): { from?: string; to?: string } {
  if (range === 'custom') return { from: from ? new Date(from).toISOString() : undefined, to: to ? new Date(to).toISOString() : undefined };
  const now = Date.now();
  return { from: new Date(now - RANGE_HOURS[range] * 3_600_000).toISOString(), to: new Date(now + 60_000).toISOString() };
}

export function LogsPage() {
  const { can } = useAuth();
  const tabs: { id: LogTab; label: string }[] = [];
  if (can('Platform.Audit.Read')) tabs.push({ id: 'audit', label: 'Who changed what' });
  if (can('Platform.Logs.Read')) tabs.push({ id: 'api', label: 'API calls' }, { id: 'database', label: 'Database calls' }, { id: 'security', label: 'Security events' }, { id: 'retention', label: 'Retention' });
  const [tab, setTab] = useState<LogTab>(tabs[0]?.id ?? 'audit');
  const [range, setRange] = useState<Range>('24h');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [trace, setTrace] = useState<string | null>(null);
  const [traceInput, setTraceInput] = useState('');

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration</p>
          <h1 className="page-title">Logs and audit</h1>
          <p className="sub">Newest first. Every action has a reference (correlation ID): open it to see the API call, the stored procedures it ran and what changed.</p>
        </div>
        {can('Platform.Logs.Read') && (
          <form className="actions" onSubmit={(e) => { e.preventDefault(); if (traceInput.trim()) setTrace(traceInput.trim()); }}>
            <input className="input mono" style={{ width: 300 }} placeholder="Paste a reference to trace it" value={traceInput} onChange={(e) => setTraceInput(e.target.value)} aria-label="Reference" />
            <button type="submit" className="btn">Trace</button>
          </form>
        )}
      </div>
      <Tabs tabs={tabs} value={tab} onChange={setTab} label="Log type" />
      {tab !== 'retention' && (
        <div className="filters">
          <label className="field inline">
            <span className="label">Period</span>
            <select className="select" value={range} onChange={(e) => setRange(e.target.value as Range)}>
              <option value="1h">Last hour</option><option value="24h">Last 24 hours</option><option value="7d">Last 7 days</option>
              <option value="30d">Last 30 days</option><option value="90d">Last 90 days</option><option value="custom">Choose dates</option>
            </select>
          </label>
          {range === 'custom' && (
            <>
              <label className="field inline"><span className="label">From</span><input className="input" type="datetime-local" value={from} onChange={(e) => setFrom(e.target.value)} /></label>
              <label className="field inline"><span className="label">To</span><input className="input" type="datetime-local" value={to} onChange={(e) => setTo(e.target.value)} /></label>
            </>
          )}
        </div>
      )}
      {tab === 'audit' && <AuditTab range={range} from={from} to={to} onTrace={setTrace} />}
      {tab === 'api' && <ApiTab range={range} from={from} to={to} onTrace={setTrace} />}
      {tab === 'database' && <DbTab range={range} from={from} to={to} onTrace={setTrace} />}
      {tab === 'security' && <SecurityTab range={range} from={from} to={to} onTrace={setTrace} />}
      {tab === 'retention' && <RetentionTab />}
      {trace && <TraceDialog correlationId={trace} onClose={() => setTrace(null)} />}
    </>
  );
}

interface TabProps { range: Range; from: string; to: string; onTrace: (id: string) => void }

/** Shared list logic: filters + period → pages loaded with "Show more". */
function useLogList<T>(kind: string, path: string, filters: Record<string, string | number | boolean | undefined>, props: TabProps) {
  const w = periodOf(props.range, props.from, props.to);
  // The period is part of the key only by name, so "last 24 hours" does not refetch every render.
  return useInfiniteQuery({
    queryKey: ['logs', kind, filters, props.range, props.from, props.to],
    queryFn: ({ pageParam }) => api.get<LogPage<T>>(`${path}${qs({ ...filters, ...w, before: pageParam, pageSize: 100 })}`),
    initialPageParam: null as number | null,
    getNextPageParam: (last) => last.nextCursor,
  });
}

function ListFrame<T>({ list, head, row, exportPath, exportName, filters, props }: {
  list: ReturnType<typeof useLogList<T>>;
  head: ReactNode;
  row: (r: T) => ReactNode;
  exportPath: string;
  exportName: string;
  filters: Record<string, string | number | boolean | undefined>;
  props: TabProps;
}) {
  const { can } = useAuth();
  const [exportError, setExportError] = useState<unknown>(null);
  const [exporting, setExporting] = useState(false);
  const rows = list.data?.pages.flatMap((p) => p.items) ?? [];
  async function runExport() {
    setExporting(true);
    setExportError(null);
    try {
      await download(`${exportPath}${qs({ ...filters, ...periodOf(props.range, props.from, props.to) })}`, exportName);
    } catch (e) {
      setExportError(e);
    } finally {
      setExporting(false);
    }
  }
  return (
    <>
      <ErrorAlert error={list.error ?? exportError} />
      <div className="table-wrap">
        <table className="t compact">
          <thead>{head}</thead>
          <tbody>{rows.map(row)}</tbody>
        </table>
        {list.isLoading && <div className="empty">Loading…</div>}
        {!list.isLoading && rows.length === 0 && <div className="empty">Nothing recorded in this period.</div>}
        <div className="pager">
          <span>{rows.length.toLocaleString()} shown{list.hasNextPage ? ', more available' : ''}</span>
          <div className="actions">
            {can('Platform.Logs.Export') && <button type="button" className="btn small" disabled={exporting} onClick={() => void runExport()}>{exporting ? 'Preparing…' : 'Download CSV'}</button>}
            {list.hasNextPage && <button type="button" className="btn small" disabled={list.isFetchingNextPage} onClick={() => void list.fetchNextPage()}>{list.isFetchingNextPage ? 'Loading…' : 'Show more'}</button>}
          </div>
        </div>
      </div>
    </>
  );
}

function TraceLink({ id, onTrace }: { id?: string | null; onTrace: (id: string) => void }) {
  return id ? <button type="button" className="row-link num" title="See everything this action did" onClick={() => onTrace(id)}>{id.slice(0, 8)}…</button> : null;
}

function AuditTab(props: TabProps) {
  const [user, setUser] = useState('');
  const [entityType, setEntityType] = useState('');
  const [entityId, setEntityId] = useState('');
  const [action, setAction] = useState('');
  const filters = { user: useDebounced(user.trim()), entityType: useDebounced(entityType.trim()), entityId: useDebounced(entityId.trim()), action };
  const list = useLogList<AuditRow>('audit', '/platform/audit', filters, props);
  return (
    <>
      <div className="filters">
        <input className="input" style={{ width: 160 }} placeholder="User name" value={user} onChange={(e) => setUser(e.target.value)} aria-label="User name" />
        <input className="input" style={{ width: 160 }} placeholder="Record type (e.g. Location)" value={entityType} onChange={(e) => setEntityType(e.target.value)} aria-label="Record type" />
        <input className="input" style={{ width: 160 }} placeholder="Record code or id" value={entityId} onChange={(e) => setEntityId(e.target.value)} aria-label="Record" />
        <select className="select" style={{ width: 150 }} value={action} onChange={(e) => setAction(e.target.value)} aria-label="Action">
          <option value="">All actions</option><option>Create</option><option>Update</option><option>Delete</option><option>StatusChange</option><option>Restore</option>
        </select>
      </div>
      <ListFrame list={list} filters={filters} props={props} exportPath="/platform/audit/export" exportName="audit.csv"
        head={<tr><th>Time</th><th>User</th><th>Record</th><th>Action</th><th>Changes</th><th>Reference</th></tr>}
        row={(r) => (
          <tr key={r.id}>
            <td>{localTime(r.changedAt)}</td><td>{r.userName ?? 'system'}</td>
            <td>{r.entityType} <span className="num">{r.entityId}</span><div className="help">{r.module}</div></td>
            <td>{r.action}</td><td className="changes"><AuditChanges row={r} /></td>
            <td><TraceLink id={r.correlationId} onTrace={props.onTrace} /></td>
          </tr>
        )} />
    </>
  );
}

function ApiTab(props: TabProps) {
  const [user, setUser] = useState('');
  const [endpoint, setEndpoint] = useState('');
  const [status, setStatus] = useState('');
  const [slow, setSlow] = useState('');
  const statusRange = status === '2xx' ? { minStatus: 200, maxStatus: 299 } : status === '4xx' ? { minStatus: 400, maxStatus: 499 } : status === '5xx' ? { minStatus: 500, maxStatus: 599 } : {};
  const filters = { user: useDebounced(user.trim()), endpoint: useDebounced(endpoint.trim()), ...statusRange, minDurationMs: slow ? Number(slow) : undefined };
  const list = useLogList<ApiLogRow>('api', '/platform/logs/api', filters, props);
  return (
    <>
      <div className="filters">
        <input className="input" style={{ width: 160 }} placeholder="User name" value={user} onChange={(e) => setUser(e.target.value)} aria-label="User name" />
        <input className="input" style={{ width: 220 }} placeholder="API or path starts with" value={endpoint} onChange={(e) => setEndpoint(e.target.value)} aria-label="Endpoint" />
        <select className="select" style={{ width: 150 }} value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Status">
          <option value="">All results</option><option value="2xx">Succeeded (2xx)</option><option value="4xx">Refused (4xx)</option><option value="5xx">Server errors (5xx)</option>
        </select>
        <select className="select" style={{ width: 160 }} value={slow} onChange={(e) => setSlow(e.target.value)} aria-label="Duration">
          <option value="">Any duration</option><option value="500">Slower than 0.5 s</option><option value="1000">Slower than 1 s</option><option value="5000">Slower than 5 s</option>
        </select>
      </div>
      <ListFrame list={list} filters={filters} props={props} exportPath="/platform/logs/api/export" exportName="api-log.csv"
        head={<tr><th>Time</th><th>User</th><th>API</th><th>Status</th><th>ms</th><th>Error</th><th>Reference</th></tr>}
        row={(r) => (
          <tr key={r.id}>
            <td>{localTime(r.requestAt)}</td><td>{r.userName}</td>
            <td>{r.apiName}<div className="help num">{r.httpMethod} {r.path}</div></td>
            <td><span className={r.isSuccess ? 'chip published' : r.statusCode >= 500 ? 'chip draft' : 'chip neutral'}>{r.statusCode}</span></td>
            <td className="num">{r.durationMs}</td><td>{r.errorCode}<div className="help">{r.errorMessage}</div></td>
            <td><TraceLink id={r.correlationId} onTrace={props.onTrace} /></td>
          </tr>
        )} />
    </>
  );
}

function DbTab(props: TabProps) {
  const [procedure, setProcedure] = useState('');
  const [failedOnly, setFailedOnly] = useState(false);
  const [slow, setSlow] = useState('');
  const filters = { procedure: useDebounced(procedure.trim()), failedOnly, minDurationMs: slow ? Number(slow) : undefined };
  const list = useLogList<DbLogRow>('database', '/platform/logs/database', filters, props);
  return (
    <>
      <div className="filters">
        <input className="input" style={{ width: 260 }} placeholder="Procedure starts with (e.g. Core.usp_Location)" value={procedure} onChange={(e) => setProcedure(e.target.value)} aria-label="Procedure" />
        <select className="select" style={{ width: 160 }} value={slow} onChange={(e) => setSlow(e.target.value)} aria-label="Duration">
          <option value="">Any duration</option><option value="200">Slower than 0.2 s</option><option value="1000">Slower than 1 s</option><option value="5000">Slower than 5 s</option>
        </select>
        <label className="check"><input type="checkbox" checked={failedOnly} onChange={(e) => setFailedOnly(e.target.checked)} /> Failed only</label>
      </div>
      <ListFrame list={list} filters={filters} props={props} exportPath="/platform/logs/database/export" exportName="database-log.csv"
        head={<tr><th>Time</th><th>User</th><th>Procedure</th><th>ms</th><th>Rows</th><th>Result</th><th>Reference</th></tr>}
        row={(r) => (
          <tr key={r.id}>
            <td>{localTime(r.startedAt)}</td><td>{r.userName}</td>
            <td className="num">{r.procedureName}<div className="help">{r.apiIdentifier}</div></td>
            <td className="num">{r.durationMs}</td><td className="num">{r.rowsAffected ?? ''}</td>
            <td>{r.isSuccess ? <span className="chip published">OK</span> : <span className="chip draft" title={r.errorMessage ?? ''}>Error {r.sqlErrorNumber}</span>}</td>
            <td><TraceLink id={r.correlationId} onTrace={props.onTrace} /></td>
          </tr>
        )} />
    </>
  );
}

function SecurityTab(props: TabProps) {
  const [user, setUser] = useState('');
  const [eventType, setEventType] = useState('');
  const [failedOnly, setFailedOnly] = useState(false);
  const filters = { user: useDebounced(user.trim()), eventType, failedOnly };
  const list = useLogList<SecurityEventRow>('security', '/platform/logs/security', filters, props);
  return (
    <>
      <div className="filters">
        <input className="input" style={{ width: 180 }} placeholder="User name" value={user} onChange={(e) => setUser(e.target.value)} aria-label="User name" />
        <select className="select" style={{ width: 200 }} value={eventType} onChange={(e) => setEventType(e.target.value)} aria-label="Event">
          <option value="">All events</option>{EVENT_TYPES.map((t) => <option key={t}>{t}</option>)}
        </select>
        <label className="check"><input type="checkbox" checked={failedOnly} onChange={(e) => setFailedOnly(e.target.checked)} /> Failures only</label>
      </div>
      <ListFrame list={list} filters={filters} props={props} exportPath="/platform/logs/security/export" exportName="security-log.csv"
        head={<tr><th>Time</th><th>User</th><th>Event</th><th>Detail</th><th>IP address</th><th>Reference</th></tr>}
        row={(r) => (
          <tr key={r.id}>
            <td>{localTime(r.occurredAt)}</td><td>{r.userName}</td>
            <td><span className={r.isSuccess ? 'chip published' : 'chip draft'}>{r.eventType}</span></td>
            <td>{r.detail}</td><td className="num">{r.clientIp}</td>
            <td><TraceLink id={r.correlationId} onTrace={props.onTrace} /></td>
          </tr>
        )} />
    </>
  );
}

function RetentionTab() {
  const status = useQuery({ queryKey: ['retention'], queryFn: () => api.get<RetentionStatus>('/platform/logs/retention') });
  const s = status.data?.settings;
  return (
    <>
      <ErrorAlert error={status.error} />
      {s && (
        <div className="panel">
          <p>API, database and browser logs are kept <strong>{s.apiLogRetentionDays} days</strong>, security events <strong>{s.securityLogRetentionDays} days</strong> and business audit <strong>{s.auditRetentionDays.toLocaleString()} days</strong>.</p>
          <p className="help">Clean-up runs every night between 02:00 and 06:00 ({s.timeZone}). Change the periods in Organisation settings.</p>
        </div>
      )}
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Night of</th><th>Status</th><th>API</th><th>Database</th><th>Browser</th><th>Security</th><th>Audit</th></tr></thead>
          <tbody>
            {status.data?.recentRuns.map((r) => (
              <tr key={r.runDate}>
                <td>{r.runDate.slice(0, 10)}</td>
                <td>{r.status === 'Completed' ? <span className="chip published">Done</span> : <span className="chip draft" title={r.errorMessage ?? ''}>{r.status}</span>}</td>
                <td className="num">{r.apiRows.toLocaleString()}</td><td className="num">{r.dbRows.toLocaleString()}</td><td className="num">{r.clientRows.toLocaleString()}</td>
                <td className="num">{r.securityRows.toLocaleString()}</td><td className="num">{r.auditRows.toLocaleString()}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {status.data?.recentRuns.length === 0 && <div className="empty">The clean-up has not run yet.</div>}
      </div>
    </>
  );
}

function TraceDialog({ correlationId, onClose }: { correlationId: string; onClose: () => void }) {
  const trace = useQuery({ queryKey: ['trace', correlationId], queryFn: () => api.get<RequestTrace>(`/platform/logs/trace/${encodeURIComponent(correlationId)}`) });
  const t = trace.data;
  const empty = t && !t.apiCalls.length && !t.databaseCalls.length && !t.auditEntries.length && !t.securityEvents.length && !t.clientLogs.length;
  return (
    <Dialog title="Trace" onClose={onClose} variant="drawer">
      <p className="help num">{correlationId}</p>
      <ErrorAlert error={trace.error} />
      {empty && <p className="help">Nothing recorded with this reference (it may still be on its way: logs are written in batches every few seconds).</p>}
      {t && t.apiCalls.length > 0 && (
        <section className="stack"><h3 className="panel-title">API call</h3>
          {t.apiCalls.map((a) => (
            <div key={a.apiExecutionLogId} className="panel">
              <strong>{a.apiName}</strong> <span className="num">{a.httpMethod} {a.path}</span> · {a.statusCode} · {a.durationMs} ms · {localTime(a.requestAt)}
              {a.errorCode && <div className="alert">{a.errorCode}: {a.errorMessage}</div>}
              {a.requestPayload && <pre className="code">{a.requestPayload}</pre>}
            </div>
          ))}
        </section>
      )}
      {t && t.databaseCalls.length > 0 && (
        <section className="stack"><h3 className="panel-title">Stored procedures</h3>
          <table className="t compact"><thead><tr><th>Procedure</th><th>ms</th><th>Rows</th><th>Result</th></tr></thead>
            <tbody>{t.databaseCalls.map((d) => <tr key={d.dbExecutionLogId}><td className="num">{d.procedureName}</td><td className="num">{d.durationMs}</td><td className="num">{d.rowsAffected ?? ''}</td><td>{d.isSuccess ? 'OK' : d.errorMessage}</td></tr>)}</tbody>
          </table>
        </section>
      )}
      {t && t.auditEntries.length > 0 && (
        <section className="stack"><h3 className="panel-title">What changed</h3>
          {t.auditEntries.map((a) => <div key={a.businessAuditLogId} className="history-item"><strong>{a.action}</strong> {a.entityType} <span className="num">{a.entityId}</span><AuditChanges row={a} /></div>)}
        </section>
      )}
      {t && t.securityEvents.length > 0 && (
        <section className="stack"><h3 className="panel-title">Security</h3>
          <ul className="plain-list">{t.securityEvents.map((s) => <li key={s.securityEventLogId}>{s.eventType} {s.userName && `· ${s.userName}`} {s.detail && `· ${s.detail}`}</li>)}</ul>
        </section>
      )}
      {t && t.clientLogs.length > 0 && (
        <section className="stack"><h3 className="panel-title">Browser</h3>
          <ul className="plain-list">{t.clientLogs.map((c) => <li key={c.clientLogId}>{c.level}: {c.message}</li>)}</ul>
        </section>
      )}
    </Dialog>
  );
}
