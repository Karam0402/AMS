import type { ReactNode } from 'react';
import type { FormDefinition, FormField, RecordData } from '../api/types';
import { Link } from 'react-router';
import { SearchSelect, type SelectItem } from '../components/SearchSelect';
import { fieldsOf, isRequired, isVisible, orderedSections } from './definition';
import { MASTER_HOME, useLookupList } from './masters';

interface Props {
  definition: FormDefinition;
  data: RecordData;
  onChange: (data: RecordData) => void;
  errors?: Record<string, string>;
  lookups: Map<string, Map<string, string>>;
  readOnly?: boolean;
}

/** Renders a published form for data entry, following its sections, columns and conditions. */
export function RecordForm({ definition, data, onChange, errors = {}, lookups, readOnly }: Props) {
  const sections = orderedSections(definition);
  const groups: { key: string; title: string | null; columns: number; fields: FormField[] }[] = sections.map((s) => ({
    key: s.code,
    title: s.title,
    columns: s.columns,
    fields: fieldsOf(definition, s.code),
  }));
  const loose = fieldsOf(definition, null);
  if (loose.length) groups.unshift({ key: '', title: null, columns: 1, fields: loose });

  const set = (code: string, value: unknown) => onChange({ ...data, [code]: value });

  return (
    <>
      {groups.map((g) => {
        const visible = g.fields.filter((f) => isVisible(f, data));
        if (!visible.length) return null;
        return (
          <section key={g.key} className="rf-section" aria-label={g.title ?? 'Fields'}>
            {g.title && <h3>{g.title}</h3>}
            <div className="rf-grid" style={{ gridTemplateColumns: `repeat(${Math.min(g.columns, 2)}, minmax(0, 1fr))` }}>
              {visible.map((f) => (
                <FieldInput
                  key={f.code}
                  field={f}
                  value={data[f.code]}
                  required={isRequired(f, data)}
                  error={errors[f.code]}
                  items={f.lookupList ? lookups.get(f.lookupList) : undefined}
                  onChange={(v) => set(f.code, v)}
                  readOnly={readOnly}
                />
              ))}
            </div>
          </section>
        );
      })}
    </>
  );
}

interface FieldProps {
  field: FormField;
  value: unknown;
  required: boolean;
  error?: string;
  items?: Map<string, string>;
  onChange: (value: unknown) => void;
  readOnly?: boolean;
}

function FieldInput({ field, value, required, error, items, onChange, readOnly }: FieldProps) {
  const id = `f-${field.code}`;
  const describedBy = [field.helpText ? `${id}-help` : null, error ? `${id}-err` : null].filter(Boolean).join(' ') || undefined;
  const common = { id, 'aria-invalid': !!error, 'aria-describedby': describedBy, disabled: readOnly, 'aria-required': required };
  const text = value === undefined || value === null ? '' : String(value);
  const r = field.rules ?? {};
  // Dropdowns read the full list (with parent paths for master data); the parent's map is the fallback.
  const list = useLookupList(field.lookupList);
  const known = list.data ?? [...(items ?? new Map<string, string>())].map(([code, label]) => ({ code, label, isActive: true }));
  const saved = Array.isArray(value) ? value.map(String) : text ? [text] : [];
  const options: SelectItem[] = [...known, ...saved.filter((c) => !known.some((k) => k.code === c)).map((c) => ({ code: c, label: `${c} (no longer in the list)`, isActive: false }))];
  const home = field.lookupList ? MASTER_HOME[field.lookupList] : undefined;
  const masterFooter = home ? <>Maintained in <Link to={home.to}>{home.label}</Link></> : undefined;

  let control: ReactNode;
  switch (field.type) {
    case 'textarea':
      control = <textarea className="textarea" {...common} value={text} placeholder={field.placeholder ?? undefined} maxLength={r.maxLength ?? 4000} onChange={(e) => onChange(e.target.value)} />;
      break;
    case 'number':
    case 'decimal':
      control = (
        <input className="input" {...common} type="number" inputMode={field.type === 'number' ? 'numeric' : 'decimal'}
          step={field.type === 'number' ? 1 : 'any'} min={r.min ?? undefined} max={r.max ?? undefined}
          value={text} placeholder={field.placeholder ?? undefined} onChange={(e) => onChange(e.target.value)} />
      );
      break;
    case 'date':
      control = <input className="input" {...common} type="date" value={text.slice(0, 10)} min={r.minDate ?? undefined} max={r.maxDate ?? undefined} onChange={(e) => onChange(e.target.value)} />;
      break;
    case 'datetime':
      control = <input className="input" {...common} type="datetime-local" value={toLocalInput(text)} onChange={(e) => onChange(e.target.value)} />;
      break;
    case 'boolean':
      return (
        <div className="field">
          <label className="check">
            <input type="checkbox" {...common} checked={value === true || value === 'true'} onChange={(e) => onChange(e.target.checked)} />
            {field.label}
          </label>
          {field.helpText && <span id={`${id}-help`} className="help">{field.helpText}</span>}
          {error && <span id={`${id}-err`} className="error-text">{error}</span>}
        </div>
      );
    case 'dropdown':
      control = (
        <SearchSelect id={id} items={options} loading={list.isLoading} invalid={!!error} describedBy={describedBy} disabled={readOnly}
          value={text} onChange={(code) => onChange(code || null)} emptyLabel={required ? undefined : (field.placeholder ?? 'None')}
          placeholder={field.placeholder ?? 'Choose…'} footer={masterFooter} />
      );
      break;
    case 'multiselect': {
      const selected = Array.isArray(value) ? value.map(String) : [];
      control = (
        <SearchSelect multiple id={id} items={options} loading={list.isLoading} invalid={!!error} describedBy={describedBy} disabled={readOnly}
          value={selected} onChange={(codes) => onChange(codes)} placeholder={field.placeholder ?? 'Choose one or more…'} footer={masterFooter} />
      );
      break;
    }
    default:
      control = (
        <input className="input" {...common} type={field.type === 'email' ? 'email' : field.type === 'phone' ? 'tel' : 'text'}
          value={text} placeholder={field.placeholder ?? undefined} maxLength={r.maxLength ?? 400}
          list={r.allowedValues?.length ? `${id}-values` : undefined} onChange={(e) => onChange(e.target.value)} />
      );
  }

  return (
    <div className="field">
      <label htmlFor={id}><span className="label">{field.label}</span>{required && <span className="req" aria-hidden="true">*</span>}</label>
      {control}
      {r.allowedValues?.length ? <datalist id={`${id}-values`}>{r.allowedValues.map((v) => <option key={v} value={v} />)}</datalist> : null}
      {field.helpText && <span id={`${id}-help`} className="help">{field.helpText}</span>}
      {error && <span id={`${id}-err`} className="error-text">{error}</span>}
    </div>
  );
}

/** "2026-12-15T13:05:00Z" → "2026-12-15T18:35" in the browser's time zone, for datetime-local inputs. */
function toLocalInput(value: string): string {
  if (!value) return '';
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value)) return value;
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '';
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
