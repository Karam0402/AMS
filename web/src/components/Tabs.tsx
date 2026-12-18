import { useEffect, useRef, type ReactNode } from 'react';
import { useT } from '../i18n';

export interface TabItem<T extends string> {
  id: T;
  label: ReactNode;
  /** Shows a red dot: something on this tab still needs filling in or fixing. */
  flagged?: boolean;
}

/**
 * Accessible tabs: a row of buttons above the selected panel. The same look is used everywhere (asset form, masters,
 * settings, detail pages). Tabs show their names only, with a red dot where something needs attention.
 */
export function Tabs<T extends string>({ tabs, value, onChange, label }: { tabs: TabItem<T>[]; value: T; onChange: (id: T) => void; label: string }) {
  const t = useT();
  const row = useRef<HTMLDivElement>(null);
  // On a narrow screen the row scrolls sideways; keep the selected tab visible (Next can move it off-screen).
  useEffect(() => {
    const active = row.current?.querySelector<HTMLElement>('.tab.active');
    if (active && row.current && row.current.scrollWidth > row.current.clientWidth) active.scrollIntoView?.({ block: 'nearest', inline: 'nearest' });
  }, [value]);
  return (
    <div className="tabs" role="tablist" aria-label={label} ref={row}>
      {tabs.map((tab) => (
        <button key={tab.id} type="button" role="tab" aria-selected={tab.id === value} className={tab.id === value ? 'tab active' : 'tab'} onClick={() => onChange(tab.id)}>
          {tab.label}
          {tab.flagged && <span className="tab-dot" title={t('tabs.flagged', 'Something to fill in or fix here')} />}
        </button>
      ))}
    </div>
  );
}

/** Previous / Next buttons for a form split into tabs. */
export function TabSteps<T extends string>({ tabs, value, onChange }: { tabs: readonly { id: T }[]; value: T; onChange: (id: T) => void }) {
  const t = useT();
  const i = tabs.findIndex((x) => x.id === value);
  const prev = tabs[i - 1];
  const next = tabs[i + 1];
  return (
    <>
      <button type="button" className="btn" disabled={!prev} onClick={() => prev && onChange(prev.id)}>‹ {t('common.previous', 'Previous')}</button>
      <button type="button" className="btn" disabled={!next} onClick={() => next && onChange(next.id)}>{t('common.next', 'Next')} ›</button>
    </>
  );
}
