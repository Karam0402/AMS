/**
 * Amounts with their currency symbol, from the currencies master (Core.Currency, Platform › Currencies).
 * The symbol and decimals come from the master, so changing ₹ there changes every screen. Amounts are never converted:
 * an amount saved in a currency shows that currency's symbol; an amount with no currency (dashboard totals) shows the
 * user's own currency, or the organisation's.
 */
import { useQuery } from '@tanstack/react-query';
import { api } from './client';

export interface Currency {
  code: string;
  name: string;
  symbol: string;
  decimalPlaces: number;
  sortOrder: number;
  isActive: boolean;
  rowVersion: string;
}

const STORE = 'ams.currencies';
let table = new Map<string, Currency>();
let preferred: string | null = null;
try {
  const saved = JSON.parse(localStorage.getItem(STORE) ?? '[]') as Currency[];
  table = new Map(saved.map((c) => [c.code, c]));
} catch { /* nothing saved yet */ }

function remember(list: Currency[]) {
  table = new Map(list.map((c) => [c.code, c]));
  try { localStorage.setItem(STORE, JSON.stringify(list)); } catch { /* storage full or off */ }
}

/** The symbol of a currency (₹ for INR); the code itself when the master does not know it. */
export function currencySymbol(code?: string | null): string {
  const c = code ?? preferred;
  if (!c) return '';
  return table.get(c)?.symbol ?? c;
}

/** An amount with its symbol, e.g. ₹1,25,000.00 or CHF 120.00. No currency: the user's own currency. */
export function formatMoney(v: number | null | undefined, currency?: string | null): string {
  if (v === null || v === undefined || Number.isNaN(v)) return '';
  const code = currency ?? preferred;
  const known = code ? table.get(code) : undefined;
  const digits = known?.decimalPlaces ?? 2;
  let number: string;
  try {
    number = new Intl.NumberFormat(undefined, { minimumFractionDigits: digits, maximumFractionDigits: digits }).format(v);
  } catch {
    number = v.toFixed(digits);
  }
  const symbol = code ? known?.symbol ?? code : '';
  if (!symbol) return number;
  // A symbol ending in a letter (CHF, Rs, Mex$ aside) reads better with a space.
  return /\p{L}$/u.test(symbol) ? `${symbol} ${number}` : `${symbol}${number}`;
}

/** The active currencies with symbols and decimals. */
export function useCurrencies() {
  return useQuery({ queryKey: ['currencies', 'active'], queryFn: () => api.get<Currency[]>('/currencies'), staleTime: 10 * 60_000 });
}

/** Keeps the symbols and the user's currency up to date for formatMoney. Called once in the layout. */
let synced: Currency[] | undefined;
export function useCurrencySync(userCurrency: string | null | undefined): number {
  const list = useCurrencies();
  preferred = userCurrency ?? null;
  if (list.data && list.data !== synced) {
    synced = list.data;
    remember(list.data);
  }
  return list.dataUpdatedAt;
}
