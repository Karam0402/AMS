import { useEffect, useRef, type ReactNode } from 'react';

export interface TabItem<T extends string> {
  id: T;
  label: ReactNode;
  /** Shows a red dot: something on this tab still needs filling in or fixing. */
  flagged?: boolean;
}

/**
 * Accessible tabs: a row of buttons above the selected panel. The same look is used everywhere (asset form, masters,
 * settings, detail pages). `numbered` puts a step number in front of each label, for forms split into sections.
 */
export function Tabs<T extends string>({ tabs, value, onChange, label, numbered }: { tabs: TabItem<T>[]; value: T; onChange: (id: T) => void; label: string; numbered?: boolean }) {
  const row = useRef<HTMLDivElement>(null);
  // On a narrow screen the row scrolls sideways; keep the selected tab visible (Next can move it off-screen).
  useEffect(() => {
    const active = row.current?.querySelector<HTMLElement>('.tab.active');
    if (active && row.current && row.current.scrollWidth > row.current.clientWidth) active.scrollIntoView?.({ block: 'nearest', inline: 'nearest' });
  }, [value]);
  return (
    <div className="tabs" role="tablist" aria-label={label} ref={row}>
      {tabs.map((t, i) => (
        <button key={t.id} type="button" role="tab" aria-selected={t.id === value} className={t.id === value ? 'tab active' : 'tab'} onClick={() => onChange(t.id)}>
          {numbered && <span className="tab-n">{i + 1}</span>}
          {t.label}
          {t.flagged && <span className="tab-dot" title="Something to fill in or fix here" />}
        </button>
      ))}
    </div>
  );
}

/** Previous / Next buttons for a form split into tabs. */
export function TabSteps<T extends string>({ tabs, value, onChange }: { tabs: readonly { id: T }[]; value: T; onChange: (id: T) => void }) {
  const i = tabs.findIndex((t) => t.id === value);
  const prev = tabs[i - 1];
  const next = tabs[i + 1];
  return (
    <>
      <button type="button" className="btn" disabled={!prev} onClick={() => prev && onChange(prev.id)}>‹ Previous</button>
      <button type="button" className="btn" disabled={!next} onClick={() => next && onChange(next.id)}>Next ›</button>
    </>
  );
}
