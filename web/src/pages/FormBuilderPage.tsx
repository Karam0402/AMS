import { useEffect, useMemo, useRef, useState, type DragEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { api, ApiError } from '../api/client';
import type { FieldTypeCode, FormDefinition, FormDetails, FormField, FormVersionDefinition, LookupListSummary, RecordData } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Dialog, ErrorAlert, timeAgo } from '../components/ui';
import {
  FIELD_TYPES, addSection, cleanDefinition, fieldsOf, initialData, moveField, moveSection, newField, orderedSections,
  placeField, removeField, removeSection, typeName, updateField, updateSection,
} from '../forms/definition';
import { FieldSettings } from '../forms/FieldSettings';
import { RecordForm } from '../forms/RecordForm';
import { useLookups } from '../forms/useLookups';

const DRAG_TYPE = 'application/x-ams-type';
const DRAG_FIELD = 'application/x-ams-field';

interface Working {
  name: string;
  description: string;
  module: string;
  definition: FormDefinition;
  rowVersion: string | null;
  versionNo: number | null;
  savedAt: string | null;
}

/** Loads the draft, or starts one from the published version when there is no draft. */
async function loadWorking(code: string, details: FormDetails): Promise<{ working: Working; published: FormDefinition | null }> {
  const published = details.form.publishedVersionNo
    ? (await api.get<FormVersionDefinition>(`/configuration/forms/${code}/versions/${details.form.publishedVersionNo}`)).definition
    : null;
  try {
    if (!details.form.hasDraft) throw new ApiError(404, [{ code: 'NO_DRAFT', message: 'No draft.' }]);
    const draft = await api.get<FormVersionDefinition>(`/configuration/forms/${code}/draft`);
    const draftInfo = details.versions.find((v) => v.versionNo === draft.versionNo);
    return {
      published,
      working: {
        name: draft.formName, description: draft.formDescription ?? '', module: draft.module,
        definition: draft.definition, rowVersion: draft.rowVersion, versionNo: draft.versionNo, savedAt: draftInfo?.modifiedAt ?? null,
      },
    };
  } catch (e) {
    if (!(e instanceof ApiError) || e.code !== 'NO_DRAFT') throw e;
    return {
      published,
      working: {
        name: details.form.name, description: details.form.description ?? '', module: details.form.module,
        definition: published ?? { sections: [], fields: [] }, rowVersion: null, versionNo: null, savedAt: null,
      },
    };
  }
}

export function FormBuilderPage() {
  const { code = '' } = useParams();
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const canDesign = can('Configuration.Forms.Design');
  const canPublish = can('Configuration.Forms.Publish');

  const details = useQuery({
    queryKey: ['form', code],
    queryFn: () => api.get<FormDetails>(`/configuration/forms/${code}`),
  });
  const loaded = useQuery({
    queryKey: ['form-working', code, details.data?.form.modifiedAt],
    queryFn: () => loadWorking(code, details.data!),
    enabled: !!details.data,
    staleTime: Infinity,
  });
  const lists = useQuery({
    queryKey: ['lookups'],
    queryFn: () => api.get<LookupListSummary[]>('/configuration/lookups'),
  });

  const [working, setWorking] = useState<Working | null>(null);
  const [dirty, setDirty] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const [selKey, setSelKey] = useState(0);
  const select = (c: string | null) => { setSelected(c); setSelKey((k) => k + 1); };
  const [preview, setPreview] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [problems, setProblems] = useState<{ error: unknown; byField: Map<string, string[]> } | null>(null);
  const dropTarget = useDropTarget();

  // Take the server copy only when a fresh one arrives, never over unsaved edits.
  const applied = useRef<unknown>(null);
  useEffect(() => {
    if (loaded.data && loaded.data !== applied.current && !dirty) {
      applied.current = loaded.data;
      setWorking(loaded.data.working);
      setSelected((s) => s ?? orderedFirstField(loaded.data.working.definition));
    }
  }, [loaded.data, dirty]);

  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  const published = loaded.data?.published ?? null;
  const publishedCodes = useMemo(() => new Set(published?.fields.map((f) => f.code) ?? []), [published]);

  function edit(next: FormDefinition | ((d: FormDefinition) => FormDefinition)) {
    setWorking((w) => (w ? { ...w, definition: typeof next === 'function' ? next(w.definition) : next } : w));
    setDirty(true);
    setNotice(null);
  }

  /** Maps server errors such as "fields[3].lookupList" back to the field code they belong to. */
  function capture(error: unknown, sent: FormDefinition) {
    const byField = new Map<string, string[]>();
    if (error instanceof ApiError) {
      for (const e of error.errors) {
        const m = /fields\[(\d+)\]/i.exec(e.field ?? '');
        const f = m ? sent.fields[Number(m[1])] : undefined;
        if (f) byField.set(f.code, [...(byField.get(f.code) ?? []), e.message]);
      }
    }
    setProblems({ error, byField });
  }

  const save = useMutation({
    mutationFn: async () => {
      const w = working!;
      const definition = cleanDefinition(w.definition);
      try {
        const saved = await api.put<{ versionNo: number; rowVersion: string }>(`/configuration/forms/${code}/draft`, {
          name: w.name.trim(), description: w.description.trim() || null, module: w.module.trim() || null, definition, rowVersion: w.rowVersion,
        });
        return { saved, definition };
      } catch (e) {
        capture(e, definition);
        throw e;
      }
    },
    onSuccess: ({ saved }) => {
      setWorking((w) => (w ? { ...w, rowVersion: saved.rowVersion, versionNo: saved.versionNo, savedAt: new Date().toISOString() } : w));
      setDirty(false);
      setProblems(null);
      setNotice(`Draft v${saved.versionNo} saved.`);
      void queryClient.invalidateQueries({ queryKey: ['forms'] });
    },
  });

  const publish = useMutation({
    mutationFn: async () => {
      let rowVersion = working!.rowVersion;
      let definition = cleanDefinition(working!.definition);
      if (dirty || rowVersion === null) {
        const r = await save.mutateAsync();
        rowVersion = r.saved.rowVersion;
        definition = r.definition;
      }
      try {
        return await api.post<{ versionNo: number }>(`/configuration/forms/${code}/publish`, { rowVersion });
      } catch (e) {
        capture(e, definition);
        throw e;
      }
    },
    onSuccess: async (result) => {
      setProblems(null);
      setDirty(false);
      setWorking(null);
      setNotice(`Version ${result.versionNo} is published. New records use it from now on.`);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['form', code] }),
        queryClient.invalidateQueries({ queryKey: ['form-working', code] }),
        queryClient.invalidateQueries({ queryKey: ['forms'] }),
        queryClient.invalidateQueries({ queryKey: ['definition', code] }),
      ]);
    },
  });

  const error = details.error ?? loaded.error;
  if (error) return <><Crumbs code={code} /><ErrorAlert error={error} /></>;
  if (!working || !details.data) return <div className="empty">Loading the form…</div>;

  const def = working.definition;
  const sections = orderedSections(def);
  const loose = fieldsOf(def, null);
  const field = def.fields.find((f) => f.code === selected) ?? null;
  const form = details.data.form;
  const busy = save.isPending || publish.isPending;
  const draftLabel = working.versionNo ? `Draft v${working.versionNo}` : 'New draft';

  // ---- drag and drop -------------------------------------------------------------------------
  function allow(e: DragEvent) {
    if (!canDesign) return;
    if (e.dataTransfer.types.includes(DRAG_TYPE) || e.dataTransfer.types.includes(DRAG_FIELD)) {
      e.preventDefault();
      e.dataTransfer.dropEffect = e.dataTransfer.types.includes(DRAG_FIELD) ? 'move' : 'copy';
    }
  }
  function drop(e: DragEvent, section: string | null, before: string | null) {
    e.preventDefault();
    e.stopPropagation();
    dropTarget.clear();
    const type = e.dataTransfer.getData(DRAG_TYPE) as FieldTypeCode;
    const moving = e.dataTransfer.getData(DRAG_FIELD);
    if (type) {
      const f = newField(def, type, section);
      edit(placeField(def, f, section, before));
      select(f.code);
    } else if (moving && moving !== before) {
      const f = def.fields.find((x) => x.code === moving);
      if (f) edit(placeField(def, f, section, before));
    }
  }
  function dropNewSection(e: DragEvent) {
    e.preventDefault();
    dropTarget.clear();
    const { def: withSection, code: sectionCode } = addSection(def);
    const type = e.dataTransfer.getData(DRAG_TYPE) as FieldTypeCode;
    const moving = e.dataTransfer.getData(DRAG_FIELD);
    const f = type ? newField(withSection, type, sectionCode) : withSection.fields.find((x) => x.code === moving);
    if (!f) return;
    edit(placeField(withSection, f, sectionCode, null));
    select(f.code);
  }

  /** Clicking a palette item adds the field after the selected one, or at the end of the last section. */
  function addByClick(type: FieldTypeCode) {
    const section = field ? field.section ?? null : sections.at(-1)?.code ?? null;
    let base = def;
    let target = section;
    if (!sections.length && !loose.length) {
      const r = addSection(def, 'General');
      base = r.def;
      target = r.code;
    }
    const f = newField(base, type, target);
    const list = fieldsOf(base, target);
    const after = field ? list.findIndex((x) => x.code === field.code) : -1;
    const before = after >= 0 ? list[after + 1]?.code ?? null : null;
    edit(placeField(base, f, target, before));
    select(f.code);
  }

  function deleteField(f: FormField) {
    if (publishedCodes.has(f.code)) {
      edit(updateField(def, f.code, { hidden: true, required: false }));
      return;
    }
    edit(removeField(def, f.code));
    select(null);
  }

  const renderCards = (list: FormField[], section: string | null) =>
    list.map((f, i) => {
      const isPublished = publishedCodes.has(f.code);
      const flags = [
        f.required && 'Required', f.unique && 'Unique', f.searchable && 'Searchable', f.lookupList && `List ${f.lookupList}`,
        f.visibleWhen && `Shown when ${f.visibleWhen.field}`, f.requiredWhen && `Required when ${f.requiredWhen.field}`, f.hidden && 'Hidden',
      ].filter(Boolean);
      const hasProblem = problems?.byField.has(f.code);
      return (
        <div
          key={f.code}
          className={['card', selected === f.code && 'selected', f.hidden && 'hidden-field', dropTarget.is(f.code) && 'drop-before'].filter(Boolean).join(' ')}
          style={hasProblem ? { borderColor: 'var(--danger)' } : undefined}
          draggable={canDesign}
          onDragStart={(e) => { e.dataTransfer.setData(DRAG_FIELD, f.code); e.dataTransfer.effectAllowed = 'move'; }}
          onDragOver={(e) => { allow(e); dropTarget.set(f.code); }}
          onDragLeave={() => dropTarget.clear()}
          onDrop={(e) => drop(e, section, f.code)}
          onClick={() => select(f.code)}
        >
          <button type="button" className="sr-only" onClick={() => select(f.code)}>Select {f.label}</button>
          <span className="card-top">{f.label}<span className="card-type">{typeName(f.type)}</span></span>
          <span className="card-input" aria-hidden="true" />
          <span className="card-flags">{flags.join(' · ')}{hasProblem && <span style={{ color: 'var(--danger)' }}>Needs attention</span>}</span>
          {canDesign && (
            <span className="card-tools" onClick={(e) => e.stopPropagation()}>
              <button type="button" className="icon-btn" aria-label={`Move ${f.label} earlier`} disabled={i === 0} onClick={() => edit(moveField(def, f.code, -1))}>↑</button>
              <button type="button" className="icon-btn" aria-label={`Move ${f.label} later`} disabled={i === list.length - 1} onClick={() => edit(moveField(def, f.code, 1))}>↓</button>
              {!(isPublished && f.hidden) && (
                <button type="button" className="icon-btn" aria-label={isPublished ? `Hide ${f.label}` : `Delete ${f.label}`} title={isPublished ? 'Hide (published fields are kept)' : 'Delete'} onClick={() => deleteField(f)}>
                  {isPublished ? '⊘' : '🗑'}
                </button>
              )}
            </span>
          )}
        </div>
      );
    });

  return (
    <>
      <div className="page-head">
        <div>
          <Crumbs code={code} />
          <div className="title-row">
            <h1 className="page-title">{working.name || form.name}</h1>
            {(working.versionNo || dirty) && <span className="chip draft">{dirty ? `${draftLabel} · unsaved` : draftLabel}</span>}
            {form.publishedVersionNo ? <span className="chip published">Published v{form.publishedVersionNo}</span> : <span className="chip neutral">Not published</span>}
          </div>
          <p className="sub">Module: {working.module || '—'}{working.savedAt && ` · Saved ${timeAgo(working.savedAt)}`}</p>
        </div>
        <div className="actions">
          {form.publishedVersionNo && <Link to={`/records/${code}`} className="btn">Records</Link>}
          <button type="button" className="btn" onClick={() => setPreview(true)}>Preview</button>
          {canDesign && <button type="button" className="btn" disabled={busy || !dirty} onClick={() => save.mutate()}>{save.isPending && !publish.isPending ? 'Saving…' : 'Save draft'}</button>}
          {canPublish && canDesign && (
            <button type="button" className="btn primary" disabled={busy || (!dirty && !working.versionNo)} onClick={() => publish.mutate()}>
              {publish.isPending ? 'Publishing…' : `Publish v${working.versionNo ?? (form.publishedVersionNo ?? 0) + 1}`}
            </button>
          )}
        </div>
      </div>

      {notice && <div className="success" role="status">{notice}</div>}
      {problems && <ErrorAlert error={problems.error} title={problems.error instanceof ApiError && problems.error.status === 409 ? undefined : 'The form could not be saved. Please fix these problems:'} />}

      <div className="builder">
        {canDesign && (
          <section className="palette" aria-label="Field types">
            <h2>Add a field</h2>
            <p className="help" style={{ margin: '0 0 6px' }}>Drag onto the form, or click to add after the selected field.</p>
            {FIELD_TYPES.map((t) => (
              <button
                key={t.code}
                type="button"
                className="palette-item"
                draggable
                onDragStart={(e) => { e.dataTransfer.setData(DRAG_TYPE, t.code); e.dataTransfer.effectAllowed = 'copy'; }}
                onClick={() => addByClick(t.code)}
              >
                <span className="glyph" aria-hidden="true">{t.glyph}</span>{t.name}
              </button>
            ))}
          </section>
        )}

        <section className="canvas" aria-label="Form layout">
          <div className="panel" style={{ display: 'grid', gridTemplateColumns: 'minmax(0,2fr) minmax(0,1fr)', gap: 12 }}>
            <label className="field"><span className="label">Form name</span>
              <input className="input" value={working.name} disabled={!canDesign} maxLength={200} onChange={(e) => { setWorking({ ...working, name: e.target.value }); setDirty(true); }} />
            </label>
            <label className="field"><span className="label">Module</span>
              <input className="input" value={working.module} disabled={!canDesign} maxLength={50} onChange={(e) => { setWorking({ ...working, module: e.target.value }); setDirty(true); }} />
            </label>
          </div>

          {loose.length > 0 && (
            <div className="panel section">
              <div className="section-head"><h2 className="panel-title">Fields outside a section</h2></div>
              <div className="grid" style={{ gridTemplateColumns: 'repeat(2, minmax(0, 1fr))' }} onDragOver={allow}>
                {renderCards(loose, null)}
              </div>
            </div>
          )}

          {sections.map((s, si) => {
            const list = fieldsOf(def, s.code);
            return (
              <div key={s.code} className="panel section">
                <div className="section-head">
                  <input
                    className="section-title-input"
                    aria-label="Section title"
                    value={s.title}
                    disabled={!canDesign}
                    maxLength={200}
                    onChange={(e) => edit(updateSection(def, s.code, { title: e.target.value }))}
                  />
                  <span className="section-tools">
                    <label>
                      <span className="sr-only">Columns in {s.title}</span>
                      <select value={s.columns} disabled={!canDesign} onChange={(e) => edit(updateSection(def, s.code, { columns: Number(e.target.value) }))}>
                        {[1, 2, 3, 4].map((n) => <option key={n} value={n}>{n} column{n > 1 ? 's' : ''}</option>)}
                      </select>
                    </label>
                    {canDesign && (
                      <>
                        <button type="button" className="icon-btn" aria-label={`Move section ${s.title} up`} disabled={si === 0} onClick={() => edit(moveSection(def, s.code, -1))}>↑</button>
                        <button type="button" className="icon-btn" aria-label={`Move section ${s.title} down`} disabled={si === sections.length - 1} onClick={() => edit(moveSection(def, s.code, 1))}>↓</button>
                        <button type="button" className="icon-btn" aria-label={`Remove section ${s.title}`} title={list.length ? 'Move or delete its fields first' : 'Remove section'} disabled={list.length > 0} onClick={() => edit(removeSection(def, s.code))}>✕</button>
                      </>
                    )}
                  </span>
                </div>
                <div className="grid" style={{ gridTemplateColumns: `repeat(${s.columns}, minmax(0, 1fr))` }}>
                  {renderCards(list, s.code)}
                  {canDesign && (
                    <div
                      className={`section-drop${dropTarget.is(`end:${s.code}`) ? ' over' : ''}`}
                      onDragOver={(e) => { allow(e); dropTarget.set(`end:${s.code}`); }}
                      onDragLeave={() => dropTarget.clear()}
                      onDrop={(e) => drop(e, s.code, null)}
                    >
                      {list.length ? 'Drop here to add at the end' : 'Drop a field here'}
                    </div>
                  )}
                </div>
              </div>
            );
          })}

          {canDesign && (
            <div
              className={`dropzone${dropTarget.is('new') ? ' over' : ''}`}
              onDragOver={(e) => { allow(e); dropTarget.set('new'); }}
              onDragLeave={() => dropTarget.clear()}
              onDrop={dropNewSection}
            >
              Drop a field here to start a new section, or{' '}
              <button type="button" className="link-button" style={{ color: 'var(--accent)', padding: 0 }} onClick={() => edit(addSection(def).def)}>add a section</button>
            </div>
          )}
        </section>

        <FieldSettings
          key={`${selKey}:${field ? 'f' : 'none'}`}
          field={field}
          definition={def}
          isPublished={!!field && publishedCodes.has(field.code)}
          lists={lists.data ?? []}
          readOnly={!canDesign}
          problems={field ? problems?.byField.get(field.code) : undefined}
          onChange={(patch) => {
            if (!field) return;
            edit(updateField(def, field.code, patch));
            if (patch.code) setSelected(patch.code);
          }}
        />
      </div>

      {preview && <PreviewDialog definition={def} name={working.name} onClose={() => setPreview(false)} />}
    </>
  );
}

function orderedFirstField(def: FormDefinition): string | null {
  for (const s of orderedSections(def)) {
    const first = fieldsOf(def, s.code)[0];
    if (first) return first.code;
  }
  return fieldsOf(def, null)[0]?.code ?? null;
}

function Crumbs({ code }: { code: string }) {
  return <p className="crumbs"><Link to="/forms">Forms</Link> / {code}</p>;
}

function useDropTarget() {
  const [target, setTarget] = useState<string | null>(null);
  return { is: (k: string) => target === k, set: (k: string) => target !== k && setTarget(k), clear: () => setTarget(null) };
}

function PreviewDialog({ definition, name, onClose }: { definition: FormDefinition; name: string; onClose: () => void }) {
  const [data, setData] = useState<RecordData>(() => initialData(definition));
  const lookups = useLookups(definition);
  return (
    <Dialog title={`Preview: ${name}`} onClose={onClose} variant="wide" footer={<button type="button" className="btn" onClick={onClose}>Close</button>}>
      <p className="note">This is how people will see the form. Conditions react as you type. Nothing is saved.</p>
      <RecordForm definition={definition} data={data} onChange={setData} lookups={lookups} />
    </Dialog>
  );
}
