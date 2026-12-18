import { useState, type ReactNode } from 'react';
import { keepPreviousData, useInfiniteQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { localTime, qs, type AuditRow, type LogPage } from '../api/platform';
import { useAuth } from '../auth/AuthContext';
import { AuditChanges } from './History';
import { ErrorAlert, SearchBox, useDebounced } from './ui';
import { useT } from '../i18n';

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
export function MasterHistory({ module, entityType }: { module: string; entityType: string; noun: string }) {
  const t = useT();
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
  if (!allowed) return <div className="panel empty">{t('master.needAudit', 'You need the "View business audit history" permission to see who changed what.')}</div>;
  const rows = history.data?.pages.flatMap((p) => p.items) ?? [];
  return (
    <>
      <div className="history-filters">
        <div className="grow"><SearchBox busy={history.isFetching} value={search} onChange={setSearch} placeholder={t('master.findByCodeOrName', 'Find by code or name')} label={t('master.searchHistory', 'Search the history')} /></div>
        <label className="field-inline">{t('master.from', 'From')} <input type="date" value={range.from} max={range.to || undefined} onChange={(e) => setRange((r) => ({ ...r, from: e.target.value }))} /></label>
        <label className="field-inline">{t('master.to', 'To')} <input type="date" value={range.to} min={range.from || undefined} onChange={(e) => setRange((r) => ({ ...r, to: e.target.value }))} /></label>
        <button type="button" className="btn tiny" onClick={() => { setRange(lastMonth()); setSearch(''); }}>{t('master.lastMonth', 'Last month')}</button>
      </div>
      <p className="help">{t('master.historyHelp', 'Who added or changed these records, newest first. Open a record to see its full history.')}</p>
      {!validRange && <div className="alert">{t('master.chooseAStartDateOn', 'Choose a start date on or before the end date.')}</div>}
      <ErrorAlert error={history.error} />
      <div className="table-wrap">
        <table className="t history-table">
          <thead><tr><th>{t('master.when', 'When')}</th><th>{t('master.who', 'Who')}</th><th>{t('common.code', 'Code')}</th><th>{t('master.action', 'Action')}</th><th>{t('master.whatChanged', 'What changed')}</th></tr></thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.id}>
                <td className="nowrap">{localTime(r.changedAt)}</td>
                <td>{r.userName ?? t('master.system', 'system')}</td>
                <td className="num">{r.entityId}</td>
                <td><span className={`chip ${r.action === 'Create' ? 'published' : 'neutral'}`}>{r.action === 'Create' ? t('master.added', 'Added') : r.action === 'Update' ? t('master.changed', 'Changed') : r.action}</span></td>
                <td><AuditChanges row={r} /></td>
              </tr>
            ))}
          </tbody>
        </table>
        {history.isLoading && <div className="empty">{t('common.loadingDots', 'Loading…')}</div>}
        {!history.isLoading && validRange && rows.length === 0 && <div className="empty">{t('master.noChanges', 'No changes in this period.')}</div>}
      </div>
      {history.hasNextPage && (
        <button type="button" className="btn" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>
          {history.isFetchingNextPage ? t('common.loadingDots', 'Loading…') : t('master.older', 'Show older changes')}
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
  const t = useT();
  const on = sort?.by === by;
  return (
    <th className={className} aria-sort={on ? (sort!.desc ? 'descending' : 'ascending') : 'none'}>
      <button type="button" className={`th-sort${on ? ' on' : ''}`} onClick={() => onSort(nextSort(sort, by))} title={t('master.sortBy', 'Sort by {{column}}', { column: label.toLowerCase() })}>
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

export type MasterView = 'table' | 'tree' | 'history';

const VIEW_LABELS: Record<MasterView, string> = { table: 'Table', tree: 'Tree', history: 'History' };

/**
 * The one toolbar every core master uses: Table · Tree · History, a search box (table and tree views),
 * "Show inactive", and the master's own buttons on the right. New masters get the same behaviour by using it.
 */
export function MasterToolbar({ views, view, onView, search, onSearch, busy, searchHint, inactive, onInactive, children }: {
  plural: string; singular: string; views: MasterView[]; view: MasterView; onView: (v: MasterView) => void;
  search: string; onSearch: (v: string) => void; busy?: boolean; searchHint?: string;
  inactive?: boolean; onInactive?: (v: boolean) => void; children?: ReactNode;
}) {
  const t = useT();
  return (
    <div className="master-bar">
      <ViewSwitch label={t('master.showAs', 'Show as')} value={view} onChange={onView} options={views.map((id) => ({ id, label: { table: t('common.table', 'Table'), tree: t('common.tree', 'Tree'), history: t('common.history', 'History') }[id] ?? VIEW_LABELS[id] }))} />
      {view !== 'history' && (
        <div className="grow"><SearchBox busy={busy} value={search} onChange={onSearch} placeholder={searchHint ?? t('master.findByCodeOrName', 'Find by code or name')} label={t('common.search', 'Search')} /></div>
      )}
      {view !== 'history' && onInactive && <label className="check"><input type="checkbox" checked={!!inactive} onChange={(e) => onInactive(e.target.checked)} /> {t('common.showInactive', 'Show inactive')}</label>}
      {children && <div className="right">{children}</div>}
    </div>
  );
}

/** Rows whose code or name contains the term (any case). An empty term keeps every row. */
export function filterByText<T extends { code: string; name: string }>(rows: T[], term: string): T[] {
  const t = term.trim().toLocaleLowerCase();
  if (!t) return rows;
  return rows.filter((r) => r.code.toLocaleLowerCase().includes(t) || r.name.toLocaleLowerCase().includes(t));
}

/** The codes to show in a tree for a search: each match plus all its parents (so matches keep their place). */
export function withAncestors<T extends { code: string; parentCode?: string | null }>(all: T[], matches: T[]): Set<string> {
  const byCode = new Map(all.map((i) => [i.code, i]));
  const keep = new Set<string>();
  for (const m of matches) {
    let cur: T | undefined = m;
    while (cur && !keep.has(cur.code)) { keep.add(cur.code); cur = cur.parentCode ? byCode.get(cur.parentCode) : undefined; }
  }
  return keep;
}

type TreeItemBase = { code: string; name: string; parentCode?: string | null; isActive: boolean };

/** A small master held in memory (categories, statuses) as an expandable tree, with "+ Add below". */
export function MemoryTree<T extends TreeItemBase>({ items, label, search, maxLevel, onOpen, onAddChild, badge }: {
  items: T[]; label: string; search: string; maxLevel: number; onOpen: (item: T) => void; onAddChild?: (item: T) => void; badge?: (item: T) => ReactNode;
}) {
  const t = useT();
  const term = search.trim();
  const visible = term ? withAncestors(items, filterByText(items, term)) : null;
  const shown = visible ? items.filter((i) => visible.has(i.code)) : items;
  const codes = new Set(shown.map((i) => i.code));
  const kids = new Map<string | null, T[]>();
  for (const i of shown) {
    const p = i.parentCode && codes.has(i.parentCode) ? i.parentCode : null;
    kids.set(p, [...(kids.get(p) ?? []), i]);
  }
  const [closed, setClosed] = useState<Set<string>>(new Set());
  const toggle = (code: string) => setClosed((s) => { const n = new Set(s); if (n.has(code)) n.delete(code); else n.add(code); return n; });
  const level = (parent: string | null, depth: number): ReactNode => (
    <ul role={parent ? 'group' : undefined} className="tree-level">
      {(kids.get(parent) ?? []).map((i) => {
        const children = kids.get(i.code) ?? [];
        const open = !!term || !closed.has(i.code);
        return (
          <li key={i.code} role="treeitem" aria-expanded={children.length ? open : undefined}>
            <div className="tree-row">
              {children.length ? (
                <button type="button" className="icon-btn tree-toggle" aria-label={open ? t('master.closeItem', 'Close {{name}}', { name: i.name }) : t('master.openItem', 'Open {{name}}', { name: i.name })} onClick={() => toggle(i.code)}>{open ? '▾' : '▸'}</button>
              ) : <span className="tree-toggle" aria-hidden="true" />}
              <button type="button" className="row-link" onClick={() => onOpen(i)}>{i.name}</button>
              <span className="help num">{i.code}</span>
              {badge?.(i)}
              {!i.isActive && <span className="chip draft">{t('common.inactive', 'Inactive')}</span>}
              {onAddChild && depth < maxLevel && <button type="button" className="link-add" onClick={() => onAddChild(i)}>{t('master.addBelow', '+ Add below')}</button>}
            </div>
            {open && children.length > 0 && level(i.code, depth + 1)}
          </li>
        );
      })}
    </ul>
  );
  return (
    <div className="panel tree" role="tree" aria-label={label}>
      {shown.length === 0 ? <div className="help">{term ? t('master.nothingMatches', 'Nothing matches "{{term}}".', { term }) : t('master.nothingYet', 'Nothing here yet.')}</div> : level(null, 1)}
    </div>
  );
}
