import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { Link } from 'react-router';
import { MASTER_HOME, MASTER_LISTS, SEARCH_TOP, isServerSearch, useLookupCodes, useLookupList, useLookupSearch, type MasterKind } from '../forms/masters';
import { useQuickAdd, type QuickAddPrefill } from './QuickAddContext';
import { useDebounced } from './ui';
import { useT } from '../i18n';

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
  /** Server search: called as the user types; items are then shown as given, not filtered here. */
  onTermChange?: (term: string) => void;
  /** Called when the list opens (to start loading a server-searched list). */
  onOpen?: () => void;
  /** Items used only to show the names of the current value(s), e.g. saved codes fetched by code. */
  known?: SelectItem[];
  /** Server search returned a full page: more matches exist. */
  more?: boolean;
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
  const t = useT();
  const { items, loading, disabled, placeholder = t('select.choose', 'Choose…'), invalid, describedBy, exclude, footer, onTermChange, onOpen, known, more } = props;
  const autoId = useId();
  const id = props.id ?? autoId;
  const listId = `${id}-list`;
  const [open, setOpen] = useState(false);
  const [term, setTerm] = useState('');
  const [active, setActive] = useState(0);
  const root = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);

  const byCode = useMemo(() => new Map([...(known ?? []), ...(items ?? [])].map((i) => [i.code, i])), [items, known]);
  const selected = props.multiple ? props.value : props.value ? [props.value] : [];
  const offered = useMemo(
    () => (items ?? []).filter((i) => i.isActive !== false && !exclude?.has(i.code)),
    [items, exclude],
  );
  const matches = useMemo(() => (onTermChange ? offered : filterItems(offered, term)), [offered, term, onTermChange]);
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
    changeTerm('');
  }

  function changeTerm(next: string) {
    setTerm(next);
    onTermChange?.(next);
  }

  function openList() {
    if (disabled) return;
    if (!open) onOpen?.();
    setOpen(true);
    const at = props.multiple ? -1 : rows.findIndex((r) => (r?.code ?? '') === props.value);
    setActive(Math.max(0, at));
  }

  function choose(item: SelectItem | null) {
    if (props.multiple) {
      if (!item) return;
      props.onChange(props.value.includes(item.code) ? props.value.filter((c) => c !== item.code) : [...props.value, item.code]);
      changeTerm('');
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
            {!disabled && <button type="button" aria-label={t('select.remove', 'Remove {{item}}', { item: label(c) })} onMouseDown={(e) => e.stopPropagation()} onClick={() => props.onChange(props.value.filter((v) => v !== c))}>×</button>}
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
          placeholder={open ? t('select.typeToSearch', 'Type to search…') : selected.length ? '' : props.multiple ? placeholder : (props.emptyLabel ?? placeholder)}
          onFocus={openList}
          onChange={(e) => { changeTerm(e.target.value); setActive(0); if (!open) { onOpen?.(); setOpen(true); } }}
          onKeyDown={onKey}
        />
        {!props.multiple && props.value && !open && byCode.get(props.value)?.hint && <span className="ss-hint-inline">{byCode.get(props.value)?.hint}</span>}
        <span className="ss-caret" aria-hidden="true">▾</span>
      </div>
      {open && (
        <div className="ss-pop">
          <ul id={listId} role="listbox" aria-multiselectable={props.multiple || undefined} className="ss-list">
            {loading && !items && <li className="ss-note">{onTermChange && term ? t('select.searching', 'Searching…') : t('common.loadingDots', 'Loading…')}</li>}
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
            {!loading && items && matches.length === 0 && <li className="ss-note">{term ? t('select.noMatch', 'Nothing matches “{{term}}”.', { term }) : t('select.empty', 'The list is empty.')}</li>}
            {matches.length > SHOWN && <li className="ss-note">{t('select.showingOf', 'Showing {{shown}} of {{total}}. Type to narrow.', { shown: SHOWN, total: matches.length.toLocaleString() })}</li>}
            {more && matches.length <= SHOWN && <li className="ss-note">{term ? t('select.firstMatches', 'Showing the first matches. Type more to narrow.') : t('select.topLevel', 'Showing the top level. Type a name or code to search everything.')}</li>}
          </ul>
          {footer && <div className="ss-foot">{footer}</div>}
        </div>
      )}
    </div>
  );
}

type LookupSelectProps =
  | (Omit<SingleProps, 'items' | 'loading' | 'onTermChange' | 'onOpen' | 'known' | 'more'> & { listCode: string | null | undefined })
  | (Omit<MultiProps, 'items' | 'loading' | 'onTermChange' | 'onOpen' | 'known' | 'more'> & { listCode: string | null | undefined });

/**
 * A searchable dropdown fed by a dropdown list. Small lists load once and filter in the browser; very large
 * ones (locations, departments) search on the server as you type and fetch only the saved value(s) by code.
 */
export function LookupSelect(props: LookupSelectProps) {
  const t = useT();
  const { listCode } = props;
  const remote = isServerSearch(listCode);
  const [opened, setOpened] = useState(false);
  const [term, setTerm] = useState('');
  const debounced = useDebounced(term.trim(), 250);
  const full = useLookupList(remote ? null : listCode);
  const found = useLookupSearch(remote ? listCode : null, debounced, opened);
  const selected = props.multiple ? props.value : props.value ? [props.value] : [];
  const saved = useLookupCodes(remote ? listCode : null, selected);
  const home = listCode ? MASTER_HOME[listCode] : undefined;
  const common = {
    items: remote ? (opened ? found.data : undefined) : full.data,
    loading: remote ? found.isFetching || (opened && !found.data) : full.isLoading,
    known: remote ? saved.data : undefined,
    onTermChange: remote ? setTerm : undefined,
    onOpen: remote ? () => setOpened(true) : undefined,
    more: remote && (found.data?.length ?? 0) >= SEARCH_TOP,
    footer: props.footer ?? (home && <>{t('select.maintainedIn', 'Maintained in')} <Link to={home.to}>{t('menu.ADM_MASTERS', 'Application Master')} › {t(`menu.${home.menu}`, home.label.split(' › ')[1] ?? home.label)}</Link></>),
  };
  return props.multiple ? <SearchSelect {...props} {...common} /> : <SearchSelect {...props} {...common} />;
}

/** The name of one record of a master, in the user's language: "Choose a location", "Add a new brand". */
const masterNoun = (t: ReturnType<typeof useT>, master: MasterKind): string => ({
  locations: t('master.noun.locations', 'location'), departments: t('master.noun.departments', 'department'), categories: t('master.noun.categories', 'category'),
  statuses: t('master.noun.statuses', 'status'), vendors: t('master.noun.vendors', 'vendor'), brands: t('master.noun.brands', 'brand'),
  models: t('master.noun.models', 'model'), conditions: t('master.noun.conditions', 'condition'),
})[master];

/** A searchable dropdown fed by one of the shared masters (locations, departments, asset categories). */
export function MasterSelect({ master, value, onChange, label, emptyLabel, required, disabled, exclude, id, canAdd, prefill }: {
  master: MasterKind;
  /** Shows a "+" that opens the master's "new" form in a popup and selects what was saved. For data entry, not filters. */
  canAdd?: boolean;
  prefill?: QuickAddPrefill;
  value: string;
  onChange: (code: string) => void;
  label?: string;
  emptyLabel?: string;
  required?: boolean;
  disabled?: boolean;
  exclude?: ReadonlySet<string>;
  id?: string;
}) {
  const t = useT();
  const autoId = useId();
  const inputId = id ?? autoId;
  const noun = masterNoun(t, master);
  const select = (
    <LookupSelect
      listCode={MASTER_LISTS[master]}
      id={inputId}
      value={value}
      onChange={onChange}
      disabled={disabled}
      exclude={exclude}
      emptyLabel={required ? undefined : (emptyLabel ?? t('select.noneOf', 'No {{noun}}', { noun }))}
      placeholder={t('select.chooseA', 'Choose a {{noun}}', { noun })}
    />
  );
  const control = canAdd && !disabled ? <QuickAddRow master={master} prefill={prefill} onAdded={onChange}>{select}</QuickAddRow> : select;
  if (!label) return control;
  return (
    <div className="field">
      <label htmlFor={inputId}><span className="label">{label}</span>{required && <span className="req" aria-hidden="true">*</span>}</label>
      {control}
    </div>
  );
}

/** The master a dropdown list belongs to (SYS_LOCATIONS → locations), if it is one of the shared master lists. */
export const masterOfList = (listCode: string | null | undefined): MasterKind | undefined =>
  (Object.keys(MASTER_LISTS) as MasterKind[]).find((k) => MASTER_LISTS[k] === listCode);

/**
 * A dropdown with a "+" beside it that opens the master's "new" form in a popup; what is saved is selected.
 * The "+" shows only to users who may add to that master.
 */
export function QuickAddRow({ master, prefill, onAdded, children }: { master: MasterKind; prefill?: QuickAddPrefill; onAdded: (code: string) => void; children: ReactNode }) {
  const t = useT();
  const quick = useQuickAdd();
  const [adding, setAdding] = useState(false);
  if (!quick?.canAdd(master)) return <>{children}</>;
  const noun = masterNoun(t, master);
  return (
    <div className="ms-add-row">
      {children}
      <button type="button" className="btn ms-add" title={t('select.addNew', 'Add a new {{noun}}', { noun })} aria-label={t('select.addNew', 'Add a new {{noun}}', { noun })} onClick={() => setAdding(true)}>+</button>
      {adding && quick.render(master, prefill, onAdded, () => setAdding(false))}
    </div>
  );
}
