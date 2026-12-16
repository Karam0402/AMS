import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { Link } from 'react-router';
import { MASTER_HOME, MASTER_LISTS, useMaster, type MasterKind } from '../forms/masters';

export interface SelectItem {
  code: string;
  label: string;
  /** Shown under the label, e.g. the parent path "India / Delhi". */
  hint?: string | null;
  isActive?: boolean;
}

/** How many matches are drawn at once; typing narrows the rest. Keeps very large masters fast. */
const SHOWN = 80;

const norm = (s: string) => s.toLocaleLowerCase();

/** Items matching every word of the term in their label, code or parent path. Exported for tests. */
export function filterItems(items: SelectItem[], term: string): SelectItem[] {
  const words = norm(term).split(/\s+/).filter(Boolean);
  if (!words.length) return items;
  return items.filter((i) => {
    const text = norm(`${i.label} ${i.code} ${i.hint ?? ''}`);
    return words.every((w) => text.includes(w));
  });
}

interface BaseProps {
  items: SelectItem[] | undefined;
  loading?: boolean;
  disabled?: boolean;
  placeholder?: string;
  id?: string;
  invalid?: boolean;
  describedBy?: string;
  /** Codes that cannot be chosen (e.g. a node and its children when picking its parent). */
  exclude?: ReadonlySet<string>;
  /** Extra line at the foot of the list, e.g. where to maintain the master. */
  footer?: ReactNode;
}

interface SingleProps extends BaseProps {
  multiple?: false;
  value: string;
  onChange: (code: string) => void;
  /** Label of the empty choice ("All locations", "None"). Leave out to make a choice required. */
  emptyLabel?: string;
}

interface MultiProps extends BaseProps {
  multiple: true;
  value: string[];
  onChange: (codes: string[]) => void;
  emptyLabel?: undefined;
}

/**
 * A searchable dropdown: click to open, type to filter by name, code or parent path, arrows and Enter to choose.
 * Inactive items are not offered, but a saved inactive value still shows its name.
 */
export function SearchSelect(props: SingleProps | MultiProps) {
  const { items, loading, disabled, placeholder = 'Choose…', invalid, describedBy, exclude, footer } = props;
  const autoId = useId();
  const id = props.id ?? autoId;
  const listId = `${id}-list`;
  const [open, setOpen] = useState(false);
  const [term, setTerm] = useState('');
  const [active, setActive] = useState(0);
  const root = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);

  const byCode = useMemo(() => new Map((items ?? []).map((i) => [i.code, i])), [items]);
  const selected = props.multiple ? props.value : props.value ? [props.value] : [];
  const offered = useMemo(
    () => (items ?? []).filter((i) => i.isActive !== false && !exclude?.has(i.code)),
    [items, exclude],
  );
  const matches = useMemo(() => filterItems(offered, term), [offered, term]);
  const withEmpty = !props.multiple && props.emptyLabel !== undefined && !term;
  const rows: (SelectItem | null)[] = [...(withEmpty ? [null] : []), ...matches.slice(0, SHOWN)];

  useEffect(() => {
    if (!open) return;
    const onDown = (e: MouseEvent) => {
      if (root.current && !root.current.contains(e.target as Node)) close();
    };
    document.addEventListener('mousedown', onDown);
    return () => document.removeEventListener('mousedown', onDown);
  }, [open]);

  useEffect(() => {
    if (!open) return;
    document.getElementById(`${id}-opt-${active}`)?.scrollIntoView({ block: 'nearest' });
  }, [active, open, id]);

  function close() {
    setOpen(false);
    setTerm('');
  }

  function openList() {
    if (disabled) return;
    setOpen(true);
    const at = props.multiple ? -1 : rows.findIndex((r) => (r?.code ?? '') === props.value);
    setActive(Math.max(0, at));
  }

  function choose(item: SelectItem | null) {
    if (props.multiple) {
      if (!item) return;
      props.onChange(props.value.includes(item.code) ? props.value.filter((c) => c !== item.code) : [...props.value, item.code]);
      setTerm('');
      input.current?.focus();
    } else {
      props.onChange(item?.code ?? '');
      close();
    }
  }

  function onKey(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      if (!open) return openList();
      setActive((a) => Math.min(Math.max(a + (e.key === 'ArrowDown' ? 1 : -1), 0), Math.max(rows.length - 1, 0)));
    } else if (e.key === 'Enter') {
      if (open && rows.length) {
        e.preventDefault();
        choose(rows[Math.min(active, rows.length - 1)] ?? null);
      }
    } else if (e.key === 'Escape') {
      if (open) {
        e.preventDefault();
        close();
      }
    } else if (e.key === 'Backspace' && props.multiple && !term && props.value.length) {
      props.onChange(props.value.slice(0, -1));
    } else if (e.key === 'Tab') {
      close();
    }
  }

  const label = (code: string) => byCode.get(code)?.label ?? code;
  const shownText = open ? term : props.multiple ? '' : props.value ? label(props.value) : '';

  return (
    <div className={`ss${open ? ' open' : ''}${disabled ? ' disabled' : ''}`} ref={root}>
      <div className="ss-box input" aria-invalid={invalid || undefined} onMouseDown={(e) => { if (e.target !== input.current) { e.preventDefault(); input.current?.focus(); } openList(); }}>
        {props.multiple && selected.map((c) => (
          <span key={c} className="ss-chip">
            {label(c)}
            {!disabled && <button type="button" aria-label={`Remove ${label(c)}`} onMouseDown={(e) => e.stopPropagation()} onClick={() => props.onChange(props.value.filter((v) => v !== c))}>×</button>}
          </span>
        ))}
        <input
          ref={input}
          id={id}
          className="ss-input"
          role="combobox"
          aria-expanded={open}
          aria-controls={listId}
          aria-autocomplete="list"
          aria-activedescendant={open && rows.length ? `${id}-opt-${active}` : undefined}
          aria-describedby={describedBy}
          aria-invalid={invalid || undefined}
          disabled={disabled}
          autoComplete="off"
          value={shownText}
          placeholder={open ? 'Type to search…' : selected.length ? '' : props.multiple ? placeholder : (props.emptyLabel ?? placeholder)}
          onFocus={openList}
          onChange={(e) => { setTerm(e.target.value); setActive(0); if (!open) setOpen(true); }}
          onKeyDown={onKey}
        />
        {!props.multiple && props.value && !open && byCode.get(props.value)?.hint && <span className="ss-hint-inline">{byCode.get(props.value)?.hint}</span>}
        <span className="ss-caret" aria-hidden="true">▾</span>
      </div>
      {open && (
        <div className="ss-pop">
          <ul id={listId} role="listbox" aria-multiselectable={props.multiple || undefined} className="ss-list">
            {loading && !items && <li className="ss-note">Loading…</li>}
            {rows.map((r, i) => {
              const isSel = r ? selected.includes(r.code) : !props.value;
              return (
                <li
                  key={r?.code ?? '∅'}
                  id={`${id}-opt-${i}`}
                  role="option"
                  aria-selected={isSel}
                  className={`ss-opt${i === active ? ' active' : ''}${isSel ? ' sel' : ''}`}
                  onMouseEnter={() => setActive(i)}
                  onMouseDown={(e) => { e.preventDefault(); choose(r); }}
                >
                  {r ? (
                    <>
                      <span className="ss-opt-main">
                        {props.multiple && <span className="ss-tick" aria-hidden="true">{isSel ? '☑' : '☐'}</span>}
                        <span className="ss-opt-label">{r.label}</span>
                        <span className="ss-opt-code">{r.code}</span>
                      </span>
                      {r.hint && <span className="ss-opt-hint">{r.hint}</span>}
                    </>
                  ) : <span className="ss-opt-label muted">{props.emptyLabel}</span>}
                </li>
              );
            })}
            {!loading && items && matches.length === 0 && <li className="ss-note">{term ? `Nothing matches “${term}”.` : 'The list is empty.'}</li>}
            {matches.length > SHOWN && <li className="ss-note">Showing {SHOWN} of {matches.length.toLocaleString()}. Type to narrow.</li>}
          </ul>
          {footer && <div className="ss-foot">{footer}</div>}
        </div>
      )}
    </div>
  );
}

const MASTER_NAMES: Record<MasterKind, string> = { locations: 'location', departments: 'department', categories: 'category' };

/** A searchable dropdown fed by one of the shared masters (locations, departments, asset categories). */
export function MasterSelect({ master, value, onChange, label, emptyLabel, required, disabled, exclude, id }: {
  master: MasterKind;
  value: string;
  onChange: (code: string) => void;
  label?: string;
  emptyLabel?: string;
  required?: boolean;
  disabled?: boolean;
  exclude?: ReadonlySet<string>;
  id?: string;
}) {
  const list = useMaster(master);
  const autoId = useId();
  const inputId = id ?? autoId;
  const home = MASTER_HOME[MASTER_LISTS[master]];
  const control = (
    <SearchSelect
      id={inputId}
      items={list.data}
      loading={list.isLoading}
      value={value}
      onChange={onChange}
      disabled={disabled}
      exclude={exclude}
      emptyLabel={required ? undefined : (emptyLabel ?? `No ${MASTER_NAMES[master]}`)}
      placeholder={`Choose a ${MASTER_NAMES[master]}`}
      footer={home && <>Maintained in <Link to={home.to}>{home.label}</Link></>}
    />
  );
  if (!label) return control;
  return (
    <div className="field">
      <label htmlFor={inputId}><span className="label">{label}</span>{required && <span className="req" aria-hidden="true">*</span>}</label>
      {control}
    </div>
  );
}
