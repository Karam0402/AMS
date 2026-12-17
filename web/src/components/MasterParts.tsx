import { useState } from 'react';
import { keepPreviousData, useInfiniteQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { localTime, qs, type AuditRow, type LogPage } from '../api/platform';
import { useAuth } from '../auth/AuthContext';
import { AuditChanges } from './History';
import { ErrorAlert, SearchBox, useDebounced } from './ui';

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

/** yyyy-mm-dd of a local date, for date inputs. */
export function isoDay(d: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
}

/** The default history window: the last month, up to today. */
export function lastMonth(today = new Date()): { from: string; to: string } {
  const from = new Date(today);
  from.setMonth(from.getMonth() - 1);
  return { from: isoDay(from), to: isoDay(today) };
}

/** Local-day range to the API's UTC window (to is inclusive, so the window ends at the next midnight). */
export function dayWindow(from: string, to: string): { from: string; to: string } {
  const start = new Date(`${from}T00:00:00`);
  const end = new Date(`${to}T00:00:00`);
  end.setDate(end.getDate() + 1);
  return { from: start.toISOString(), to: end.toISOString() };
}

/** Every change to one master (all its records), newest first: when, who, which record, what changed. Last month by default. */
export function MasterHistory({ module, entityType, noun }: { module: string; entityType: string; noun: string }) {
  const { can } = useAuth();
  const allowed = can('Platform.Audit.Read');
  const [range, setRange] = useState(lastMonth);
  const [search, setSearch] = useState('');
  const term = useDebounced(search.trim(), 300);
  const validRange = !!range.from && !!range.to && range.from <= range.to;
  const history = useInfiniteQuery({
    queryKey: ['master-history', module, entityType, term, range.from, range.to],
    queryFn: ({ pageParam }) => api.get<LogPage<AuditRow>>(`/platform/audit${qs({ module, entityType, q: term, before: pageParam, pageSize: 50, ...dayWindow(range.from, range.to) })}`),
    initialPageParam: null as number | null,
    getNextPageParam: (last) => last.nextCursor,
    placeholderData: keepPreviousData,
    enabled: allowed && validRange,
  });
  if (!allowed) return <div className="panel empty">You need the "View business audit history" permission to see who changed what.</div>;
  const rows = history.data?.pages.flatMap((p) => p.items) ?? [];
  const one = noun.replace(/ies$/, 'y').replace(/s$/, '');
  return (
    <>
      <div className="history-filters">
        <div className="grow"><SearchBox busy={history.isFetching} value={search} onChange={setSearch} placeholder={`Find a ${one} by code or name`} label={`Search ${noun} history`} /></div>
        <label className="field-inline">From <input type="date" value={range.from} max={range.to || undefined} onChange={(e) => setRange((r) => ({ ...r, from: e.target.value }))} /></label>
        <label className="field-inline">To <input type="date" value={range.to} min={range.from || undefined} onChange={(e) => setRange((r) => ({ ...r, to: e.target.value }))} /></label>
        <button type="button" className="btn tiny" onClick={() => { setRange(lastMonth()); setSearch(''); }}>Last month</button>
      </div>
      <p className="help">Who added or changed {noun}{term ? <> matching "{term}"</> : null}, newest first. Open a {one} to see its full history.</p>
      {!validRange && <div className="alert">Choose a start date on or before the end date.</div>}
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
        {!history.isLoading && validRange && rows.length === 0 && <div className="empty">No changes in this period{term ? ` for "${term}"` : ''}.</div>}
      </div>
      {history.hasNextPage && (
        <button type="button" className="btn" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>
          {history.isFetchingNextPage ? 'Loading…' : 'Show older changes'}
        </button>
      )}
    </>
  );
}

export type SortState = { by: string; desc: boolean } | null;

/** Click a header: sort ascending, again: descending, a third time: back to the default order. */
export function nextSort(current: SortState, by: string): SortState {
  if (!current || current.by !== by) return { by, desc: false };
  return current.desc ? null : { by, desc: true };
}

/** A sortable column header. */
export function SortTh({ label, by, sort, onSort, className }: { label: string; by: string; sort: SortState; onSort: (s: SortState) => void; className?: string }) {
  const on = sort?.by === by;
  return (
    <th className={className} aria-sort={on ? (sort!.desc ? 'descending' : 'ascending') : 'none'}>
      <button type="button" className={`th-sort${on ? ' on' : ''}`} onClick={() => onSort(nextSort(sort, by))} title={`Sort by ${label.toLowerCase()}`}>
        {label}<span className="th-arrow" aria-hidden="true">{on ? (sort!.desc ? '▼' : '▲') : '↕'}</span>
      </button>
    </th>
  );
}

/** Sorts rows in the browser by one column (text compares naturally, so A2 comes before A10; empty values last). */
export function sortRows<T>(rows: T[], sort: SortState, value: (row: T, by: string) => string | number | boolean | null | undefined): T[] {
  if (!sort) return rows;
  const dir = sort.desc ? -1 : 1;
  const coll = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
  return [...rows].sort((a, b) => {
    const x = value(a, sort.by), y = value(b, sort.by);
    const xe = x === null || x === undefined || x === '', ye = y === null || y === undefined || y === '';
    if (xe || ye) return xe === ye ? 0 : xe ? 1 : -1;
    if (typeof x === 'string' && typeof y === 'string') return coll.compare(x, y) * dir;
    return (x < y ? -1 : x > y ? 1 : 0) * dir;
  });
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
