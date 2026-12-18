import { useState } from 'react';
import type { FieldCondition, FieldRules, FormDefinition, FormField, LookupListSummary } from '../api/types';
import { CODE_PATTERN, codeFromLabel, isIndexable, isNumeric, isText, orderedSections, typeName, uniqueCode, usesLookup } from './definition';

interface Props {
  field: FormField | null;
  definition: FormDefinition;
  isPublished: boolean;
  lists: LookupListSummary[];
  readOnly: boolean;
  problems?: string[];
  onChange: (patch: Partial<FormField>) => void;
}

const num = (v: string) => (v.trim() === '' || Number.isNaN(Number(v)) ? null : Number(v));

/** The right-hand panel: every setting of the selected field. */
export function FieldSettings({ field, definition, isPublished, lists, readOnly, problems, onChange }: Props) {
  const [codeDraft, setCodeDraft] = useState(field?.code ?? '');

  if (!field) {
    return (
      <section className="settings" aria-label="Field settings">
        <h2>Field settings</h2>
        <p className="help">Select a field on the form to change its label, rules and conditions.</p>
      </section>
    );
  }

  const otherCodes = definition.fields.filter((f) => f.code !== field.code).map((f) => f.code);
  const codeError = !CODE_PATTERN.test(codeDraft)
    ? 'Start with a letter; use letters, digits and underscores (at most 50).'
    : otherCodes.some((c) => c.toLowerCase() === codeDraft.toLowerCase())
      ? 'Another field already uses this code.'
      : null;
  const rules = field.rules ?? {};
  const setRule = (patch: Partial<FieldRules>) => onChange({ rules: { ...rules, ...patch } });
  const others = definition.fields.filter((f) => f.code !== field.code && !f.hidden);
  const disabled = readOnly;

  function setLabel(label: string) {
    // New fields follow their label until the code is edited by hand.
    const autoCode = !isPublished && field!.code === uniqueCode(codeFromLabel(field!.label), otherCodes);
    if (autoCode) {
      const next = uniqueCode(codeFromLabel(label) || 'Field', otherCodes);
      setCodeDraft(next);
      onChange({ label, code: next });
    } else {
      onChange({ label });
    }
  }

  return (
    <section className="settings" aria-label="Field settings">
      <h2>Field settings · {field.label}</h2>
      {problems?.length ? (
        <div className="alert" role="alert"><ul style={{ margin: 0 }}>{problems.map((p, i) => <li key={i}>{p}</li>)}</ul></div>
      ) : null}

      <label className="field"><span className="label">Label</span>
        <input className="input" value={field.label} maxLength={200} disabled={disabled} onChange={(e) => setLabel(e.target.value)} />
      </label>

      <label className="field"><span className="label">Code</span>
        <input
          className="input mono"
          value={codeDraft}
          maxLength={50}
          disabled={disabled || isPublished}
          aria-invalid={!!codeError}
          onChange={(e) => {
            const v = e.target.value.trim();
            setCodeDraft(v);
            const ok = CODE_PATTERN.test(v) && !otherCodes.some((c) => c.toLowerCase() === v.toLowerCase());
            if (ok) onChange({ code: v });
          }}
        />
        {codeError && !isPublished ? <span className="error-text">{codeError}</span> : (
          <span className="help">{isPublished ? 'Published codes are fixed, so stored records keep their values.' : 'The key used in records and the API.'}</span>
        )}
      </label>

      <div className="row2">
        <label className="field"><span className="label">Type</span>
          <input className="input" value={typeName(field.type)} disabled readOnly />
        </label>
        <label className="field"><span className="label">Section</span>
          <select className="select" value={field.section ?? ''} disabled={disabled} onChange={(e) => onChange({ section: e.target.value || null })}>
            {orderedSections(definition).map((s) => <option key={s.code} value={s.code}>{s.title}</option>)}
            {!field.section && <option value="">No section</option>}
          </select>
        </label>
      </div>

      <div className="checks">
        <label className="check"><input type="checkbox" checked={!!field.required} disabled={disabled || !!field.hidden} onChange={(e) => onChange({ required: e.target.checked })} />Required</label>
        <label className="check" title={isIndexable(field.type) ? undefined : 'Not available for this type'}>
          <input type="checkbox" checked={!!field.unique} disabled={disabled || !isIndexable(field.type)} onChange={(e) => onChange({ unique: e.target.checked })} />Unique across records
        </label>
        <label className="check" title={isIndexable(field.type) ? undefined : 'Not available for this type'}>
          <input type="checkbox" checked={!!field.searchable} disabled={disabled || !isIndexable(field.type)} onChange={(e) => onChange({ searchable: e.target.checked })} />Searchable
        </label>
        {isPublished && (
          <label className="check"><input type="checkbox" checked={!!field.hidden} disabled={disabled} onChange={(e) => onChange({ hidden: e.target.checked, required: e.target.checked ? false : field.required })} />Hidden (retired)</label>
        )}
      </div>

      {usesLookup(field.type) && (
        <label className="field"><span className="label">Dropdown list</span>
          <select className="select" value={field.lookupList ?? ''} disabled={disabled} aria-invalid={!field.lookupList} onChange={(e) => onChange({ lookupList: e.target.value || null })}>
            <option value="">Choose a list…</option>
            {lists.some((l) => l.isSystem) && (
              <optgroup label="Master data (shared by every module)">
                {lists.filter((l) => l.isSystem).map((l) => <option key={l.code} value={l.code}>{l.name} ({l.itemCount.toLocaleString()} active)</option>)}
              </optgroup>
            )}
            <optgroup label="Dropdown lists">
              {lists.filter((l) => !l.isSystem).map((l) => <option key={l.code} value={l.code}>{l.name} ({l.code})</option>)}
            </optgroup>
          </select>
          <span className="help">Master data (locations, departments, asset categories) always shows the live master. Manage other lists under Dropdown lists.</span>
        </label>
      )}

      <div className="field">
        <span className="overline">Rules</span>
        {isText(field.type) && (
          <div className="row2">
            <label className="field"><span className="label">Min length</span>
              <input className="input" type="number" min={0} value={rules.minLength ?? ''} disabled={disabled} onChange={(e) => setRule({ minLength: num(e.target.value) })} />
            </label>
            <label className="field"><span className="label">Max length</span>
              <input className="input" type="number" min={1} max={field.type === 'textarea' ? 4000 : 400} value={rules.maxLength ?? ''} disabled={disabled} onChange={(e) => setRule({ maxLength: num(e.target.value) })} />
            </label>
          </div>
        )}
        {(field.type === 'text' || field.type === 'phone') && (
          <>
            <label className="field"><span className="label">Pattern (regular expression)</span>
              <input className="input mono" value={rules.pattern ?? ''} maxLength={500} disabled={disabled} placeholder="^[A-Z0-9-]+$" onChange={(e) => setRule({ pattern: e.target.value || null })} />
            </label>
            {rules.pattern && (
              <label className="field"><span className="label">Message when the pattern does not match</span>
                <input className="input" value={rules.patternMessage ?? ''} maxLength={200} disabled={disabled} onChange={(e) => setRule({ patternMessage: e.target.value || null })} />
              </label>
            )}
          </>
        )}
        {isNumeric(field.type) && (
          <div className="row2">
            <label className="field"><span className="label">Minimum</span>
              <input className="input" type="number" step="any" value={rules.min ?? ''} disabled={disabled} onChange={(e) => setRule({ min: num(e.target.value) })} />
            </label>
            <label className="field"><span className="label">Maximum</span>
              <input className="input" type="number" step="any" value={rules.max ?? ''} disabled={disabled} onChange={(e) => setRule({ max: num(e.target.value) })} />
            </label>
          </div>
        )}
        {field.type === 'date' && (
          <div className="row2">
            <label className="field"><span className="label">Earliest</span>
              <input className="input" type="date" value={rules.minDate ?? ''} disabled={disabled} onChange={(e) => setRule({ minDate: e.target.value || null })} />
            </label>
            <label className="field"><span className="label">Latest</span>
              <input className="input" type="date" value={rules.maxDate ?? ''} disabled={disabled} onChange={(e) => setRule({ maxDate: e.target.value || null })} />
            </label>
          </div>
        )}
        {field.type === 'multiselect' && (
          <label className="field"><span className="label">Most items</span>
            <input className="input" type="number" min={1} value={rules.maxItems ?? ''} disabled={disabled} onChange={(e) => setRule({ maxItems: num(e.target.value) })} />
          </label>
        )}
        {(field.type === 'boolean' || field.type === 'dropdown' || field.type === 'datetime') && <span className="help">No extra rules for this type.</span>}
      </div>

      <div className="field">
        <span className="overline">Text and default</span>
        {field.type !== 'boolean' && (
          <label className="field"><span className="label">Placeholder</span>
            <input className="input" value={field.placeholder ?? ''} maxLength={200} disabled={disabled} onChange={(e) => onChange({ placeholder: e.target.value || null })} />
          </label>
        )}
        <label className="field"><span className="label">Help text</span>
          <input className="input" value={field.helpText ?? ''} maxLength={500} disabled={disabled} onChange={(e) => onChange({ helpText: e.target.value || null })} />
        </label>
        <label className="field"><span className="label">Default value</span>
          <input className="input" value={field.defaultValue ?? ''} maxLength={400} disabled={disabled}
            placeholder={field.type === 'boolean' ? 'true or false' : field.type === 'date' ? 'YYYY-MM-DD' : usesLookup(field.type) ? 'Item code' : ''}
            onChange={(e) => onChange({ defaultValue: e.target.value || null })} />
        </label>
      </div>

      <div className="field">
        <span className="overline">Conditions</span>
        <ConditionEditor label="Show only when" value={field.visibleWhen} fields={others} disabled={disabled} onChange={(c) => onChange({ visibleWhen: c })} />
        <ConditionEditor label="Required when" value={field.requiredWhen} fields={others} disabled={disabled} onChange={(c) => onChange({ requiredWhen: c })} />
      </div>

      <p className="note">Published fields can be hidden but not removed, so older records still open.</p>
    </section>
  );
}

function ConditionEditor({ label, value, fields, disabled, onChange }: {
  label: string;
  value?: FieldCondition | null;
  fields: FormField[];
  disabled: boolean;
  onChange: (c: FieldCondition | null) => void;
}) {
  const [text, setText] = useState((value?.in ?? []).join(', '));
  const parse = (t: string) => t.split(',').map((s) => s.trim()).filter(Boolean);
  return (
    <div className="field" style={{ gap: 6 }}>
      <label className="field" style={{ gap: 6 }}>
        <span className="label">{label}</span>
        <select className="select" value={value?.field ?? ''} disabled={disabled}
          onChange={(e) => onChange(e.target.value ? { field: e.target.value, in: parse(text) } : null)}>
          <option value="">Always</option>
          {fields.map((f) => <option key={f.code} value={f.code}>{f.label}</option>)}
        </select>
      </label>
      {value?.field && (
        <input className="input" value={text} disabled={disabled} placeholder="is one of: value1, value2" aria-label={`${label}: values`}
          aria-invalid={parse(text).length === 0}
          onChange={(e) => { setText(e.target.value); onChange({ field: value.field, in: parse(e.target.value) }); }} />
      )}
    </div>
  );
}
