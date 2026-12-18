import { useEffect, useMemo, useState } from 'react';
import { createPortal } from 'react-dom';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api } from '../api/client';
import { qs } from '../api/platform';
import { Dialog, ErrorAlert } from '../components/ui';
import { LabelView } from './LabelView';
import { A4, paginate, parseDesign, parseLayout, toMm, type LabelTemplateItem, type SourceType } from './model';

export interface LabelRow { key: string; title: string; values: Record<string, string> }

/*
  Print labels for some records with a template of their data source. The rows are what the page is showing; the
  user can untick any. Printing renders the pages into a hidden part of the page and opens the browser's print
  dialog, which can also save a PDF.
*/
export function PrintLabelsDialog({ source, formCode, rows, template, onClose }: {
  source: SourceType; formCode?: string; rows: LabelRow[];
  /** Print with this (possibly unsaved) template instead of choosing a saved one: the designer's test print. */
  template?: LabelTemplateItem;
  onClose: () => void;
}) {
  const templates = useQuery({
    queryKey: ['label-templates', source, formCode ?? ''],
    queryFn: () => api.get<LabelTemplateItem[]>(`/platform/label-templates${qs({ source, form: formCode })}`),
    enabled: !template,
  });
  const list = template ? [template] : (templates.data ?? []);
  const [code, setCode] = useState('');
  const t = list.find((x) => x.code === code) ?? list.find((x) => x.isDefault) ?? list[0];
  const [picked, setPicked] = useState<Set<string>>(() => new Set(rows.map((r) => r.key)));
  const [copies, setCopies] = useState(1);
  const [startAt, setStartAt] = useState(1);
  const [printing, setPrinting] = useState(false);

  const design = useMemo(() => parseDesign(t?.designJson), [t?.designJson]);
  const layout = useMemo(() => parseLayout(t?.layoutJson), [t?.layoutJson]);
  const w = t ? toMm(t.width, t.unit) : 0;
  const h = t ? toMm(t.height, t.unit) : 0;
  const chosen = rows.filter((r) => picked.has(r.key)).flatMap((r) => Array<LabelRow>(Math.max(1, Math.min(50, copies))).fill(r));
  const pages = t ? paginate(chosen, layout, layout.mode === 'sheet' ? startAt : 1) : [];
  const pageW = layout.mode === 'sheet' ? A4.w : w;
  const pageH = layout.mode === 'sheet' ? A4.h : h;

  useEffect(() => {
    if (!printing) return;
    const style = document.createElement('style');
    style.id = 'label-print-style';
    style.textContent = `@page { size: ${pageW}mm ${pageH}mm; margin: 0; }`;
    document.head.appendChild(style);
    document.body.classList.add('printing-labels');
    const done = () => setPrinting(false);
    window.addEventListener('afterprint', done);
    const timer = window.setTimeout(() => window.print(), 300);
    return () => {
      window.clearTimeout(timer);
      window.removeEventListener('afterprint', done);
      document.body.classList.remove('printing-labels');
      style.remove();
    };
  }, [printing, pageW, pageH]);

  const toggle = (key: string) => setPicked((s) => { const n = new Set(s); if (n.has(key)) n.delete(key); else n.add(key); return n; });
  const page = (cells: (LabelRow | null)[], i: number) => (
    <div key={i} className="lbl-page" style={{ width: `${pageW}mm`, height: `${pageH}mm` }}>
      {layout.mode === 'roll'
        ? cells[0] && <LabelView width={w} height={h} elements={design.elements} values={cells[0].values} />
        : cells.map((c, j) => c && (
          <LabelView key={j} width={w} height={h} elements={design.elements} values={c.values}
            style={{ position: 'absolute', left: `${layout.marginLeft + (j % layout.columns) * (w + layout.gapX)}mm`, top: `${layout.marginTop + Math.floor(j / layout.columns) * (h + layout.gapY)}mm` }} />
        ))}
    </div>
  );

  return (
    <Dialog title={`Print ${chosen.length} label${chosen.length === 1 ? '' : 's'}`} onClose={onClose} variant="wide"
      footer={<><button type="button" className="btn" onClick={onClose}>Close</button><button type="button" className="btn primary" disabled={!t || chosen.length === 0 || printing} onClick={() => setPrinting(true)}>Print</button></>}>
      <ErrorAlert error={templates.error} />
      {!template && templates.data && list.length === 0 && (
        <div className="alert">No barcode template for {source === 'Form' ? `the ${formCode} form` : `${source.toLowerCase()}s`} yet. <Link to="/admin/templates/barcode">Create one under Administration › Template › Barcode Templates</Link>.</div>
      )}
      {t && (
        <div className="print-grid">
          <div className="stack">
            <label className="field"><span className="label">Template</span>
              <select className="select" value={t.code} onChange={(e) => setCode(e.target.value)}>
                {list.map((x) => <option key={x.code} value={x.code}>{x.name}{x.isDefault ? ' (default)' : ''}</option>)}
              </select>
              <span className="help">{t.width} × {t.height} {t.unit === 'in' ? 'inch' : 'mm'} · {layout.mode === 'sheet' ? `A4 sheet, ${layout.columns} × ${layout.rows} per page` : 'label printer, one per label'}</span>
            </label>
            <div className="row2">
              <label className="field"><span className="label">Copies of each</span><input className="input" type="number" min={1} max={50} value={copies} onChange={(e) => setCopies(Number(e.target.value) || 1)} /></label>
              {layout.mode === 'sheet' && <label className="field"><span className="label">Start at position</span><input className="input" type="number" min={1} max={layout.columns * layout.rows} value={startAt} onChange={(e) => setStartAt(Number(e.target.value) || 1)} /><span className="help">For a part-used sheet.</span></label>}
            </div>
            <div className="print-rows">
              <label className="check"><input type="checkbox" checked={picked.size === rows.length} onChange={(e) => setPicked(e.target.checked ? new Set(rows.map((r) => r.key)) : new Set())} /> <strong>All {rows.length} shown</strong></label>
              {rows.map((r) => <label key={r.key} className="check"><input type="checkbox" checked={picked.has(r.key)} onChange={() => toggle(r.key)} /> {r.title}</label>)}
            </div>
          </div>
          <div>
            <span className="label">Preview{pages.length > 1 ? ` (page 1 of ${pages.length})` : ''}</span>
            <div className="print-preview">
              {pages[0] ? <div style={{ zoom: layout.mode === 'sheet' ? 0.5 : Math.min(2.5, 300 / (pageW * 3.78)) }}>{page(pages[0], 0)}</div> : <p className="help">Tick at least one record.</p>}
            </div>
            <p className="help">To save a PDF, choose “Save as PDF” as the printer. Set the printer's paper size to {pageW} × {pageH} mm and margins to none.</p>
          </div>
        </div>
      )}
      {printing && createPortal(<div id="label-print">{pages.map(page)}</div>, document.body)}
    </Dialog>
  );
}
