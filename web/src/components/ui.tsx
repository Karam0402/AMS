import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { ApiError } from '../api/client';
import { i18n, useT } from '../i18n';

/** Shows an API failure with every server message and the reference id support needs. */
export function ErrorAlert({ error, title }: { error: unknown; title?: string }) {
  const t = useT();
  if (!error) return null;
  const apiError = error instanceof ApiError ? error : null;
  const messages = apiError?.errors.map((e) => e.message) ?? [error instanceof Error ? error.message : String(error)];
  return (
    <div className="alert" role="alert">
      <strong>{title ?? (messages.length > 1 ? t('common.fixProblems', 'Please fix these problems:') : messages[0])}</strong>
      {(title || messages.length > 1) && (
        <ul>
          {messages.map((m, i) => (
            <li key={i}>{m}</li>
          ))}
        </ul>
      )}
      {apiError?.correlationId && <div className="ref">{t('common.reference', 'Reference: {{id}}', { id: apiError.correlationId })}</div>}
    </div>
  );
}

interface DialogProps {
  title: string;
  onClose: () => void;
  children: ReactNode;
  footer?: ReactNode;
  variant?: 'drawer' | 'dialog' | 'wide';
}

/** A modal panel: closes on Escape or backdrop click and keeps focus inside while open. */
export function Dialog({ title, onClose, children, footer, variant = 'dialog' }: DialogProps) {
  const t = useT();
  const id = useId();
  const panel = useRef<HTMLDivElement>(null);
  const close = useRef(onClose);
  close.current = onClose;

  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null;
    const first = panel.current?.querySelector<HTMLElement>('input, select, textarea, button:not([data-close])');
    (first ?? panel.current)?.focus();
    const onKey = (e: KeyboardEvent) => {
      // A popup can open over another (the "+" on a dropdown); only the top one answers the keyboard.
      const open = document.querySelectorAll('[role=dialog]');
      if (open[open.length - 1] !== panel.current) return;
      if (e.key === 'Escape') close.current();
      if (e.key === 'Tab' && panel.current) {
        const items = [...panel.current.querySelectorAll<HTMLElement>('a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled)')];
        if (!items.length) return;
        const [head, tail] = [items[0]!, items[items.length - 1]!];
        if (e.shiftKey && document.activeElement === head) { e.preventDefault(); tail.focus(); }
        else if (!e.shiftKey && document.activeElement === tail) { e.preventDefault(); head.focus(); }
      }
    };
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('keydown', onKey);
      previous?.focus?.();
    };
  }, []);

  return createPortal(
    <div className={variant === 'drawer' ? 'backdrop' : 'backdrop center'} onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <div ref={panel} tabIndex={-1} role="dialog" aria-modal="true" aria-labelledby={id} className={variant === 'drawer' ? 'drawer' : variant === 'wide' ? 'dialog wide' : 'dialog'}>
        <div className="dialog-head">
          <h2 id={id}>{title}</h2>
          <button type="button" className="icon-btn" aria-label={t('common.close', 'Close')} data-close onClick={onClose}>✕</button>
        </div>
        <div className="dialog-body">{children}</div>
        {footer && <div className="dialog-foot">{footer}</div>}
      </div>
    </div>,
    document.body,
  );
}

/** A small spinning ring. Decorative: pair it with text or an aria-live status. */
export function Spinner({ size = 16 }: { size?: number }) {
  return <span className="spinner" style={{ width: size, height: size }} aria-hidden="true" />;
}

/**
  Search input. While the person is typing (before the debounced search fires) or while results load, the magnifier
  turns into a spinner, so it is clear the list is about to change.
*/
export function SearchBox({ value, onChange, placeholder, label, busy = false }: { value: string; onChange: (v: string) => void; placeholder: string; label: string; busy?: boolean }) {
  const t = useT();
  const [typing, setTyping] = useState(false);
  useEffect(() => {
    if (!typing) return;
    const t = setTimeout(() => setTyping(false), 400);
    return () => clearTimeout(t);
  }, [typing, value]);
  const loading = busy || typing;
  return (
    <label className={loading ? 'search busy' : 'search'}>
      {loading
        ? <Spinner />
        : <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="m20 20-3.5-3.5" /></svg>}
      <input type="search" value={value} placeholder={placeholder} aria-label={label} aria-busy={loading} onChange={(e) => { setTyping(true); onChange(e.target.value); }} />
      <span className="sr-only" aria-live="polite">{busy ? t('common.searching', 'Searching') : ''}</span>
    </label>
  );
}

export function Pager({ page, pageSize, total, onPage, busy = false }: { page: number; pageSize: number; total: number; onPage: (p: number) => void; busy?: boolean }) {
  const t = useT();
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1;
  const to = Math.min(total, page * pageSize);
  return (
    <div className={busy ? 'pager busy' : 'pager'}>
      <span>{total === 0 ? t('pager.none', 'No items') : t('pager.showing', 'Showing {{from}} to {{to}} of {{total}}', { from, to, total })}</span>
      <div className="actions">
        <button type="button" className="btn small" disabled={page <= 1} onClick={() => onPage(page - 1)}>{t('common.previous', 'Previous')}</button>
        <span className="pager-page" aria-live="polite">{busy && <Spinner size={14} />}{busy ? t('pager.loading', 'Loading page {{page}}…', { page }) : t('pager.page', 'Page {{page}} of {{pages}}', { page, pages })}</span>
        <button type="button" className="btn small" disabled={page >= pages} onClick={() => onPage(page + 1)}>{t('common.next', 'Next')}</button>
      </div>
    </div>
  );
}

export function useDebounced<T>(value: T, ms = 300): T {
  const [state, setState] = useState(value);
  useEffect(() => {
    const t = window.setTimeout(() => setState(value), ms);
    return () => window.clearTimeout(t);
  }, [value, ms, setState]);
  return state;
}

export function timeAgo(iso: string | null | undefined): string {
  if (!iso) return '';
  const s = Math.round((Date.now() - new Date(iso.endsWith('Z') || iso.includes('+') ? iso : iso + 'Z').getTime()) / 1000);
  if (s < 60) return i18n.t('time.justNow', 'just now');
  if (s < 3600) return s < 120 ? i18n.t('time.minuteAgo', '1 minute ago') : i18n.t('time.minutesAgo', '{{n}} minutes ago', { n: Math.floor(s / 60) });
  if (s < 86400) return s < 7200 ? i18n.t('time.hourAgo', '1 hour ago') : i18n.t('time.hoursAgo', '{{n}} hours ago', { n: Math.floor(s / 3600) });
  return new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleDateString();
}
