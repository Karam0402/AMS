import { useInfiniteQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { localTime, qs, type AuditRow, type LogPage } from '../api/platform';
import { useAuth } from '../auth/AuthContext';
import { ErrorAlert } from './ui';

function parse(json: string | null | undefined): Record<string, unknown> {
  if (!json) return {};
  try {
    const v = JSON.parse(json) as unknown;
    return v && typeof v === 'object' && !Array.isArray(v) ? (v as Record<string, unknown>) : {};
  } catch {
    return {};
  }
}

function show(v: unknown): string {
  if (v === null || v === undefined || v === '') return '(empty)';
  return typeof v === 'object' ? JSON.stringify(v) : String(v);
}

/** One audit row as a readable list of "field: old → new" changes. */
export function AuditChanges({ row }: { row: Pick<AuditRow, 'action' | 'changedFields' | 'oldValues' | 'newValues'> }) {
  const before = parse(row.oldValues);
  const after = parse(row.newValues);
  let fields: string[] = [];
  try {
    fields = row.changedFields ? (JSON.parse(row.changedFields) as string[]) : [];
  } catch {
    fields = [];
  }
  if (!fields.length) fields = [...new Set([...Object.keys(before), ...Object.keys(after)])];
  if (!fields.length) return null;
  return (
    <ul>
      {fields.map((f) => (
        <li key={f}>
          <strong>{f}</strong>: {row.action === 'Create' ? show(after[f]) : `${show(before[f])} → ${show(after[f])}`}
        </li>
      ))}
    </ul>
  );
}

/** The History tab of an edit screen: every audited change to one record, newest first. */
export function HistoryPanel({ module, entityType, entityId }: { module: string; entityType: string; entityId?: string }) {
  const { can } = useAuth();
  const allowed = can('Platform.Audit.Read');
  const history = useInfiniteQuery({
    queryKey: ['history', module, entityType, entityId],
    // Without a record id (one-per-organisation records such as settings), show the last year for the record type.
    queryFn: ({ pageParam }) =>
      entityId
        ? api.get<LogPage<AuditRow>>(`/platform/audit/history${qs({ module, entityType, entityId, before: pageParam, pageSize: 20 })}`)
        : api.get<LogPage<AuditRow>>(`/platform/audit${qs({ module, entityType, before: pageParam, pageSize: 20, from: new Date(Date.now() - 365 * 86_400_000).toISOString() })}`),
    initialPageParam: null as number | null,
    getNextPageParam: (last) => last.nextCursor,
    enabled: allowed,
  });

  if (!allowed) return <p className="help">You need the "View business audit history" permission to see changes.</p>;
  const rows = history.data?.pages.flatMap((p) => p.items) ?? [];
  return (
    <div className="history">
      <ErrorAlert error={history.error} />
      {history.isLoading && <p className="help">Loading history…</p>}
      {!history.isLoading && rows.length === 0 && <p className="help">No changes recorded yet.</p>}
      {rows.map((r) => (
        <div key={r.id} className="history-item">
          <div>
            <strong>{r.action}</strong> by {r.userName ?? 'system'} <span className="help">{localTime(r.changedAt)}</span>
          </div>
          <AuditChanges row={r} />
        </div>
      ))}
      {history.hasNextPage && (
        <button type="button" className="btn small" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>
          {history.isFetchingNextPage ? 'Loading…' : 'Show older changes'}
        </button>
      )}
    </div>
  );
}
