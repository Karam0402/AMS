/*
  Multi-select with bulk actions, for any list grid.
    const sel = useSelection<Row>((r) => r.code);
    <th className="sel-col"><SelectAllCheckbox selection={sel} items={rows} /></th>
    <td className="sel-col"><RowCheckbox selection={sel} item={row} /></td>
    <BulkBar selection={sel} actions={[{ id: 'print', label: 'Print labels', onClick: … }]} />
  The selection keeps whole rows (not only keys), so a bulk action can use what the grid already loaded, and it is
  kept across pages and filter changes until it is cleared. Each grid decides which rows an action fits with
  splitEligible(), shows the rows that will be skipped with <SkippedList>, and reports a finished run with
  <BulkOutcomeView>. For grids without a bulk endpoint, runBulk() calls the single-row endpoint for each row and
  collects the failures one by one.
*/
import { useCallback, useEffect, useMemo, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { ApiError } from '../api/client';
import { Dialog } from './ui';
import { useT } from '../i18n';

export interface Selection<T> {
  /** Selected rows, in the order they were picked. */
  items: T[];
  count: number;
  keyOf: (item: T) => string;
  has: (item: T) => boolean;
  toggle: (item: T) => void;
  /** Select (on) or unselect (off) every row given, such as the rows on the current page. */
  setMany: (items: T[], on: boolean) => void;
  /** Drop rows by key, for example the ones a bulk action just finished. */
  remove: (keys: string[]) => void;
  clear: () => void;
}

export function useSelection<T>(keyOf: (item: T) => string): Selection<T> {
  const [map, setMap] = useState<Map<string, T>>(() => new Map());
  const key = useRef(keyOf);
  key.current = keyOf;
  const toggle = useCallback((item: T) => setMap((m) => {
    const next = new Map(m);
    const k = key.current(item);
    if (next.has(k)) next.delete(k); else next.set(k, item);
    return next;
  }), []);
  const setMany = useCallback((items: T[], on: boolean) => setMap((m) => {
    const next = new Map(m);
    for (const item of items) {
      if (on) next.set(key.current(item), item); else next.delete(key.current(item));
    }
    return next;
  }), []);
  const remove = useCallback((keys: string[]) => setMap((m) => {
    const next = new Map(m);
    for (const k of keys) next.delete(k);
    return next;
  }), []);
  const clear = useCallback(() => setMap(new Map()), []);
  return useMemo(() => ({
    items: [...map.values()],
    count: map.size,
    keyOf: (item: T) => key.current(item),
    has: (item: T) => map.has(key.current(item)),
    toggle,
    setMany,
    remove,
    clear,
  }), [map, toggle, setMany, remove, clear]);
}

/** The header checkbox: selects or clears every row on the page; half-checked when only some are selected. */
export function SelectAllCheckbox<T>({ selection, items, label }: { selection: Selection<T>; items: T[]; label?: string }) {
  const t = useT();
  const ref = useRef<HTMLInputElement>(null);
  const picked = items.filter(selection.has).length;
  const all = items.length > 0 && picked === items.length;
  useEffect(() => {
    if (ref.current) ref.current.indeterminate = picked > 0 && !all;
  }, [picked, all]);
  return (
    <input ref={ref} type="checkbox" className="sel-box" checked={all} disabled={!items.length}
      aria-label={label ?? t('bulk.selectPage', 'Select all on this page')}
      onChange={() => selection.setMany(items, !all)} />
  );
}

/** A row's checkbox. Clicks on it do not open the row. */
export function RowCheckbox<T>({ selection, item, label }: { selection: Selection<T>; item: T; label?: string }) {
  const t = useT();
  return (
    <input type="checkbox" className="sel-box" checked={selection.has(item)}
      aria-label={label ?? t('bulk.selectRow', 'Select {{name}}', { name: selection.keyOf(item) })}
      onClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}
      onChange={() => selection.toggle(item)} />
  );
}

/** Props for the select column's cells; stops a click in the cell from opening the row. */
export const selCell = { className: 'sel-col', onClick: (e: MouseEvent) => e.stopPropagation() };

export interface BulkAction {
  id: string;
  label: string;
  onClick: () => void;
  /** Hidden when the user may not do it. */
  hidden?: boolean;
  disabled?: boolean;
  danger?: boolean;
  primary?: boolean;
  /** Tooltip, for example why the action is disabled. */
  title?: string;
}

/** The bar over the grid while rows are selected: how many, the actions, and Clear. */
export function BulkBar<T>({ selection, actions, noun }: { selection: Selection<T>; actions: BulkAction[]; noun?: string }) {
  const t = useT();
  if (!selection.count) return null;
  const shown = actions.filter((a) => !a.hidden);
  return (
    <div className="bulk-bar" role="region" aria-label={t('bulk.region', 'Bulk actions')}>
      <span className="bulk-count" aria-live="polite">
        {t('bulk.selected', '{{count}} {{noun}} selected', { count: selection.count, noun: noun ?? t('bulk.items', 'items') })}
      </span>
      <div className="bulk-actions">
        {shown.map((a) => (
          <button key={a.id} type="button" className={`btn small${a.danger ? ' danger' : a.primary ? ' primary' : ''}`} disabled={a.disabled} title={a.title} onClick={a.onClick}>{a.label}</button>
        ))}
        {!shown.length && <span className="help">{t('bulk.noActions', 'You have no bulk actions here.')}</span>}
      </div>
      <button type="button" className="btn small" onClick={selection.clear}>{t('bulk.clear', 'Clear selection')}</button>
    </div>
  );
}

/** Splits rows into those an action fits and those it skips (with the reason). */
export function splitEligible<T>(items: T[], reason: (item: T) => string | null): { eligible: T[]; skipped: { item: T; reason: string }[] } {
  const eligible: T[] = [];
  const skipped: { item: T; reason: string }[] = [];
  for (const item of items) {
    const why = reason(item);
    if (why) skipped.push({ item, reason: why }); else eligible.push(item);
  }
  return { eligible, skipped };
}

/** The rows a bulk action will leave out, folded away when there are many. */
export function SkippedList<T>({ skipped, label }: { skipped: { item: T; reason: string }[]; label: (item: T) => ReactNode }) {
  const t = useT();
  if (!skipped.length) return null;
  return (
    <details className="bulk-skipped" open={skipped.length <= 5}>
      <summary>{t('bulk.willSkip', '{{count}} will be skipped', { count: skipped.length })}</summary>
      <ul>{skipped.map((s, i) => <li key={i}>{label(s.item)} <span className="help">{s.reason}</span></li>)}</ul>
    </details>
  );
}

export interface BulkOutcomeItem { key: string; ok: boolean; message?: string | null }
export interface BulkOutcome { succeeded: number; failed: number; items: BulkOutcomeItem[] }

/**
  Runs one request per row (for grids that have no bulk endpoint), a few at a time, and collects what failed with
  the server's message. Never throws.
*/
export async function runBulk<T>(items: T[], keyOf: (item: T) => string, run: (item: T) => Promise<unknown>, parallel = 4): Promise<BulkOutcome> {
  const results: BulkOutcomeItem[] = new Array(items.length);
  let next = 0;
  const worker = async () => {
    while (next < items.length) {
      const i = next++;
      const item = items[i]!;
      try {
        await run(item);
        results[i] = { key: keyOf(item), ok: true };
      } catch (e) {
        const message = e instanceof ApiError ? e.errors.map((x) => x.message).join(' ') : e instanceof Error ? e.message : String(e);
        results[i] = { key: keyOf(item), ok: false, message };
      }
    }
  };
  await Promise.all(Array.from({ length: Math.min(parallel, items.length) }, worker));
  return { succeeded: results.filter((r) => r.ok).length, failed: results.filter((r) => !r.ok).length, items: results };
}

/** What a finished bulk action did: a count of what was saved and every row that failed or was skipped, with why. */
export function BulkOutcomeView({ outcome, skipped = [], label }: { outcome: BulkOutcome; skipped?: { key: string; reason: string }[]; label?: (key: string) => ReactNode }) {
  const t = useT();
  const failed = [...outcome.items.filter((i) => !i.ok).map((i) => ({ key: i.key, reason: i.message ?? '' })), ...skipped];
  return (
    <div className="bulk-outcome">
      {outcome.succeeded > 0 && <p className="success">{t('bulk.done', '{{count}} done.', { count: outcome.succeeded })}</p>}
      {failed.length > 0 && (
        <div className="alert" role="alert">
          <strong>{t('bulk.notDone', '{{count}} not done:', { count: failed.length })}</strong>
          <ul>{failed.map((f, i) => <li key={i}><span className="num">{label ? label(f.key) : f.key}</span> {f.reason}</li>)}</ul>
        </div>
      )}
      {outcome.succeeded === 0 && failed.length === 0 && <p className="help">{t('bulk.nothing', 'Nothing was selected.')}</p>}
    </div>
  );
}

/**
  A ready-made dialog for a bulk action on a grid that has no bulk endpoint: shows how many rows it will change and
  which it skips (and why), any fields the action needs (children), then calls run() for each row and shows the
  outcome. onDone gets the keys that succeeded, so the grid can drop them from the selection and reload.
*/
export function BulkRunDialog<T>({ title, verb, items, keyOf, skipReason, label, canRun = true, danger, run, onClose, onDone, children }: {
  title: string;
  verb: (count: number) => string;
  items: T[];
  keyOf: (item: T) => string;
  skipReason?: (item: T) => string | null;
  label: (item: T) => ReactNode;
  canRun?: boolean;
  danger?: boolean;
  run: (item: T) => Promise<unknown>;
  onClose: () => void;
  onDone: (succeeded: string[]) => void;
  children?: ReactNode;
}) {
  const t = useT();
  // The rows as they were when the dialog opened: the grid reloads after a run, and the report must describe this run.
  const [rows] = useState(items);
  const { eligible, skipped } = useMemo(() => splitEligible(rows, skipReason ?? (() => null)), [rows]); // eslint-disable-line react-hooks/exhaustive-deps
  const [busy, setBusy] = useState(false);
  const [outcome, setOutcome] = useState<BulkOutcome | null>(null);
  if (outcome) {
    const close = () => onDone(outcome.items.filter((i) => i.ok).map((i) => i.key));
    return (
      <Dialog title={title} onClose={close} footer={<button type="button" className="btn primary" onClick={close}>{t('common.done', 'Done')}</button>}>
        <BulkOutcomeView outcome={outcome} skipped={skipped.map((s) => ({ key: keyOf(s.item), reason: s.reason }))} />
      </Dialog>
    );
  }
  return (
    <Dialog title={title} onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button><button type="button" className={danger ? 'btn danger' : 'btn primary'} disabled={busy || !canRun || !eligible.length} onClick={async () => { setBusy(true); setOutcome(await runBulk(eligible, keyOf, run)); setBusy(false); }}>{busy ? t('common.saving', 'Saving…') : verb(eligible.length)}</button></>}>
      <details className="bulk-skipped bulk-picked" open={eligible.length <= 6}>
        <summary>{t('bulk.willChange', '{{count}} will change', { count: eligible.length })}</summary>
        <ul>{eligible.map((item) => <li key={keyOf(item)}>{label(item)}</li>)}</ul>
      </details>
      <SkippedList skipped={skipped} label={label} />
      {children}
    </Dialog>
  );
}
