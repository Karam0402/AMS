import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs } from '../../api/platform';
import type { FormSummary, FormVersionDefinition, PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { MasterHistory, ViewSwitch } from '../../components/MasterParts';
import { Dialog, ErrorAlert, SearchBox } from '../../components/ui';
import { LabelView } from '../../labels/LabelView';
import {
  LABEL_SIZES, SOURCES, SOURCE_TYPES, fieldsFor, fitSheet, parseDesign, sampleValues, starterDesign, toMm,
  type LabelTemplateItem, type SourceType, type Unit,
} from '../../labels/model';
import { CODE, CodeField } from '../asset/AssetSetupPage';

/*
  Administration › Template › Barcode Templates: a card per label template with a live preview. A template is for one
  data source (assets, locations, departments, tickets, vendors or a form's records); New opens a short dialog and
  then the designer.
*/

const MANAGE = 'Platform.Organization.Manage';
export const sourceLabel = (t: { sourceType: SourceType; formCode?: string | null }) => (t.sourceType === 'Form' ? `Form · ${t.formCode}` : SOURCES[t.sourceType].label);

export function usePublishedForms(enabled = true) {
  return useQuery({
    queryKey: ['forms-published'],
    queryFn: () => api.get<PagedList<FormSummary>>('/configuration/forms?page=1&pageSize=100'),
    select: (d) => d.items.filter((f) => f.publishedVersionNo && f.isActive),
    enabled,
  });
}

export function useFormFields(formCode: string | null | undefined) {
  return useQuery({
    queryKey: ['definition', formCode],
    queryFn: () => api.get<FormVersionDefinition>(`/forms/${formCode}/definition`),
    enabled: !!formCode,
    select: (d) => d.definition.fields,
  });
}

/** A label drawn small enough to fit a box, keeping its shape. */
export function LabelThumb({ t, maxW, maxH }: { t: LabelTemplateItem; maxW: number; maxH: number }) {
  const w = toMm(t.width, t.unit);
  const h = toMm(t.height, t.unit);
  const fields = useFormFields(t.sourceType === 'Form' ? t.formCode : null);
  const values = useMemo(() => sampleValues(fieldsFor(t.sourceType, fields.data)), [t.sourceType, fields.data]);
  const design = useMemo(() => parseDesign(t.designJson), [t.designJson]);
  const scale = Math.min(maxW / (w * 3.7795), maxH / (h * 3.7795), 3);
  return (
    <div style={{ width: w * 3.7795 * scale, height: h * 3.7795 * scale }}>
      <div style={{ transform: `scale(${scale})`, transformOrigin: '0 0' }}>
        <LabelView width={w} height={h} elements={design.elements} values={values} className="lbl-shadow" />
      </div>
    </div>
  );
}

export function BarcodeTemplatesPage() {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [view, setView] = useState<'cards' | 'history'>('cards');
  const [filter, setFilter] = useState<SourceType | 'all'>('all');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [creating, setCreating] = useState<LabelTemplateItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['label-templates', 'all', inactive], queryFn: () => api.get<LabelTemplateItem[]>(`/platform/label-templates${qs({ includeInactive: inactive })}`) });
  const term = search.trim().toLowerCase();
  const rows = (list.data ?? []).filter((t) => (filter === 'all' || t.sourceType === filter) && (!term || t.name.toLowerCase().includes(term) || t.code.toLowerCase().includes(term) || sourceLabel(t).toLowerCase().includes(term)));
  const update = useMutation({
    mutationFn: (t: LabelTemplateItem) => api.put(`/platform/label-templates/${encodeURIComponent(t.code)}`, { ...t, layoutJson: t.layoutJson ?? null, designJson: t.designJson ?? null }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['label-templates'] }),
  });

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration › Template</p>
          <h1 className="page-title">Barcode Templates</h1>
          <p className="sub">Design labels with barcodes and QR codes from the data of any form: assets, locations, departments, tickets, vendors or your own forms. Print them from each list with “Print labels”.</p>
        </div>
      </div>
      <div className="master-bar">
        <ViewSwitch label="Show" value={view} onChange={setView} options={[{ id: 'cards', label: 'Templates' }, { id: 'history', label: 'History' }]} />
        {view === 'cards' && <>
          <div className="grow"><SearchBox busy={list.isFetching} value={search} onChange={setSearch} placeholder="Find a template by name or data source" label="Search templates" /></div>
          <select className="select" style={{ width: 'auto' }} value={filter} aria-label="Data source" onChange={(e) => setFilter(e.target.value as SourceType | 'all')}>
            <option value="all">All data sources</option>
            {SOURCE_TYPES.map((s) => <option key={s} value={s}>{s === 'Form' ? 'Other forms' : SOURCES[s].label}</option>)}
          </select>
          <label className="check"><input type="checkbox" checked={inactive} onChange={(e) => setInactive(e.target.checked)} /> Show inactive</label>
          {canManage && <div className="right"><button type="button" className="btn primary" onClick={() => setCreating('new')}>+ New template</button></div>}
        </>}
      </div>
      {view === 'history' && <MasterHistory module="Platform" entityType="LabelTemplate" noun="templates" />}
      {view === 'cards' && <>
        <ErrorAlert error={list.error ?? update.error} />
        {list.data && list.data.length === 0 && <div className="panel empty">No templates yet. {canManage ? 'Choose “New template” to design your first label.' : ''}</div>}
        {list.data && list.data.length > 0 && rows.length === 0 && <div className="panel empty">No template matches.</div>}
        <div className="tpl-grid">
          {rows.map((t) => (
            <div key={t.code} className={`tpl-card${t.isActive ? '' : ' inactive'}`}>
              <button type="button" className="tpl-preview" onClick={() => navigate(`/admin/templates/barcode/${encodeURIComponent(t.code)}`)} aria-label={`Open ${t.name}`}>
                <LabelThumb t={t} maxW={230} maxH={130} />
              </button>
              <div className="tpl-body">
                <div className="tpl-name">{t.name}</div>
                <div className="tpl-meta">
                  <span className={`chip src-${t.sourceType}`}>{sourceLabel(t)}</span>
                  <span>{t.width} × {t.height} {t.unit === 'in' ? 'in' : 'mm'}</span>
                  {t.isDefault && <span className="chip published">Default</span>}
                  {!t.isActive && <span className="chip neutral">Inactive</span>}
                </div>
                <div className="tpl-actions">
                  <button type="button" className="btn small" onClick={() => navigate(`/admin/templates/barcode/${encodeURIComponent(t.code)}`)}>{canManage ? 'Edit' : 'View'}</button>
                  {canManage && <button type="button" className="btn small" onClick={() => setCreating(t)}>Duplicate</button>}
                  {canManage && !t.isDefault && t.isActive && <button type="button" className="btn small" disabled={update.isPending} onClick={() => update.mutate({ ...t, isDefault: true })}>Make default</button>}
                  {canManage && <button type="button" className={`btn small push${t.isActive ? ' danger-text' : ''}`} disabled={update.isPending} onClick={() => update.mutate({ ...t, isActive: !t.isActive, isDefault: t.isActive ? false : t.isDefault })}>{t.isActive ? 'Deactivate' : 'Activate'}</button>}
                </div>
              </div>
            </div>
          ))}
        </div>
      </>}
      {creating && <NewTemplateDialog copyOf={creating === 'new' ? null : creating} onClose={() => setCreating(null)} onCreated={(code) => navigate(`/admin/templates/barcode/${encodeURIComponent(code)}`)} />}
    </>
  );
}

function NewTemplateDialog({ copyOf, onClose, onCreated }: { copyOf: LabelTemplateItem | null; onClose: () => void; onCreated: (code: string) => void }) {
  const queryClient = useQueryClient();
  const [source, setSource] = useState<SourceType>(copyOf?.sourceType ?? 'Asset');
  const [formCode, setFormCode] = useState(copyOf?.formCode ?? '');
  const [f, setF] = useState({
    code: '', name: copyOf ? `${copyOf.name} (copy)` : '', unit: (copyOf?.unit ?? 'mm') as Unit,
    width: String(copyOf?.width ?? 50), height: String(copyOf?.height ?? 25),
    printer: copyOf ? (copyOf.layoutJson?.includes('sheet') ? 'sheet' : 'roll') : 'roll', start: 'qr' as 'blank' | 'qr' | 'barcode',
  });
  const forms = usePublishedForms(source === 'Form');
  const fields = useFormFields(source === 'Form' ? formCode : null);
  const w = Number(f.width);
  const h = Number(f.height);
  const sizeOk = w > 0 && h > 0 && w <= 1000 && h <= 1000;
  const ready = CODE.test(f.code) && !!f.name.trim() && sizeOk && (source !== 'Form' || !!formCode);
  const create = useMutation({
    mutationFn: () => {
      const wMm = toMm(w, f.unit);
      const hMm = toMm(h, f.unit);
      const design = copyOf ? copyOf.designJson : JSON.stringify(starterDesign(f.start, source, wMm, hMm, fields.data));
      const layout = copyOf && copyOf.width === w && copyOf.height === h && copyOf.unit === f.unit && f.printer === (copyOf.layoutJson?.includes('sheet') ? 'sheet' : 'roll')
        ? copyOf.layoutJson : JSON.stringify(f.printer === 'sheet' ? fitSheet(wMm, hMm) : { mode: 'roll' });
      return api.put(`/platform/label-templates/${encodeURIComponent(f.code)}`, {
        name: f.name.trim(), sourceType: source, formCode: source === 'Form' ? formCode : null, unit: f.unit, width: w, height: h,
        layoutJson: layout ?? null, designJson: design ?? null, isDefault: false, isActive: true, rowVersion: null,
      });
    },
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['label-templates'] }); onCreated(f.code); },
  });
  const setUnit = (unit: Unit) => {
    if (unit === f.unit) return;
    const conv = (v: string) => { const n = Number(v); return n > 0 ? String(Math.round((unit === 'in' ? n / 25.4 : n * 25.4) * 100) / 100) : v; };
    setF({ ...f, unit, width: conv(f.width), height: conv(f.height) });
  };

  return (
    <Dialog title={copyOf ? `Duplicate ${copyOf.name}` : 'New label template'} onClose={onClose} variant="wide"
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={!ready || create.isPending} onClick={() => create.mutate()}>Continue to designer</button></>}>
      <ErrorAlert error={create.error ?? forms.error} />
      <div className="field">
        <span className="label">Data source<span className="req">*</span></span>
        <div className="src-grid" role="radiogroup" aria-label="Data source">
          {SOURCE_TYPES.map((s) => (
            <button key={s} type="button" role="radio" aria-checked={source === s} disabled={!!copyOf && copyOf.sourceType !== s}
              className={`src-option${source === s ? ' on' : ''}`} onClick={() => setSource(s)}>
              <strong>{s === 'Form' ? 'Any form' : SOURCES[s].label}</strong>
              <span className="help">{s === 'Form' ? 'Published Form Builder forms' : SOURCES[s].where}</span>
            </button>
          ))}
        </div>
      </div>
      {source === 'Form' && (
        <label className="field"><span className="label">Form<span className="req">*</span></span>
          <select className="select" value={formCode} disabled={!!copyOf} onChange={(e) => setFormCode(e.target.value)}>
            <option value="">Select a form</option>
            {(forms.data ?? []).map((x) => <option key={x.code} value={x.code}>{x.name} ({x.code})</option>)}
            {copyOf?.formCode && !(forms.data ?? []).some((x) => x.code === copyOf.formCode) && <option value={copyOf.formCode}>{copyOf.formCode}</option>}
          </select>
        </label>
      )}
      <div className="row2">
        <label className="field"><span className="label">Template name<span className="req">*</span></span><input className="input" value={f.name} maxLength={200} placeholder="For example Asset tag 50×25" onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
        <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={false} />
      </div>
      <div className="field">
        <span className="label">Unit<span className="req">*</span></span>
        <div className="segmented view-switch" role="radiogroup" aria-label="Unit" style={{ alignSelf: 'flex-start' }}>
          <button type="button" role="radio" aria-checked={f.unit === 'mm'} className={f.unit === 'mm' ? 'on' : ''} onClick={() => setUnit('mm')}>mm</button>
          <button type="button" role="radio" aria-checked={f.unit === 'in'} className={f.unit === 'in' ? 'on' : ''} onClick={() => setUnit('in')}>inch</button>
        </div>
      </div>
      <div className="field">
        <span className="label">Label size</span>
        <div className="size-chips">
          {LABEL_SIZES.map((s) => {
            const on = s.unit === f.unit && Number(f.width) === s.w && Number(f.height) === s.h;
            return <button key={s.label} type="button" className={`size-chip${on ? ' on' : ''}`} onClick={() => setF({ ...f, unit: s.unit, width: String(s.w), height: String(s.h) })}>{s.label}</button>;
          })}
        </div>
      </div>
      <div className="row2">
        <label className="field"><span className="label">Width ({f.unit === 'in' ? 'inch' : 'mm'})<span className="req">*</span></span><input className="input" type="number" min={0.1} step="any" value={f.width} aria-invalid={!sizeOk} onChange={(e) => setF({ ...f, width: e.target.value })} /></label>
        <label className="field"><span className="label">Height ({f.unit === 'in' ? 'inch' : 'mm'})<span className="req">*</span></span><input className="input" type="number" min={0.1} step="any" value={f.height} aria-invalid={!sizeOk} onChange={(e) => setF({ ...f, height: e.target.value })} /></label>
        <label className="field"><span className="label">Printer</span>
          <select className="select" value={f.printer} onChange={(e) => setF({ ...f, printer: e.target.value })}>
            <option value="roll">Label printer (one label per page)</option>
            <option value="sheet">A4 sheet (labels in rows and columns)</option>
          </select>
        </label>
        {!copyOf && (
          <label className="field"><span className="label">Start from</span>
            <select className="select" value={f.start} onChange={(e) => setF({ ...f, start: e.target.value as typeof f.start })}>
              <option value="qr">QR code with text</option>
              <option value="barcode">Barcode with text</option>
              <option value="blank">Blank label</option>
            </select>
          </label>
        )}
      </div>
    </Dialog>
  );
}
