import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import type { LookupItem, LookupListDetails } from '../api/types';

/**
 * The shared master lists. Every module and every Form Builder dropdown reads these one lists,
 * served live from their master tables (Core.Location, Core.Department, Asset.Category).
 */
export const MASTER_LISTS = {
  locations: 'SYS_LOCATIONS',
  departments: 'SYS_DEPARTMENTS',
  categories: 'SYS_ASSET_CATEGORIES',
} as const;

export type MasterKind = keyof typeof MASTER_LISTS;

/** Where each master list is maintained. */
export const MASTER_HOME: Record<string, { label: string; to: string }> = {
  SYS_LOCATIONS: { label: 'Organisation › Locations', to: '/admin/organisation?tab=locations' },
  SYS_DEPARTMENTS: { label: 'Organisation › Departments', to: '/admin/organisation?tab=departments' },
  SYS_ASSET_CATEGORIES: { label: 'Asset setup › Categories', to: '/assets/setup' },
};

export const isSystemList = (code: string | null | undefined) => !!code && code.startsWith('SYS_');

/** Query key of one dropdown list. Saving a master invalidates ['lookup'] so every dropdown refreshes. */
export const lookupKey = (code: string) => ['lookup', code] as const;

/** One dropdown list's items (all, active and inactive, in display order). */
export function useLookupList(code: string | null | undefined) {
  return useQuery({
    queryKey: lookupKey(code ?? ''),
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code!)}`),
    enabled: !!code,
    staleTime: 60_000,
    select: (d): LookupItem[] => [...d.items].sort((a, b) => a.sortOrder - b.sortOrder),
  });
}

export function useMaster(kind: MasterKind) {
  return useLookupList(MASTER_LISTS[kind]);
}
