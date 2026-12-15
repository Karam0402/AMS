import type { FieldCondition, FieldTypeCode, FormDefinition, FormField, FormSection, RecordData } from '../api/types';

export interface FieldTypeMeta {
  code: FieldTypeCode;
  name: string;
  glyph: string;
}

/** The 11 field types, in palette order. Names match the server's field-type list. */
export const FIELD_TYPES: FieldTypeMeta[] = [
  { code: 'text', name: 'Text', glyph: 'Aa' },
  { code: 'textarea', name: 'Long text', glyph: '¶' },
  { code: 'number', name: 'Whole number', glyph: '12' },
  { code: 'decimal', name: 'Decimal', glyph: '1.5' },
  { code: 'date', name: 'Date', glyph: 'D' },
  { code: 'datetime', name: 'Date and time', glyph: 'DT' },
  { code: 'boolean', name: 'Yes / No', glyph: '✓' },
  { code: 'dropdown', name: 'Dropdown', glyph: '▾' },
  { code: 'multiselect', name: 'Multi-select', glyph: '☰' },
  { code: 'email', name: 'Email', glyph: '@' },
  { code: 'phone', name: 'Phone', glyph: '#' },
];

export const typeName = (code: string) => FIELD_TYPES.find((t) => t.code === code)?.name ?? code;

export const CODE_PATTERN = /^[A-Za-z][A-Za-z0-9_]{0,49}$/;
export const FORM_CODE_PATTERN = /^[A-Z][A-Z0-9_]{1,29}$/;

export const isText = (t: string) => t === 'text' || t === 'textarea' || t === 'email' || t === 'phone';
export const isNumeric = (t: string) => t === 'number' || t === 'decimal';
export const usesLookup = (t: string) => t === 'dropdown' || t === 'multiselect';
export const isIndexable = (t: string) => !(t === 'textarea' || t === 'multiselect' || t === 'boolean');

/** Turns a label into a field code: "Serial number" → "SerialNumber". */
export function codeFromLabel(label: string): string {
  const words = label.normalize('NFKD').replace(/[\u0300-\u036f]/g, '').replace(/[^A-Za-z0-9 ]+/g, ' ').trim().split(/\s+/).filter(Boolean);
  let code = words.map((w) => w[0]!.toUpperCase() + w.slice(1)).join('');
  if (!/^[A-Za-z]/.test(code)) code = 'F' + code;
  return code.slice(0, 50);
}

export function uniqueCode(wanted: string, taken: Iterable<string>): string {
  const used = new Set([...taken].map((c) => c.toLowerCase()));
  if (!used.has(wanted.toLowerCase())) return wanted;
  for (let i = 2; ; i++) {
    const candidate = `${wanted.slice(0, 48)}${i}`;
    if (!used.has(candidate.toLowerCase())) return candidate;
  }
}

/** Sections in display order; a definition with no sections gets one implicit "General" section. */
export function orderedSections(def: FormDefinition): FormSection[] {
  return [...def.sections].sort((a, b) => a.sortOrder - b.sortOrder);
}

export function fieldsOf(def: FormDefinition, section: string | null): FormField[] {
  return def.fields
    .filter((f) => (f.section ?? null) === section)
    .sort((a, b) => a.sortOrder - b.sortOrder);
}

/** Rewrites sortOrder to 10, 20, 30… in each section, keeping the given order. */
function renumber(def: FormDefinition): FormDefinition {
  const sections = orderedSections(def).map((s, i) => ({ ...s, sortOrder: (i + 1) * 10 }));
  const byKey = new Map<string, FormField[]>();
  for (const f of def.fields) {
    const key = f.section ?? '';
    byKey.set(key, [...(byKey.get(key) ?? []), f]);
  }
  const fields: FormField[] = [];
  for (const list of byKey.values()) {
    list.sort((a, b) => a.sortOrder - b.sortOrder).forEach((f, i) => fields.push({ ...f, sortOrder: (i + 1) * 10 }));
  }
  return { sections, fields };
}

export function addSection(def: FormDefinition, title = 'New section'): { def: FormDefinition; code: string } {
  const code = uniqueCode(codeFromLabel(title) || 'Section', def.sections.map((s) => s.code));
  const sortOrder = Math.max(0, ...def.sections.map((s) => s.sortOrder)) + 10;
  return { def: renumber({ ...def, sections: [...def.sections, { code, title, columns: 2, sortOrder }] }), code };
}

export function updateSection(def: FormDefinition, code: string, patch: Partial<FormSection>): FormDefinition {
  return { ...def, sections: def.sections.map((s) => (s.code === code ? { ...s, ...patch } : s)) };
}

export function moveSection(def: FormDefinition, code: string, delta: -1 | 1): FormDefinition {
  const list = orderedSections(def);
  const i = list.findIndex((s) => s.code === code);
  const j = i + delta;
  if (i < 0 || j < 0 || j >= list.length) return def;
  [list[i], list[j]] = [list[j]!, list[i]!];
  return renumber({ ...def, sections: list.map((s, k) => ({ ...s, sortOrder: k })) });
}

/** Removes an empty section. Sections with fields must be emptied first, so no field is lost by accident. */
export function removeSection(def: FormDefinition, code: string): FormDefinition {
  if (def.fields.some((f) => f.section === code)) return def;
  return renumber({ ...def, sections: def.sections.filter((s) => s.code !== code) });
}

export function newField(def: FormDefinition, type: FieldTypeCode, section: string | null): FormField {
  const name = typeName(type);
  const code = uniqueCode(codeFromLabel(`New ${name}`), def.fields.map((f) => f.code));
  return { code, label: `New ${name.toLowerCase()}`, type, section, sortOrder: 0, required: false, unique: false, searchable: false };
}

/**
 * Puts a field in a section before another field (or at the end when before is null).
 * Works for new fields and for moving existing ones.
 */
export function placeField(def: FormDefinition, field: FormField, section: string | null, before: string | null): FormDefinition {
  const others = def.fields.filter((f) => f.code !== field.code);
  const target = others.filter((f) => (f.section ?? null) === section).sort((a, b) => a.sortOrder - b.sortOrder);
  const index = before === null ? target.length : Math.max(0, target.findIndex((f) => f.code === before));
  const placed = { ...field, section };
  target.splice(index === -1 ? target.length : index, 0, placed);
  const ordered = target.map((f, i) => ({ ...f, sortOrder: (i + 1) * 10 }));
  const rest = others.filter((f) => (f.section ?? null) !== section);
  return renumber({ ...def, fields: [...rest, ...ordered] });
}

export function moveField(def: FormDefinition, code: string, delta: -1 | 1): FormDefinition {
  const field = def.fields.find((f) => f.code === code);
  if (!field) return def;
  const list = fieldsOf(def, field.section ?? null);
  const i = list.findIndex((f) => f.code === code);
  const j = i + delta;
  if (j < 0 || j >= list.length) return def;
  [list[i], list[j]] = [list[j]!, list[i]!];
  const reordered = list.map((f, k) => ({ ...f, sortOrder: (k + 1) * 10 }));
  return renumber({ ...def, fields: [...def.fields.filter((f) => (f.section ?? null) !== (field.section ?? null)), ...reordered] });
}

/** Changes a field. A new code is carried into every condition that pointed at the old one. */
export function updateField(def: FormDefinition, code: string, patch: Partial<FormField>): FormDefinition {
  const renamed = patch.code !== undefined && patch.code !== code ? patch.code : null;
  const fix = (c?: FieldCondition | null) => (c && renamed && c.field === code ? { ...c, field: renamed } : c);
  return {
    ...def,
    fields: def.fields.map((f) => {
      const next = f.code === code ? { ...f, ...patch } : f;
      return renamed ? { ...next, visibleWhen: fix(next.visibleWhen), requiredWhen: fix(next.requiredWhen) } : next;
    }),
  };
}

export function removeField(def: FormDefinition, code: string): FormDefinition {
  const clear = (c?: FieldCondition | null) => (c?.field === code ? null : c);
  return renumber({
    ...def,
    fields: def.fields
      .filter((f) => f.code !== code)
      .map((f) => ({ ...f, visibleWhen: clear(f.visibleWhen), requiredWhen: clear(f.requiredWhen) })),
  });
}

/** Removes empty optional values so the saved JSON stays small and matches what the server returns. */
export function cleanDefinition(def: FormDefinition): FormDefinition {
  const blank = (v: unknown) => v === null || v === undefined || v === '' || (Array.isArray(v) && v.length === 0);
  const fields = def.fields.map((f) => {
    const out: Record<string, unknown> = {};
    for (const [k, v] of Object.entries(f)) {
      if (k === 'rules' && v && typeof v === 'object') {
        const rules = Object.fromEntries(Object.entries(v).filter(([, rv]) => !blank(rv)));
        if (Object.keys(rules).length) out.rules = rules;
      } else if ((k === 'visibleWhen' || k === 'requiredWhen') && v) {
        const c = v as FieldCondition;
        if (c.field && c.in.length) out[k] = c;
      } else if (!blank(v) && v !== false) {
        out[k] = v;
      }
    }
    return out as unknown as FormField;
  });
  return renumber({ sections: def.sections, fields });
}

// ---- Record entry -------------------------------------------------------------------------------

const asText = (v: unknown): string => (v === null || v === undefined ? '' : Array.isArray(v) ? v.join(',') : String(v));

/** Same rule as the server: the named field's value equals one of the listed values, compared as text, ignoring case. */
export function conditionMet(condition: FieldCondition | null | undefined, data: RecordData): boolean {
  if (!condition) return false;
  const value = asText(data[condition.field]).toLowerCase();
  return condition.in.some((v) => v.toLowerCase() === value);
}

export const isVisible = (f: FormField, data: RecordData) => !f.hidden && (!f.visibleWhen || conditionMet(f.visibleWhen, data));
export const isRequired = (f: FormField, data: RecordData) => !!f.required || conditionMet(f.requiredWhen, data);

/** Starting values for a new record, from each field's default. */
export function initialData(def: FormDefinition): RecordData {
  const data: RecordData = {};
  for (const f of def.fields) {
    if (f.hidden || f.defaultValue === null || f.defaultValue === undefined || f.defaultValue === '') continue;
    if (f.type === 'boolean') data[f.code] = f.defaultValue.toLowerCase() === 'true';
    else if (f.type === 'multiselect') data[f.code] = f.defaultValue.split(',').map((s) => s.trim()).filter(Boolean);
    else if (isNumeric(f.type) && f.defaultValue.trim() !== '' && !Number.isNaN(Number(f.defaultValue))) data[f.code] = Number(f.defaultValue);
    else data[f.code] = f.defaultValue;
  }
  return data;
}

/**
 * Builds the data object to send: only visible fields, empty values left out, numbers as numbers.
 * The server checks everything again; this only shapes the request.
 */
export function toPayload(def: FormDefinition, data: RecordData): RecordData {
  const out: RecordData = {};
  for (const f of def.fields) {
    if (!isVisible(f, data)) continue;
    const v = data[f.code];
    if (v === undefined || v === null || v === '' || (Array.isArray(v) && v.length === 0)) continue;
    if (isNumeric(f.type) && typeof v === 'string') {
      const n = Number(v.trim());
      out[f.code] = v.trim() !== '' && Number.isFinite(n) ? n : v;
    } else if (f.type === 'datetime' && typeof v === 'string' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(v)) {
      out[f.code] = new Date(v).toISOString();
    } else {
      out[f.code] = v;
    }
  }
  return out;
}

/** Quick checks before sending, so people see missing values at once. */
export function missingRequired(def: FormDefinition, data: RecordData): Record<string, string> {
  const errors: Record<string, string> = {};
  for (const f of def.fields) {
    if (!isVisible(f, data) || !isRequired(f, data)) continue;
    const v = data[f.code];
    const empty = v === undefined || v === null || (typeof v === 'string' && v.trim() === '') || (Array.isArray(v) && v.length === 0);
    if (empty && f.type !== 'boolean') errors[f.code] = `${f.label} is required.`;
  }
  return errors;
}

/** Shows a stored value in a table cell. */
export function displayValue(field: FormField | undefined, value: unknown, labels?: Map<string, string>): string {
  if (value === null || value === undefined || value === '') return '';
  if (field?.type === 'boolean') return value === true || value === 'true' ? 'Yes' : 'No';
  if (Array.isArray(value)) return value.map((v) => labels?.get(String(v)) ?? String(v)).join(', ');
  if (field?.type === 'dropdown') return labels?.get(String(value)) ?? String(value);
  if (field?.type === 'datetime' && typeof value === 'string') {
    const d = new Date(value);
    return Number.isNaN(d.getTime()) ? value : d.toLocaleString();
  }
  if (field?.type === 'decimal' && typeof value === 'number') return value.toLocaleString(undefined, { maximumFractionDigits: 6 });
  return String(value);
}
