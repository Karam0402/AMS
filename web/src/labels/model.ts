/*
  Label templates: the shared model for the designer, the preview and printing.

  Every position and size in a design is in millimetres, so a label prints at its exact size whatever the zoom.
  The template's own width and height are kept in its unit (mm or inch) and converted with toMm.
  Text and barcode data can mix fixed text with fields: "Tag: {assetTag}". Fields come from the template's data
  source (see SOURCES); {company}, {today} and {url} are always there.
*/
import type { FormField } from '../api/types';

export type SourceType = 'Asset' | 'Location' | 'Department' | 'Ticket' | 'Vendor' | 'Form';
export type Unit = 'mm' | 'in';
export type ElementType = 'text' | 'barcode' | 'qr' | 'image' | 'line' | 'box';
export type BarcodeType = 'code128' | 'code39' | 'ean13' | 'upca' | 'interleaved2of5' | 'datamatrix' | 'pdf417';
export type Align = 'left' | 'center' | 'right';

export interface LabelElement {
  id: string;
  type: ElementType;
  x: number; y: number; w: number; h: number;
  /** Text, barcode or QR data; may hold {field} placeholders. */
  text?: string;
  fontSize?: number;
  bold?: boolean;
  italic?: boolean;
  align?: Align;
  barcodeType?: BarcodeType;
  showText?: boolean;
  ecc?: 'L' | 'M' | 'Q' | 'H';
  /** Image as a data: URL (PNG or JPEG). */
  src?: string;
  /** Draw the organisation's company logo (Organisation settings) instead of src. */
  companyLogo?: boolean;
  /** Line or box border thickness, mm. */
  stroke?: number;
}

export interface LabelDesign { elements: LabelElement[] }

export interface SheetLayout { mode: 'sheet'; columns: number; rows: number; marginTop: number; marginLeft: number; gapX: number; gapY: number }
export type PageLayout = { mode: 'roll' } | SheetLayout;

export interface LabelTemplateItem {
  code: string; name: string; sourceType: SourceType; formCode?: string | null; unit: Unit; width: number; height: number;
  layoutJson?: string | null; designJson?: string | null; isDefault: boolean; isActive: boolean;
  changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

export interface FieldInfo { key: string; label: string; sample: string }

const COMMON: FieldInfo[] = [
  { key: 'company', label: 'Company name', sample: 'Demo Company' },
  { key: 'today', label: 'Print date', sample: '17 Dec 2026' },
  { key: 'url', label: 'Page link (for QR)', sample: 'https://ams.example.com/assets/LAP-00012' },
];

export const SOURCES: Record<Exclude<SourceType, 'Form'>, { label: string; where: string; fields: FieldInfo[] }> = {
  Asset: { label: 'Asset', where: 'Asset register', fields: [
    { key: 'assetTag', label: 'Asset tag', sample: 'LAP-00012' },
    { key: 'name', label: 'Name', sample: 'Dell Latitude 5440' },
    { key: 'serialNumber', label: 'Serial no.', sample: 'SN7H2K91' },
    { key: 'category', label: 'Category', sample: 'Laptops' },
    { key: 'type', label: 'Asset type', sample: 'Laptop' },
    { key: 'status', label: 'Status', sample: 'In use' },
    { key: 'location', label: 'Location', sample: 'Head office · Floor 2' },
    { key: 'locationCode', label: 'Location code', sample: 'HO-F2' },
    { key: 'department', label: 'Department', sample: 'Finance' },
    { key: 'assignedTo', label: 'Assigned to', sample: 'Priya Sharma' },
    { key: 'warrantyExpiry', label: 'Warranty until', sample: '31 Mar 2028' },
  ] },
  Location: { label: 'Location', where: 'Application Master', fields: [
    { key: 'code', label: 'Location code', sample: 'HO-F2' },
    { key: 'name', label: 'Location name', sample: 'Floor 2' },
    { key: 'parentName', label: 'Under', sample: 'Head office' },
    { key: 'parentCode', label: 'Under (code)', sample: 'HO' },
    { key: 'type', label: 'Location type', sample: 'Floor' },
  ] },
  Department: { label: 'Department', where: 'Application Master', fields: [
    { key: 'code', label: 'Department code', sample: 'FIN' },
    { key: 'name', label: 'Department name', sample: 'Finance' },
    { key: 'parentName', label: 'Under', sample: 'Corporate' },
    { key: 'parentCode', label: 'Under (code)', sample: 'CORP' },
  ] },
  Ticket: { label: 'Ticket', where: 'Help desk', fields: [
    { key: 'ticketNo', label: 'Ticket no.', sample: 'TKT-000124' },
    { key: 'title', label: 'Title', sample: 'Screen flickers' },
    { key: 'category', label: 'Category', sample: 'Hardware' },
    { key: 'priority', label: 'Priority', sample: 'High' },
    { key: 'status', label: 'Status', sample: 'In progress' },
    { key: 'assetTag', label: 'Asset tag', sample: 'LAP-00012' },
    { key: 'assetName', label: 'Asset name', sample: 'Dell Latitude 5440' },
    { key: 'reportedBy', label: 'Reported by', sample: 'Rahul Verma' },
    { key: 'assignedTo', label: 'Assigned to', sample: 'IT support' },
    { key: 'createdAt', label: 'Raised on', sample: '17 Dec 2026' },
  ] },
  Vendor: { label: 'Vendor', where: 'Application Master', fields: [
    { key: 'code', label: 'Vendor code', sample: 'V-0042' },
    { key: 'name', label: 'Vendor name', sample: 'Acme Supplies' },
    { key: 'contactName', label: 'Contact', sample: 'Anil Kumar' },
    { key: 'phone', label: 'Phone', sample: '+91 98765 43210' },
    { key: 'email', label: 'Email', sample: 'sales@acme.example' },
    { key: 'taxNumber', label: 'Registration no. 1', sample: '27ABCDE1234F1Z5' },
    { key: 'city', label: 'City', sample: 'Pune' },
    { key: 'state', label: 'State', sample: 'Maharashtra' },
    { key: 'country', label: 'Country', sample: 'India' },
  ] },
};

export const SOURCE_TYPES: SourceType[] = ['Asset', 'Location', 'Department', 'Ticket', 'Vendor', 'Form'];

/** The fields a template can use: the source's own (or the form's), then the common ones. */
export function fieldsFor(source: SourceType, formFields?: FormField[]): FieldInfo[] {
  if (source === 'Form') {
    const own = (formFields ?? []).filter((f) => !f.hidden).map((f) => ({ key: f.code, label: f.label, sample: f.label }));
    return [{ key: 'recordNo', label: 'Record no.', sample: 'REC-000101' }, ...own, ...COMMON];
  }
  return [...SOURCES[source].fields, ...COMMON];
}

export function sampleValues(fields: FieldInfo[]): Record<string, string> {
  return Object.fromEntries(fields.map((f) => [f.key, f.sample]));
}

/** Replaces {field} placeholders with values; unknown fields become empty. */
export function resolveText(template: string | undefined, values: Record<string, string | null | undefined>): string {
  return (template ?? '').replace(/\{([A-Za-z0-9_.]+)\}/g, (_, key: string) => values[key] ?? '');
}

export const toMm = (value: number, unit: Unit) => (unit === 'in' ? value * 25.4 : value);
export const fromMm = (mm: number, unit: Unit) => (unit === 'in' ? mm / 25.4 : mm);
export const round = (n: number, step = 0.5) => Math.round(n / step) * step;

export const BARCODE_TYPES: { id: BarcodeType; label: string; hint: string }[] = [
  { id: 'code128', label: 'Code 128', hint: 'Letters, digits and symbols. Best for asset tags.' },
  { id: 'code39', label: 'Code 39', hint: 'Capital letters, digits and - . $ / + %.' },
  { id: 'ean13', label: 'EAN-13', hint: '12 or 13 digits.' },
  { id: 'upca', label: 'UPC-A', hint: '11 or 12 digits.' },
  { id: 'interleaved2of5', label: 'ITF (Interleaved 2 of 5)', hint: 'An even number of digits.' },
  { id: 'datamatrix', label: 'Data Matrix', hint: 'Small square 2D code.' },
  { id: 'pdf417', label: 'PDF417', hint: 'Wide 2D code that holds a lot of text.' },
];

export const LABEL_SIZES: { label: string; unit: Unit; w: number; h: number }[] = [
  { label: '38 × 25 mm', unit: 'mm', w: 38, h: 25 },
  { label: '50 × 25 mm', unit: 'mm', w: 50, h: 25 },
  { label: '70 × 40 mm', unit: 'mm', w: 70, h: 40 },
  { label: '100 × 50 mm', unit: 'mm', w: 100, h: 50 },
  { label: '100 × 150 mm', unit: 'mm', w: 100, h: 150 },
  { label: '2 × 1 in', unit: 'in', w: 2, h: 1 },
  { label: '4 × 3 in', unit: 'in', w: 4, h: 3 },
  { label: '4 × 6 in', unit: 'in', w: 4, h: 6 },
];

export const A4 = { w: 210, h: 297 };

export function parseDesign(json: string | null | undefined): LabelDesign {
  if (!json) return { elements: [] };
  try {
    const d = JSON.parse(json) as Partial<LabelDesign>;
    return { elements: Array.isArray(d.elements) ? d.elements.filter((e) => e && typeof e.id === 'string') : [] };
  } catch {
    return { elements: [] };
  }
}

export function parseLayout(json: string | null | undefined): PageLayout {
  if (!json) return { mode: 'roll' };
  try {
    const l = JSON.parse(json) as Partial<SheetLayout> & { mode?: string };
    if (l.mode === 'sheet') {
      return { mode: 'sheet', columns: Math.max(1, Number(l.columns) || 1), rows: Math.max(1, Number(l.rows) || 1),
        marginTop: Number(l.marginTop) || 0, marginLeft: Number(l.marginLeft) || 0, gapX: Number(l.gapX) || 0, gapY: Number(l.gapY) || 0 };
    }
  } catch { /* fall through */ }
  return { mode: 'roll' };
}

/** How many labels fit on an A4 sheet for a label size (mm), with 10 mm margins and 3 mm gaps. */
export function fitSheet(wMm: number, hMm: number): SheetLayout {
  const columns = Math.max(1, Math.floor((A4.w - 20 + 3) / (wMm + 3)));
  const rows = Math.max(1, Math.floor((A4.h - 20 + 3) / (hMm + 3)));
  const marginLeft = Math.max(0, (A4.w - columns * wMm - (columns - 1) * 3) / 2);
  const marginTop = Math.max(0, (A4.h - rows * hMm - (rows - 1) * 3) / 2);
  return { mode: 'sheet', columns, rows, marginTop: round(marginTop, 0.1), marginLeft: round(marginLeft, 0.1), gapX: 3, gapY: 3 };
}

let seq = 0;
export const newId = () => `e${Date.now().toString(36)}${(seq++).toString(36)}`;

/** A new element of a type, placed near the top left and sized to fit the label. */
export function newElement(type: ElementType, labelW: number, labelH: number, field?: FieldInfo): LabelElement {
  const id = newId();
  const s = Math.min(labelW, labelH);
  switch (type) {
    case 'text': return { id, type, x: 2, y: 2, w: Math.min(40, labelW - 4), h: 5, text: field ? `{${field.key}}` : 'Text', fontSize: 9, align: 'left' };
    case 'barcode': return { id, type, x: 2, y: 2, w: Math.min(40, labelW - 4), h: Math.min(12, labelH - 4), text: field ? `{${field.key}}` : '{assetTag}', barcodeType: 'code128', showText: false };
    case 'qr': return { id, type, x: 2, y: 2, w: Math.max(8, s - 6), h: Math.max(8, s - 6), text: field ? `{${field.key}}` : '{url}', ecc: 'M' };
    case 'image': return { id, type, x: 2, y: 2, w: 12, h: 8, companyLogo: true };
    case 'line': return { id, type, x: 2, y: labelH / 2, w: labelW - 4, h: 0.3, stroke: 0.3 };
    case 'box': return { id, type, x: 1, y: 1, w: labelW - 2, h: labelH - 2, stroke: 0.3 };
  }
}

/** Starter designs offered when a template is created. */
export function starterDesign(kind: 'blank' | 'qr' | 'barcode', source: SourceType, wMm: number, hMm: number, formFields?: FormField[]): LabelDesign {
  if (kind === 'blank') return { elements: [] };
  const fields = fieldsFor(source, formFields);
  const key = fields[0]?.key ?? 'code';
  const second = fields[1]?.key;
  if (kind === 'qr') {
    const q = Math.max(8, Math.min(hMm - 4, wMm / 2));
    const tx = q + 4;
    return { elements: [
      { id: newId(), type: 'qr', x: 2, y: (hMm - q) / 2, w: q, h: q, text: '{url}', ecc: 'M' },
      { id: newId(), type: 'text', x: tx, y: 2, w: Math.max(10, wMm - tx - 2), h: hMm * 0.2, text: '{company}', fontSize: 8, bold: true },
      ...(second ? [{ id: newId(), type: 'text' as const, x: tx, y: 2 + hMm * 0.25, w: Math.max(10, wMm - tx - 2), h: hMm * 0.2, text: `{${second}}`, fontSize: 7 }] : []),
      { id: newId(), type: 'text', x: tx, y: hMm * 0.62, w: Math.max(10, wMm - tx - 2), h: hMm * 0.3, text: `{${key}}`, fontSize: Math.max(6, Math.min(10, Math.round((wMm - tx) / 3.3 * 2) / 2)), bold: true },
    ] };
  }
  return { elements: [
    { id: newId(), type: 'text', x: 2, y: 1.5, w: wMm - 4, h: hMm * 0.2, text: '{company}', fontSize: 8, bold: true, align: 'center' },
    { id: newId(), type: 'barcode', x: 3, y: hMm * 0.27, w: wMm - 6, h: hMm * 0.45, text: `{${key}}`, barcodeType: 'code128', showText: false },
    { id: newId(), type: 'text', x: 2, y: hMm * 0.76, w: wMm - 4, h: hMm * 0.2, text: `{${key}}`, fontSize: 9, bold: true, align: 'center' },
  ] };
}

/** Labels laid out on pages: one per page on a roll, or rows × columns on a sheet, starting at a position. */
export function paginate<T>(items: T[], layout: PageLayout, startAt = 1): (T | null)[][] {
  if (layout.mode === 'roll') return items.map((i) => [i]);
  const per = layout.columns * layout.rows;
  const cells: (T | null)[] = [...Array<null>(Math.max(0, Math.min(per - 1, startAt - 1))).fill(null), ...items];
  const pages: (T | null)[][] = [];
  for (let i = 0; i < cells.length; i += per) pages.push(cells.slice(i, i + per));
  return pages;
}
