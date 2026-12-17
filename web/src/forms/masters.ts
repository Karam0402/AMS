import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { qs } from '../api/platform';
import type { LookupItem, LookupListDetails } from '../api/types';

/**
 * The shared master lists. Every module and every Form Builder dropdown reads these one lists,
 * served live from their master tables (Core.Location, Core.Department, Core.Category, Core.Status, Core.Vendor, Core.Branch, Core.Model).
 */
export const MASTER_LISTS = {
  locations: 'SYS_LOCATIONS',
  departments: 'SYS_DEPARTMENTS',
  categories: 'SYS_ASSET_CATEGORIES',
  statuses: 'SYS_STATUSES',
  vendors: 'SYS_VENDORS',
  branches: 'SYS_BRANCHES',
  models: 'SYS_MODELS',
} as const;

export type MasterKind = keyof typeof MASTER_LISTS;

/** Where each master list is maintained. */
export const MASTER_HOME: Record<string, { label: string; to: string }> = {
  SYS_LOCATIONS: { label: 'Organisation › Locations', to: '/admin/organisation?tab=locations' },
  SYS_DEPARTMENTS: { label: 'Organisation › Departments', to: '/admin/organisation?tab=departments' },
  SYS_ASSET_CATEGORIES: { label: 'Organisation › Categories', to: '/admin/organisation?tab=categories' },
  SYS_STATUSES: { label: 'Organisation › Statuses', to: '/admin/organisation?tab=statuses' },
  SYS_VENDORS: { label: 'Organisation › Vendors', to: '/admin/organisation?tab=vendors' },
  SYS_BRANCHES: { label: 'Organisation › Branches', to: '/admin/organisation?tab=branches' },
  SYS_MODELS: { label: 'Organisation › Models', to: '/admin/organisation?tab=models' },
};

export const isSystemList = (code: string | null | undefined) => !!code && code.startsWith('SYS_');

/** Lists searched on the server: they can hold hundreds of thousands of items and are never loaded whole. */
export const SERVER_SEARCH_LISTS: ReadonlySet<string> = new Set(['SYS_LOCATIONS', 'SYS_DEPARTMENTS']);
export const isServerSearch = (code: string | null | undefined) => !!code && SERVER_SEARCH_LISTS.has(code);
export const SEARCH_TOP = 50;

/** Query key of one dropdown list. Saving a master invalidates ['lookup'] so every dropdown refreshes. */
export const lookupKey = (code: string) => ['lookup', code] as const;

/** One dropdown list's items (all, active and inactive, in display order). */
export function useLookupList(code: string | null | undefined) {
  return useQuery({
    queryKey: lookupKey(code ?? ''),
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}`),
    enabled: !!code,
    staleTime: 60_000,
    select: byOrder,
  });
}

const byOrder = (d: LookupListDetails): LookupItem[] => [...d.items].sort((a, b) => a.sortOrder - b.sortOrder);

/** Matches of a search in a server-searched list (top level when the term is empty). */
export function useLookupSearch(code: string | null | undefined, term: string, enabled = true) {
  return useQuery({
    queryKey: ['lookup', code ?? '', 'q', term],
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}${qs({ q: term || undefined, top: SEARCH_TOP })}`),
    enabled: !!code && enabled,
    staleTime: 60_000,
    placeholderData: (previous) => previous,
    select: byOrder,
  });
}

/** Exact items by code (e.g. the saved values of a form), so their names show without loading the list. */
export function useLookupCodes(code: string | null | undefined, codes: string[]) {
  const wanted = [...new Set(codes.filter(Boolean))].sort();
  return useQuery({
    queryKey: ['lookup', code ?? '', 'codes', wanted.join(',')],
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}${qs({ codes: wanted.join(',') })}`),
    enabled: !!code && wanted.length > 0,
    staleTime: 60_000,
    select: byOrder,
  });
}
