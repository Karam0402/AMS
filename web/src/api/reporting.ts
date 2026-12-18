/** Shapes returned by the reporting API, plus value formatting shared by the dashboard and the reports page. */
import { formatMoney } from './currency';

export interface ReportParameter { name: string; label: string; kind: 'Date' | 'Location' | 'Department' | 'Category' | 'Choice' | 'Number' | 'Text'; options?: string[] | null; default?: string | null }
export interface ReportColumn { key: string; header: string; kind: 'Text' | 'Date' | 'DateTime' | 'Money' | 'Number' | 'Decimal' | 'Bool' | 'Percent'; sum: boolean }
export interface ReportInfo { key: string; title: string; module: string; description: string; parameters: ReportParameter[]; columns: ReportColumn[] }
export interface ReportData { report: ReportInfo; filters: string[]; rows: Record<string, unknown>[]; truncated: boolean; limit: number }

export interface Overview {
  totals: {
    totalAssets: number; allocated: number; inStore: number; inRepair: number; lost: number; assetValue: number; warrantyExpiring30: number; newAssets30: number;
    openWorkOrders: number; overdueWorkOrders: number; maintenanceCostThisMonth: number; openTickets: number; breachedTickets: number; activeAudits: number;
    auditAccuracyPercent?: number | null;
  };
  byStatus: { status: string; assets: number }[];
  byCategory: { category: string; assets: number; value: number }[];
  months: { month: string; assetsAdded: number; maintenanceCost: number; ticketsRaised: number; ticketsResolved: number }[];
}

/** An amount with the user's currency symbol (from the currencies master); not converted. */
export const money = (n: number) => formatMoney(n);
export const count = (n: number) => n.toLocaleString();

/** "2026-03" → "Mar 26". */
export function monthLabel(ym: string): string {
  const [y, m] = ym.split('-').map(Number);
  if (!y || !m) return ym;
  return new Date(y, m - 1, 1).toLocaleDateString(undefined, { month: 'short', year: '2-digit' });
}

/** Turns a catalog default (today, -30d, -3m, -1y) into yyyy-mm-dd, like the server does. */
export function resolveDate(value: string | null | undefined): string {
  if (!value) return '';
  const d = new Date();
  const m = /^-(\d+)([dmy])$/.exec(value);
  if (value === 'today') { /* today */ }
  else if (m) {
    const n = Number(m[1]);
    if (m[2] === 'd') d.setDate(d.getDate() - n);
    if (m[2] === 'm') d.setMonth(d.getMonth() - n);
    if (m[2] === 'y') d.setFullYear(d.getFullYear() - n);
  } else return value;
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Formats one cell by its column kind. Dates come from the server in UTC. */
export function formatCell(value: unknown, kind: ReportColumn['kind']): string {
  if (value === null || value === undefined || value === '') return '';
  switch (kind) {
    case 'Money': return money(Number(value));
    case 'Number': return count(Number(value));
    case 'Decimal': return Number(value).toLocaleString(undefined, { maximumFractionDigits: 2 });
    case 'Percent': return `${Number(value).toLocaleString(undefined, { maximumFractionDigits: 1 })}%`;
    case 'Bool': return value === true || value === 1 ? 'Yes' : 'No';
    case 'Date': return String(value).slice(0, 10);
    case 'DateTime': return String(value).replace('T', ' ').slice(0, 16);
    default: return String(value);
  }
}

export const isNumeric = (kind: ReportColumn['kind']) => kind === 'Money' || kind === 'Number' || kind === 'Decimal' || kind === 'Percent';
