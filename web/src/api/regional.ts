/** Option lists for language, currency, time zone and default screen, shared by organisation settings and the user master. */
import type { SelectItem } from '../components/SearchSelect';
import { CURRENCY_LIST, LANGUAGE_LIST, useLookupList } from '../forms/masters';

/**
 * The language dropdowns read the languages master (Core.Language, Platform › Languages), like Status reads Core.Status.
 * Only active languages are offered; an inactive one already chosen still shows its name.
 */
export function useLanguageOptions(current?: string | null): SelectItem[] {
  const list = useLookupList(LANGUAGE_LIST);
  return (list.data ?? []).filter((l) => l.isActive || l.code === current).map((l) => ({ code: l.code, label: l.label }));
}

/** code → the language's name, from the same master. */
export function useLanguageName() {
  const list = useLookupList(LANGUAGE_LIST);
  return (code: string | null | undefined) => (code ? list.data?.find((l) => l.code === code)?.label ?? code : '');
}

const supported = (key: 'timeZone'): string[] => {
  const intl = Intl as unknown as { supportedValuesOf?: (k: string) => string[] };
  try {
    return intl.supportedValuesOf?.(key) ?? [];
  } catch {
    return [];
  }
};

const FALLBACK_ZONES = ['Asia/Kolkata', 'UTC', 'Asia/Dubai', 'Asia/Singapore', 'Europe/London', 'America/New_York'];

/**
 * The currency dropdowns read the currencies master (Core.Currency, Platform › Currencies), as "INR · Indian Rupee"
 * with the symbol on the right. Only active currencies are offered; an inactive one already chosen still shows.
 */
export function useCurrencyOptions(current?: string | null): SelectItem[] {
  const list = useLookupList(CURRENCY_LIST);
  return (list.data ?? []).filter((c) => c.isActive || c.code === current).map((c) => ({ code: c.code, label: c.label, hint: c.hint }));
}

let zones: SelectItem[] | null = null;
/** IANA time zones, plus "India Standard Time" (the Windows name organisations started with). */
export function timeZoneOptions(current?: string | null): SelectItem[] {
  if (!zones) {
    const list = supported('timeZone');
    zones = ['India Standard Time', ...(list.length ? list : FALLBACK_ZONES)].map((z) => ({ code: z, label: z }));
    if (!zones.some((z) => z.code === 'UTC')) zones.splice(1, 0, { code: 'UTC', label: 'UTC' });
  }
  return current && !zones.some((z) => z.code === current) ? [{ code: current, label: current }, ...zones] : zones;
}

/** Screens a user can open after sign-in. Each needs its own permission; without it the usual home opens instead. */
export const SCREENS: (SelectItem & { permission?: string })[] = [
  { code: '/dashboard', label: 'Dashboard', permission: 'Reporting.Reports.View' },
  { code: '/assets', label: 'Asset register', permission: 'Asset.Assets.Read' },
  { code: '/assets/new', label: 'Add asset', permission: 'Asset.Assets.Manage' },
  { code: '/tickets', label: 'Tickets' },
  { code: '/maintenance/work-orders', label: 'Work orders' },
  { code: '/maintenance/plans', label: 'Maintenance plans' },
  { code: '/audits', label: 'Audit campaigns' },
  { code: '/reports', label: 'Reports', permission: 'Reporting.Reports.View' },
  { code: '/records', label: 'Application setting' },
  { code: '/admin/users', label: 'Users', permission: 'Platform.Users.Read' },
];
