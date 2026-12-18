import { useCallback } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import { qs } from '../api/platform';
import type { LookupItem, LookupListDetails } from '../api/types';

/**
 * The shared master lists. Every module and every Form Builder dropdown reads these one lists,
 * served live from their master tables (Core.Location, Core.Department, Core.Category, Core.Status, Core.Vendor, Core.Brand, Core.Model, Core.Condition).
 */
export const MASTER_LISTS = {
  locations: 'SYS_LOCATIONS',
  departments: 'SYS_DEPARTMENTS',
  categories: 'SYS_ASSET_CATEGORIES',
  statuses: 'SYS_STATUSES',
  vendors: 'SYS_VENDORS',
  brands: 'SYS_BRANDS',
  models: 'SYS_MODELS',
  conditions: 'SYS_CONDITIONS',
} as const;

export type MasterKind = keyof typeof MASTER_LISTS;

/** Where each master list is maintained. */
export const MASTER_HOME: Record<string, { label: string; to: string; menu: string }> = {
  SYS_LOCATIONS: { label: 'Application Master › Locations', to: '/admin/masters/locations', menu: 'ADM_LOCATIONS' },
  SYS_DEPARTMENTS: { label: 'Application Master › Departments', to: '/admin/masters/departments', menu: 'ADM_DEPARTMENTS' },
  SYS_ASSET_CATEGORIES: { label: 'Application Master › Categories', to: '/admin/masters/categories', menu: 'ADM_CATEGORIES' },
  SYS_STATUSES: { label: 'Application Master › Statuses', to: '/admin/masters/statuses', menu: 'ADM_STATUSES' },
  SYS_VENDORS: { label: 'Application Master › Vendors', to: '/admin/masters/vendors', menu: 'ADM_VENDORS' },
  SYS_BRANDS: { label: 'Application Master › Brands', to: '/admin/masters/brands', menu: 'ADM_BRANDS' },
  SYS_MODELS: { label: 'Application Master › Models', to: '/admin/masters/models', menu: 'ADM_MODELS' },
  SYS_CONDITIONS: { label: 'Application Master › Conditions', to: '/admin/masters/conditions', menu: 'ADM_CONDITIONS' },
  SYS_LANGUAGES: { label: 'Platform › Languages', to: '/system/languages', menu: 'PLT_LANGUAGES' },
  SYS_CURRENCIES: { label: 'Platform › Currencies', to: '/system/currencies', menu: 'PLT_CURRENCIES' },
};

/** The application's languages (Core.Language), kept on Platform › Languages and shared by every organisation. */
export const LANGUAGE_LIST = 'SYS_LANGUAGES';

/** The currencies (Core.Currency), kept on Platform › Currencies. Each item's hint is its symbol. */
export const CURRENCY_LIST = 'SYS_CURRENCIES';

export const isSystemList = (code: string | null | undefined) => !!code && code.startsWith('SYS_');

/** Lists searched on the server: they can hold hundreds of thousands of items and are never loaded whole. */
export const SERVER_SEARCH_LISTS: ReadonlySet<string> = new Set(['SYS_LOCATIONS', 'SYS_DEPARTMENTS']);
export const isServerSearch = (code: string | null | undefined) => !!code && SERVER_SEARCH_LISTS.has(code);
export const SEARCH_TOP = 50;

/**
 * Master data in the user's language. An item's name can be translated in the Translation Manager under the key
 * data.<LIST>.<CODE> (for example data.SYS_ASSET_CATEGORIES.LAPTOP); without a translation the name shows as saved.
 * Locations, vendors, brands and models are names of places and companies and are not translated.
 */
const UNTRANSLATED: ReadonlySet<string> = new Set(['SYS_LOCATIONS', 'SYS_VENDORS', 'SYS_BRANDS', 'SYS_MODELS', 'SYS_LANGUAGES', 'SYS_CURRENCIES']);
const KEY_PART = /^[A-Za-z0-9_.-]+$/;
export const dataKey = (list: string | null | undefined, code: string | null | undefined) =>
  list && code && !UNTRANSLATED.has(list) && KEY_PART.test(list) && KEY_PART.test(code) ? `data.${list}.${code}` : null;

/** (list, code, name) → the name in the user's language. */
export function useDataLabel() {
  const { t, i18n } = useTranslation();
  const lang = i18n.language;
  return useCallback((list: string | null | undefined, code: string | null | undefined, name: string) => {
    const key = dataKey(list, code);
    return key && i18n.exists(key) ? t(key) : name;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [t, i18n, lang]);
}

/** The items of a list with their names in the user's language. */
function useTranslatedItems(code: string | null | undefined) {
  const label = useDataLabel();
  return useCallback((d: LookupListDetails): LookupItem[] => {
    const items = byOrder(d);
    return code && dataKey(code, 'X') ? items.map((i) => ({ ...i, label: label(code, i.code, i.label) })) : items;
  }, [label, code]);
}

/** Query key of one dropdown list. Saving a master invalidates ['lookup'] so every dropdown refreshes. */
export const lookupKey = (code: string) => ['lookup', code] as const;

/** One dropdown list's items (all, active and inactive, in display order). */
export function useLookupList(code: string | null | undefined) {
  const select = useTranslatedItems(code);
  return useQuery({
    queryKey: lookupKey(code ?? ''),
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}`),
    enabled: !!code,
    staleTime: 60_000,
    select,
  });
}

const byOrder = (d: LookupListDetails): LookupItem[] => [...d.items].sort((a, b) => a.sortOrder - b.sortOrder);

/** Matches of a search in a server-searched list (top level when the term is empty). */
export function useLookupSearch(code: string | null | undefined, term: string, enabled = true) {
  const select = useTranslatedItems(code);
  return useQuery({
    queryKey: ['lookup', code ?? '', 'q', term],
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}${qs({ q: term || undefined, top: SEARCH_TOP })}`),
    enabled: !!code && enabled,
    staleTime: 60_000,
    placeholderData: (previous) => previous,
    select,
  });
}

/** Exact items by code (e.g. the saved values of a form), so their names show without loading the list. */
export function useLookupCodes(code: string | null | undefined, codes: string[]) {
  const select = useTranslatedItems(code);
  const wanted = [...new Set(codes.filter(Boolean))].sort();
  return useQuery({
    queryKey: ['lookup', code ?? '', 'codes', wanted.join(',')],
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}${qs({ codes: wanted.join(',') })}`),
    enabled: !!code && wanted.length > 0,
    staleTime: 60_000,
    select,
  });
}

/** The asset conditions (Core.Condition) in display order, and a function giving a condition code's name. */
export function useConditions() {
  const list = useLookupList(MASTER_LISTS.conditions);
  const items = list.data ?? [];
  const label = (code: string | null | undefined) => (code ? items.find((i) => i.code === code)?.label ?? code : '');
  return { items, label, isLoading: list.isLoading };
}
