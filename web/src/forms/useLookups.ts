import { useQueries } from '@tanstack/react-query';
import { api } from '../api/client';
import type { FormDefinition, LookupListDetails } from '../api/types';

/** Loads every dropdown list a form uses. Returns list code → active items (code → label). */
export function useLookups(def: FormDefinition | undefined): Map<string, Map<string, string>> {
  const codes = [...new Set((def?.fields ?? []).map((f) => f.lookupList).filter((c): c is string => !!c))].sort();
  const results = useQueries({
    queries: codes.map((code) => ({
      queryKey: ['lookup', code],
      queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code)}`),
      staleTime: 60_000,
    })),
  });
  const map = new Map<string, Map<string, string>>();
  results.forEach((r, i) => {
    if (r.data) {
      map.set(
        codes[i]!,
        new Map([...r.data.items].sort((a, b) => a.sortOrder - b.sortOrder).filter((it) => it.isActive).map((it) => [it.code, it.label])),
      );
    }
  });
  return map;
}
