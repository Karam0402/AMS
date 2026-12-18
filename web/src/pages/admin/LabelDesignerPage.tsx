import { useEffect, useMemo, useRef, useState, type ChangeEvent, type DragEvent, type KeyboardEvent, type PointerEvent as ReactPointerEvent } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { useT } from '../../i18n';
import { HistoryPanel } from '../../components/History';
import { Dialog, ErrorAlert } from '../../components/ui';
import { LabelView } from '../../labels/LabelView';
import { PrintLabelsDialog } from '../../labels/PrintLabels';
import {
  BARCODE_TYPES, fieldsFor, fitSheet, fromMm, newElement, parseDesign, parseLayout, round, sampleValues, toMm,
  type ElementType, type FieldInfo, type LabelElement, type LabelTemplateItem, type PageLayout, type Unit,
} from '../../labels/model';
import { sourceLabel, useFormFields } from './BarcodeTemplatesPage';

/*
  The label designer: tools and fields on the left, the label on a dotted canvas in the middle, and the selected
  element's settings (or the template's, when nothing is selected) on the right. Elements are dragged with the mouse
  (or touch), resized from the corner handle, nudged with the arrow keys and removed with Delete. Everything is kept
  in millimetres.
*/

const MANAGE = 'Platform.Organization.Manage';
const PX_PER_MM = 96 / 25.4;
const TOOLS: { type: ElementType; label: string; icon: string }[] = [
  { type: 'text', label: 'Text', icon: 'T' },
  { type: 'barcode', label: 'Barcode', icon: '|||' },
  { type: 'qr', label: 'QR code', icon: '▦' },
  { type: 'image', label: 'Logo / image', icon: '◧' },
  { type: 'line', label: 'Line', icon: '—' },
  { type: 'box', label: 'Box', icon: '▭' },
];
const TYPE_LABEL: Record<ElementType, string> = { text: 'Text', barcode: 'Barcode', qr: 'QR code', image: 'Logo / image', line: 'Line', box: 'Box' };

export function LabelDesignerPage() {
  const { code = '' } = useParams();
  const list = useQuery({ queryKey: ['label-templates', 'all', true], queryFn: () => api.get<LabelTemplateItem[]>(`/platform/label-templates${qs({ includeInactive: true })}`) });
  const t = list.data?.find((x) => x.code === code);
  if (list.error) return <ErrorAlert error={list.error} />;
  if (list.isLoading) return <p className="help">Loading…</p>;
  if (!t) return <div className="panel empty">This template does not exist. <Link to="/admin/templates/barcode">Back to Barcode Templates</Link></div>;
  return <Designer key={`${t.code}:${t.rowVersion}`} template={t} />;
}

function Designer({ template }: { template: LabelTemplateItem }) {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [els, setEls] = useState<LabelElement[]>(() => parseDesign(template.designJson).elements);
  const [meta, setMeta] = useState({ name: template.name, unit: template.unit, width: template.width, height: template.height, isDefault: template.isDefault, isActive: template.isActive });
  const [layout, setLayout] = useState<PageLayout>(() => parseLayout(template.layoutJson));
  const [sel, setSel] = useState<string | null>(null);
  const [zoom, setZoom] = useState<number | 'fit'>('fit');
  const [snap, setSnap] = useState(true);
  const [dirty, setDirty] = useState(false);
  const [testing, setTesting] = useState(false);
  const [history, setHistory] = useState(false);
  const canvas = useRef<HTMLDivElement>(null);
  const [canvasSize, setCanvasSize] = useState({ w: 600, h: 400 });

  const w = toMm(meta.width, meta.unit);
  const h = toMm(meta.height, meta.unit);
  const formFields = useFormFields(template.sourceType === 'Form' ? template.formCode : null);
  const fields = useMemo(() => fieldsFor(template.sourceType, formFields.data), [template.sourceType, formFields.data]);
  const values = useMemo(() => sampleValues(fields), [fields]);
  const selected = els.find((e) => e.id === sel) ?? null;

  useEffect(() => {
    const el = canvas.current;
    if (!el) return;
    const ro = new ResizeObserver(() => setCanvasSize({ w: el.clientWidth, h: el.clientHeight }));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);
  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => { e.preventDefault(); };
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  const fitZoom = Math.max(0.5, Math.min(8, (canvasSize.w - 80) / (w * PX_PER_MM), (canvasSize.h - 80) / (h * PX_PER_MM)));
  const z = zoom === 'fit' ? fitZoom : zoom;
  const scale = PX_PER_MM * z;

  const change = (next: LabelElement[]) => { setEls(next); setDirty(true); };
  const patch = (id: string, p: Partial<LabelElement>) => change(els.map((e) => (e.id === id ? { ...e, ...p } : e)));
  const clamp = (e: LabelElement): LabelElement => ({ ...e, x: Math.min(Math.max(0, e.x), Math.max(0, w - 1)), y: Math.min(Math.max(0, e.y), Math.max(0, h - 0.2)) });
  const add = (type: ElementType, at?: { x: number; y: number }, field?: FieldInfo) => {
    if (!canManage) return;
    let e = newElement(type, w, h, field);
    if (at) e = clamp({ ...e, x: round(at.x), y: round(at.y) });
    change([...els, e]);
    setSel(e.id);
  };
  const insertField = (f: FieldInfo) => {
    if (!canManage) return;
    if (selected && (selected.type === 'text' || selected.type === 'barcode' || selected.type === 'qr')) {
      patch(selected.id, { text: selected.type === 'text' && selected.text && selected.text !== 'Text' ? `${selected.text} {${f.key}}` : `{${f.key}}` });
    } else add('text', undefined, f);
  };
  const remove = (id: string) => { change(els.filter((e) => e.id !== id)); setSel(null); };
  const duplicate = (id: string) => {
    const e = els.find((x) => x.id === id);
    if (!e) return;
    const c = clamp({ ...e, id: `${e.id}c${Date.now().toString(36)}`, x: e.x + 2, y: e.y + 2 });
    change([...els, c]);
    setSel(c.id);
  };
  const reorder = (id: string, dir: 1 | -1) => {
    const i = els.findIndex((e) => e.id === id);
    const j = i + dir;
    if (i < 0 || j < 0 || j >= els.length) return;
    const next = [...els];
    const [moved] = next.splice(i, 1);
    if (moved) next.splice(j, 0, moved);
    change(next);
  };

  // Dragging and resizing with pointer events (mouse, pen and touch).
  const drag = useRef<{ id: string; handle: boolean; sx: number; sy: number; ox: number; oy: number; ow: number; oh: number } | null>(null);
  const onPointerDown = (ev: ReactPointerEvent, id: string, handle: boolean) => {
    setSel(id);
    canvas.current?.focus({ preventScroll: true });
    if (!canManage) return;
    const e = els.find((x) => x.id === id)!;
    drag.current = { id, handle, sx: ev.clientX, sy: ev.clientY, ox: e.x, oy: e.y, ow: e.w, oh: e.h };
    ev.preventDefault();
    const move = (m: PointerEvent) => {
      const d = drag.current;
      if (!d) return;
      const dx = (m.clientX - d.sx) / scale;
      const dy = (m.clientY - d.sy) / scale;
      const r = (n: number) => (snap ? round(n) : Math.round(n * 10) / 10);
      setEls((cur) => cur.map((x) => {
        if (x.id !== d.id) return x;
        if (d.handle) {
          const nw = Math.max(1, r(d.ow + dx));
          const nh = x.type === 'line' ? x.h : Math.max(x.type === 'qr' ? 1 : 0.5, r(d.oh + dy));
          return x.type === 'qr' ? { ...x, w: Math.max(nw, nh), h: Math.max(nw, nh) } : { ...x, w: nw, h: nh };
        }
        return clamp({ ...x, x: r(d.ox + dx), y: r(d.oy + dy) });
      }));
      setDirty(true);
    };
    const up = () => { drag.current = null; window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', up); };
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', up);
  };
  const onKey = (e: KeyboardEvent) => {
    if (!selected || !canManage) return;
    const step = e.shiftKey ? 2 : 0.5;
    const moves: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
    const mv = moves[e.key];
    if (mv) {
      e.preventDefault();
      const [dx, dy] = mv;
      patch(selected.id, clamp({ ...selected, x: selected.x + dx, y: selected.y + dy }));
    } else if (e.key === 'Delete' || e.key === 'Backspace') {
      e.preventDefault();
      remove(selected.id);
    } else if (e.key === 'Escape') setSel(null);
  };
  const onDrop = (e: DragEvent) => {
    e.preventDefault();
    const paper = canvas.current?.querySelector('.lbl');
    if (!paper) return;
    const r = paper.getBoundingClientRect();
    const at = { x: (e.clientX - r.left) / scale, y: (e.clientY - r.top) / scale };
    const tool = e.dataTransfer.getData('application/x-ams-tool') as ElementType;
    const fieldKey = e.dataTransfer.getData('application/x-ams-field');
    if (tool) add(tool, at);
    else if (fieldKey) { const f = fields.find((x) => x.key === fieldKey); if (f) add('text', at, f); }
  };

  const save = useMutation({
    mutationFn: () => api.put(`/platform/label-templates/${encodeURIComponent(template.code)}`, {
      name: meta.name.trim(), sourceType: template.sourceType, formCode: template.formCode ?? null, unit: meta.unit, width: meta.width, height: meta.height,
      layoutJson: JSON.stringify(layout), designJson: JSON.stringify({ elements: els }), isDefault: meta.isDefault, isActive: meta.isActive, rowVersion: template.rowVersion,
    }),
    onSuccess: async () => { setDirty(false); await queryClient.invalidateQueries({ queryKey: ['label-templates'] }); },
  });
  const sizeOk = meta.width > 0 && meta.height > 0 && meta.width <= 1000 && meta.height <= 1000;
  const draft: LabelTemplateItem = { ...template, ...meta, layoutJson: JSON.stringify(layout), designJson: JSON.stringify({ elements: els }) };

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration › Template › <Link to="/admin/templates/barcode">Barcode Templates</Link></p>
          <div className="title-row">
            <h1 className="page-title">{meta.name || template.code}</h1>
            <span className={`chip src-${template.sourceType}`}>{sourceLabel(template)}</span>
            <span className="chip neutral">{meta.width} × {meta.height} {meta.unit === 'in' ? 'in' : 'mm'}</span>
            {dirty && <span className="chip draft">Not saved</span>}
          </div>
        </div>
        <div className="actions">
          <button type="button" className="btn" onClick={() => setHistory(true)}>History</button>
          <button type="button" className="btn" onClick={() => setTesting(true)}>Test print</button>
          {canManage && <button type="button" className="btn primary" disabled={!dirty || save.isPending || !meta.name.trim() || !sizeOk} onClick={() => save.mutate()}>{save.isPending ? 'Saving…' : 'Save template'}</button>}
        </div>
      </div>
      <ErrorAlert error={save.error} />
      <div className="designer">
        <aside className="designer-tools">
          <h4>Add element</h4>
          {TOOLS.map((tool) => (
            <button key={tool.type} type="button" className="tool" disabled={!canManage} draggable={canManage}
              onDragStart={(e) => e.dataTransfer.setData('application/x-ams-tool', tool.type)} onClick={() => add(tool.type)}>
              <span className="tool-ic" aria-hidden="true">{tool.icon}</span>{tool.label}
            </button>
          ))}
          <h4>{template.sourceType === 'Form' ? 'Form fields' : `${sourceLabel(template)} fields`}</h4>
          <div className="field-list">
            {fields.map((f) => (
              <button key={f.key} type="button" className="field-chip" disabled={!canManage} draggable={canManage} title={`Insert {${f.key}}`}
                onDragStart={(e) => e.dataTransfer.setData('application/x-ams-field', f.key)} onClick={() => insertField(f)}>
                <span>{f.label}</span><code>{f.key}</code>
              </button>
            ))}
          </div>
          <p className="help">Drag a field onto the label, or click it: it goes into the selected text, barcode or QR code, or becomes a new text.</p>
        </aside>
        <section className="designer-stage">
          <div className="stage-bar">
            <span>Zoom</span>
            <div className="segmented view-switch small" role="radiogroup" aria-label="Zoom">
              {([1, 2, 4, 'fit'] as const).map((v) => (
                <button key={String(v)} type="button" role="radio" aria-checked={zoom === v} className={zoom === v ? 'on' : undefined} onClick={() => setZoom(v)}>{v === 'fit' ? 'Fit' : `${v * 100}%`}</button>
              ))}
            </div>
            <label className="check"><input type="checkbox" checked={snap} onChange={(e) => setSnap(e.target.checked)} /> Snap to 0.5 mm</label>
            <span className="help push">Preview with sample data · {Math.round(z * 100)}%</span>
          </div>
          <div className="stage-canvas" ref={canvas} tabIndex={0} onKeyDown={onKey} onDragOver={(e) => e.preventDefault()} onDrop={onDrop}
            onPointerDown={(e) => { if (e.target === e.currentTarget) setSel(null); }} aria-label="Label design. Arrow keys move the selected element; Delete removes it.">
            <div className="stage-paper" style={{ width: w * scale, height: h * scale }} onPointerDown={(e) => { if ((e.target as HTMLElement).classList.contains('lbl')) setSel(null); }}>
              <span className="ruler-x">{fmt(meta.width)} {meta.unit === 'in' ? 'in' : 'mm'}</span>
              <span className="ruler-y">{fmt(meta.height)} {meta.unit === 'in' ? 'in' : 'mm'}</span>
              <div style={{ transform: `scale(${z})`, transformOrigin: '0 0' }}>
                <LabelView width={w} height={h} elements={els} values={values} selected={sel} onPointerDown={onPointerDown} className="lbl-design" />
              </div>
            </div>
          </div>
        </section>
        <aside className="designer-props">
          {selected ? (
            <ElementProps el={selected} unit={meta.unit} canManage={canManage} fields={fields} onChange={(p) => patch(selected.id, p)}
              onRemove={() => remove(selected.id)} onDuplicate={() => duplicate(selected.id)} onForward={() => reorder(selected.id, 1)} onBack={() => reorder(selected.id, -1)} />
          ) : (
            <TemplateProps meta={meta} layout={layout} canManage={canManage} onMeta={(m) => { setMeta(m); setDirty(true); }} onLayout={(l) => { setLayout(l); setDirty(true); }} count={els.length} />
          )}
        </aside>
      </div>
      {testing && <PrintLabelsDialog source={template.sourceType} formCode={template.formCode ?? undefined} template={draft}
        rows={[{ key: 'sample', title: 'Sample data', values }]} onClose={() => setTesting(false)} />}
      {history && (
        <Dialog title={`History · ${template.name}`} onClose={() => setHistory(false)} variant="drawer">
          <HistoryPanel module="Platform" entityType="LabelTemplate" entityId={template.code} />
        </Dialog>
      )}
      {!canManage && <p className="help">You can look at this template. Changing it needs the “Manage organisation” permission. <button type="button" className="link-button" onClick={() => navigate(-1)}>Back</button></p>}
    </>
  );
}

const fmt = (n: number) => String(Math.round(n * 100) / 100);

function Num({ label, value, onChange, step = 0.5, min, disabled, suffix }: { label: string; value: number; onChange: (n: number) => void; step?: number; min?: number; disabled?: boolean; suffix?: string }) {
  const [text, setText] = useState(fmt(value));
  useEffect(() => setText(fmt(value)), [value]);
  return (
    <label className="field">
      <span className="label">{label}{suffix && <span className="help"> {suffix}</span>}</span>
      <input className="input" type="number" step={step} min={min} value={text} disabled={disabled}
        onChange={(e) => { setText(e.target.value); const n = Number(e.target.value); if (e.target.value !== '' && Number.isFinite(n) && (min === undefined || n >= min)) onChange(n); }} />
    </label>
  );
}

function ElementProps({ el, unit, canManage, fields, onChange, onRemove, onDuplicate, onForward, onBack }: {
  el: LabelElement; unit: Unit; canManage: boolean; fields: FieldInfo[]; onChange: (p: Partial<LabelElement>) => void;
  onRemove: () => void; onDuplicate: () => void; onForward: () => void; onBack: () => void;
}) {
  const t = useT();
  const dis = !canManage;
  const [imgError, setImgError] = useState<string | null>(null);
  const onImage = async (e: ChangeEvent<HTMLInputElement>) => {
    setImgError(null);
    const file = e.target.files?.[0];
    if (!file) return;
    if (!['image/png', 'image/jpeg'].includes(file.type)) { setImgError('Choose a PNG or JPEG image.'); return; }
    if (file.size > 150_000) { setImgError('Choose an image under 150 KB.'); return; }
    const reader = new FileReader();
    reader.onload = () => onChange({ src: String(reader.result) });
    reader.readAsDataURL(file);
  };
  const hasData = el.type === 'text' || el.type === 'barcode' || el.type === 'qr';
  return (
    <div className="stack">
      <h4>Selected: {TYPE_LABEL[el.type]}</h4>
      {hasData && (
        <label className="field">
          <span className="label">{el.type === 'text' ? 'Text' : 'Data'}</span>
          {el.type === 'text'
            ? <textarea className="textarea" rows={2} value={el.text ?? ''} disabled={dis} onChange={(e) => onChange({ text: e.target.value })} />
            : <input className="input mono" value={el.text ?? ''} disabled={dis} onChange={(e) => onChange({ text: e.target.value })} />}
          <select className="select" value="" disabled={dis} aria-label="Insert a field" onChange={(e) => { if (e.target.value) onChange({ text: el.type === 'text' && el.text ? `${el.text} {${e.target.value}}` : `{${e.target.value}}` }); }}>
            <option value="">Insert a field…</option>
            {fields.map((f) => <option key={f.key} value={f.key}>{f.label}</option>)}
          </select>
          <span className="help">Fixed text and fields can be mixed: “Tag: {'{assetTag}'}”.</span>
        </label>
      )}
      {el.type === 'barcode' && (
        <>
          <label className="field"><span className="label">Barcode type</span>
            <select className="select" value={el.barcodeType ?? 'code128'} disabled={dis} onChange={(e) => onChange({ barcodeType: e.target.value as LabelElement['barcodeType'] })}>
              {BARCODE_TYPES.map((b) => <option key={b.id} value={b.id}>{b.label}</option>)}
            </select>
            <span className="help">{BARCODE_TYPES.find((b) => b.id === (el.barcodeType ?? 'code128'))?.hint}</span>
          </label>
          {!['datamatrix', 'pdf417'].includes(el.barcodeType ?? 'code128') && <label className="check"><input type="checkbox" checked={!!el.showText} disabled={dis} onChange={(e) => onChange({ showText: e.target.checked })} /> Show the text under the bars</label>}
        </>
      )}
      {el.type === 'qr' && (
        <div className="field"><span className="label">Error correction</span>
          <div className="segmented view-switch small" role="radiogroup" aria-label="Error correction">
            {(['L', 'M', 'Q', 'H'] as const).map((v) => <button key={v} type="button" role="radio" aria-checked={(el.ecc ?? 'M') === v} disabled={dis} className={(el.ecc ?? 'M') === v ? 'on' : undefined} onClick={() => onChange({ ecc: v })}>{v}</button>)}
          </div>
          <span className="help">Higher keeps the code readable when scratched, but makes it denser.</span>
        </div>
      )}
      {el.type === 'text' && (
        <>
          <div className="row2">
            <Num label="Font size" suffix="pt" value={el.fontSize ?? 9} step={0.5} min={3} disabled={dis} onChange={(n) => onChange({ fontSize: n })} />
            <div className="field"><span className="label">Style</span>
              <div className="segmented view-switch small">
                <button type="button" aria-pressed={!!el.bold} className={el.bold ? 'on' : undefined} disabled={dis} onClick={() => onChange({ bold: !el.bold })}><strong>B</strong></button>
                <button type="button" aria-pressed={!!el.italic} className={el.italic ? 'on' : undefined} disabled={dis} onClick={() => onChange({ italic: !el.italic })}><em>I</em></button>
              </div>
            </div>
          </div>
          <div className="field"><span className="label">Align</span>
            <div className="segmented view-switch small" role="radiogroup" aria-label="Align">
              {(['left', 'center', 'right'] as const).map((a) => <button key={a} type="button" role="radio" aria-checked={(el.align ?? 'left') === a} disabled={dis} className={(el.align ?? 'left') === a ? 'on' : undefined} onClick={() => onChange({ align: a })}>{a === 'center' ? 'Centre' : a === 'left' ? 'Left' : 'Right'}</button>)}
            </div>
          </div>
        </>
      )}
      {el.type === 'image' && (
        <label className="check">
          <input type="checkbox" checked={!!el.companyLogo} disabled={dis} onChange={(e) => onChange({ companyLogo: e.target.checked })} />
          <span>{t('labels.useCompanyLogo', 'Use the company logo')}</span>
        </label>
      )}
      {el.type === 'image' && el.companyLogo && (
        <p className="help">{t('labels.companyLogoHelp', 'The logo set in Organisation settings › Regional. Changing it there changes every label.')}</p>
      )}
      {el.type === 'image' && !el.companyLogo && (
        <label className="field"><span className="label">Image</span>
          <input type="file" accept="image/png,image/jpeg" disabled={dis} onChange={(e) => void onImage(e)} />
          {imgError ? <span className="error-text">{imgError}</span> : <span className="help">PNG or JPEG, up to 150 KB. A black and white logo prints best.</span>}
        </label>
      )}
      {(el.type === 'line' || el.type === 'box') && <Num label="Thickness" suffix="mm" value={el.stroke ?? 0.3} step={0.1} min={0.1} disabled={dis} onChange={(n) => onChange({ stroke: n, ...(el.type === 'line' ? { h: n } : {}) })} />}
      <h4>Position and size <span className="help">(mm{unit === 'in' ? `; 1 in = 25.4 mm` : ''})</span></h4>
      <div className="row2">
        <Num label="X" value={el.x} min={0} disabled={dis} onChange={(n) => onChange({ x: n })} />
        <Num label="Y" value={el.y} min={0} disabled={dis} onChange={(n) => onChange({ y: n })} />
        <Num label="Width" value={el.w} min={0.5} disabled={dis} onChange={(n) => onChange(el.type === 'qr' ? { w: n, h: n } : { w: n })} />
        {el.type !== 'line' && <Num label="Height" value={el.h} min={0.5} disabled={dis} onChange={(n) => onChange(el.type === 'qr' ? { w: n, h: n } : { h: n })} />}
      </div>
      {canManage && (
        <div className="btn-row">
          <button type="button" className="btn small" onClick={onDuplicate}>Duplicate</button>
          <button type="button" className="btn small" onClick={onForward} title="Draw over the others">Bring forward</button>
          <button type="button" className="btn small" onClick={onBack} title="Draw under the others">Send back</button>
          <button type="button" className="btn small danger-text" onClick={onRemove}>Remove</button>
        </div>
      )}
      <div className="note">Drag to move, drag the corner to resize. Arrow keys nudge by 0.5 mm (Shift: 2 mm). Delete removes. Click an empty spot to see the template's settings.</div>
    </div>
  );
}

function TemplateProps({ meta, layout, canManage, onMeta, onLayout, count }: {
  meta: { name: string; unit: Unit; width: number; height: number; isDefault: boolean; isActive: boolean };
  layout: PageLayout; canManage: boolean; count: number;
  onMeta: (m: typeof meta) => void; onLayout: (l: PageLayout) => void;
}) {
  const dis = !canManage;
  const wMm = toMm(meta.width, meta.unit);
  const hMm = toMm(meta.height, meta.unit);
  const setUnit = (unit: Unit) => {
    if (unit === meta.unit) return;
    const conv = (n: number) => Math.round(fromMm(toMm(n, meta.unit), unit) * 100) / 100;
    onMeta({ ...meta, unit, width: conv(meta.width), height: conv(meta.height) });
  };
  return (
    <div className="stack">
      <h4>Template</h4>
      <label className="field"><span className="label">Template name<span className="req">*</span></span><input className="input" value={meta.name} disabled={dis} maxLength={200} onChange={(e) => onMeta({ ...meta, name: e.target.value })} /></label>
      <div className="field"><span className="label">Unit</span>
        <div className="segmented view-switch small" role="radiogroup" aria-label="Unit">
          <button type="button" role="radio" aria-checked={meta.unit === 'mm'} disabled={dis} className={meta.unit === 'mm' ? 'on' : undefined} onClick={() => setUnit('mm')}>mm</button>
          <button type="button" role="radio" aria-checked={meta.unit === 'in'} disabled={dis} className={meta.unit === 'in' ? 'on' : undefined} onClick={() => setUnit('in')}>inch</button>
        </div>
      </div>
      <div className="row2">
        <Num label="Width" suffix={meta.unit === 'in' ? 'in' : 'mm'} value={meta.width} step={meta.unit === 'in' ? 0.05 : 0.5} min={0.1} disabled={dis} onChange={(n) => onMeta({ ...meta, width: n })} />
        <Num label="Height" suffix={meta.unit === 'in' ? 'in' : 'mm'} value={meta.height} step={meta.unit === 'in' ? 0.05 : 0.5} min={0.1} disabled={dis} onChange={(n) => onMeta({ ...meta, height: n })} />
      </div>
      <h4>Printing</h4>
      <label className="field"><span className="label">Printer</span>
        <select className="select" value={layout.mode} disabled={dis} onChange={(e) => onLayout(e.target.value === 'sheet' ? fitSheet(wMm, hMm) : { mode: 'roll' })}>
          <option value="roll">Label printer (one label per page)</option>
          <option value="sheet">A4 sheet (labels in rows and columns)</option>
        </select>
      </label>
      {layout.mode === 'sheet' && (
        <>
          <div className="row2">
            <Num label="Columns" value={layout.columns} step={1} min={1} disabled={dis} onChange={(n) => onLayout({ ...layout, columns: Math.round(n) })} />
            <Num label="Rows" value={layout.rows} step={1} min={1} disabled={dis} onChange={(n) => onLayout({ ...layout, rows: Math.round(n) })} />
            <Num label="Top margin" suffix="mm" value={layout.marginTop} step={0.5} min={0} disabled={dis} onChange={(n) => onLayout({ ...layout, marginTop: n })} />
            <Num label="Left margin" suffix="mm" value={layout.marginLeft} step={0.5} min={0} disabled={dis} onChange={(n) => onLayout({ ...layout, marginLeft: n })} />
            <Num label="Gap across" suffix="mm" value={layout.gapX} step={0.5} min={0} disabled={dis} onChange={(n) => onLayout({ ...layout, gapX: n })} />
            <Num label="Gap down" suffix="mm" value={layout.gapY} step={0.5} min={0} disabled={dis} onChange={(n) => onLayout({ ...layout, gapY: n })} />
          </div>
          {canManage && <button type="button" className="btn small" onClick={() => onLayout(fitSheet(wMm, hMm))}>Fit as many as possible</button>}
          <span className="help">{layout.columns * layout.rows} labels per A4 page.</span>
        </>
      )}
      <label className="check"><input type="checkbox" checked={meta.isDefault} disabled={dis || !meta.isActive} onChange={(e) => onMeta({ ...meta, isDefault: e.target.checked })} /> Default template for this data source</label>
      <label className="check"><input type="checkbox" checked={meta.isActive} disabled={dis} onChange={(e) => onMeta({ ...meta, isActive: e.target.checked, isDefault: e.target.checked ? meta.isDefault : false })} /> Active</label>
      <p className="help">{count} element{count === 1 ? '' : 's'} on the label. Click one to change it.</p>
    </div>
  );
}
