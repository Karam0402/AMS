import { useInfiniteQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { localTime, qs, type AuditRow, type LogPage } from '../api/platform';
import { useAuth } from '../auth/AuthContext';
import { AuditChanges } from './History';
import { ErrorAlert } from './ui';

/** A row of small toggle buttons, e.g. Table · Tree · History. */
export function ViewSwitch<T extends string>({ value, options, onChange, label }: { value: T; options: { id: T; label: string }[]; onChange: (v: T) => void; label: string }) {
  return (
    <div className="segmented view-switch" role="radiogroup" aria-label={label}>
      {options.map((o) => (
        <button key={o.id} type="button" role="radio" aria-checked={value === o.id} className={value === o.id ? 'on' : undefined} onClick={() => onChange(o.id)}>{o.label}</button>
      ))}
    </div>
  );
}

/** Every change to one master (all its records), newest first: when, who, which record, what changed. */
export function MasterHistory({ module, entityType, noun }: { module: string; entityType: string; noun: string }) {
  const { can } = useAuth();
  const allowed = can('Platform.Audit.Read');
  const history = useInfiniteQuery({
    queryKey: ['master-history', module, entityType],
    queryFn: ({ pageParam }) => api.get<LogPage<AuditRow>>(`/platform/audit${qs({ module, entityType, before: pageParam, pageSize: 50, from: new Date(Date.now() - 365 * 86_400_000).toISOString() })}`),
    initialPageParam: null as number | null,
    getNextPageParam: (last) => last.nextCursor,
    enabled: allowed,
  });
  if (!allowed) return <div className="panel empty">You need the "View business audit history" permission to see who changed what.</div>;
  const rows = history.data?.pages.flatMap((p) => p.items) ?? [];
  return (
    <>
      <p className="help">Who added or changed {noun} in the last 12 months, newest first. Open a {noun.replace(/ies$/, 'y').replace(/s$/, '')} to see its full history.</p>
      <ErrorAlert error={history.error} />
      <div className="table-wrap">
        <table className="t history-table">
          <thead><tr><th>When</th><th>Who</th><th>Code</th><th>Action</th><th>What changed</th></tr></thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.id}>
                <td className="nowrap">{localTime(r.changedAt)}</td>
                <td>{r.userName ?? 'system'}</td>
                <td className="num">{r.entityId}</td>
                <td><span className={`chip ${r.action === 'Create' ? 'published' : 'neutral'}`}>{r.action === 'Create' ? 'Added' : r.action === 'Update' ? 'Changed' : r.action}</span></td>
                <td><AuditChanges row={r} /></td>
              </tr>
            ))}
          </tbody>
        </table>
        {history.isLoading && <div className="empty">Loading…</div>}
        {!history.isLoading && rows.length === 0 && <div className="empty">No changes recorded yet.</div>}
      </div>
      {history.hasNextPage && (
        <button type="button" className="btn" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>
          {history.isFetchingNextPage ? 'Loading…' : 'Show older changes'}
        </button>
      )}
    </>
  );
}

/** "Changed by Ana · 3 Dec 14:05": who last touched a row. */
export function ChangedCell({ by, at }: { by?: string | null; at?: string | null }) {
  if (!by && !at) return <span className="help">–</span>;
  return <span className="changed">{by ?? 'system'}<span className="help">{at ? localTime(at) : ''}</span></span>;
}

/** Orders a parent/child list so each item follows its parent, and gives each its level (1 = top). */
export function treeOrder<T extends { code: string; parentCode?: string | null }>(items: T[]): (T & { level: number })[] {
  const codes = new Set(items.map((i) => i.code));
  const kids = new Map<string | null, T[]>();
  for (const i of items) {
    const p = i.parentCode && codes.has(i.parentCode) ? i.parentCode : null;
    kids.set(p, [...(kids.get(p) ?? []), i]);
  }
  const out: (T & { level: number })[] = [];
  const walk = (parent: string | null, level: number) => {
    for (const i of kids.get(parent) ?? []) {
      out.push({ ...i, level });
      if (level < 10) walk(i.code, level + 1);
    }
  };
  walk(null, 1);
  return out;
}
