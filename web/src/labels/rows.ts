/*
  Turns each list's rows into label values: the field keys the designer offers (see SOURCES in model.ts), plus
  {company}, {today} and {url}.
*/
import type { AssetListItem, VendorItem } from '../api/asset';
import type { TicketListItem } from '../api/maintenance';
import type { TreeTableRow } from '../api/platform';
import type { FormField, FormRecord } from '../api/types';
import { displayValue } from '../forms/definition';
import type { LabelRow } from './PrintLabels';

const s = (v: unknown) => (v === null || v === undefined ? '' : String(v));
const day = (iso?: string | null) => (iso ? new Date(iso).toLocaleDateString(undefined, { day: '2-digit', month: 'short', year: 'numeric' }) : '');

function common(company: string, path: string) {
  return { company, today: day(new Date().toISOString()), url: `${window.location.origin}${path}` };
}

export const assetRows = (items: AssetListItem[], company: string): LabelRow[] => items.map((a) => ({
  key: a.assetTag, title: `${a.assetTag} · ${a.name}`,
  values: {
    ...common(company, `/assets/${encodeURIComponent(a.assetTag)}`),
    assetTag: a.assetTag, name: a.name, serialNumber: s(a.serialNumber), category: a.categoryName, type: s(a.typeName), status: s(a.statusName ?? a.status),
    location: s(a.locationName), locationCode: s(a.locationCode), department: s(a.departmentName), assignedTo: s(a.assignedUserDisplayName), warrantyExpiry: day(a.warrantyExpiry),
  },
}));

export const treeRows = (items: TreeTableRow[], master: 'locations' | 'departments', company: string): LabelRow[] => items.map((n) => ({
  key: n.code, title: `${n.code} · ${n.name}`,
  values: {
    ...common(company, `/admin/masters/${master}`),
    code: n.code, name: n.name, parentName: s(n.parentName), parentCode: s(n.parentCode), type: s(n.locationType),
  },
}));

export const ticketRows = (items: TicketListItem[], company: string): LabelRow[] => items.map((t) => ({
  key: t.ticketNo, title: `${t.ticketNo} · ${t.title}`,
  values: {
    ...common(company, `/tickets/${encodeURIComponent(t.ticketNo)}`),
    ticketNo: t.ticketNo, title: t.title, category: t.categoryName, priority: t.priority, status: t.status, assetTag: s(t.assetTag), assetName: s(t.assetName),
    reportedBy: s(t.reportedByName), assignedTo: s(t.assignedUserDisplayName), createdAt: day(t.createdAt),
  },
}));

export const vendorRows = (items: VendorItem[], company: string): LabelRow[] => items.map((v) => ({
  key: v.code, title: `${v.code} · ${v.name}`,
  values: {
    ...common(company, '/admin/masters/vendors'),
    code: v.code, name: v.name, contactName: s(v.contactName), phone: s(v.phone), email: s(v.email), taxNumber: s(v.taxNumber), city: s(v.city), state: s(v.state), country: s(v.country),
  },
}));

export const recordRows = (items: FormRecord[], formCode: string, fields: FormField[], company: string, labels?: (f: FormField) => Map<string, string> | undefined): LabelRow[] => items.map((r) => ({
  key: r.id, title: r.recordNo,
  values: {
    ...common(company, `/records/${encodeURIComponent(formCode)}`),
    recordNo: r.recordNo,
    ...Object.fromEntries(fields.map((f) => [f.code, displayValue(f, r.data[f.code], labels?.(f))])),
  },
}));
