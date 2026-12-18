import { useQueries } from '@tanstack/react-query';
import { api } from '../api/client';
import { qs } from '../api/platform';
import type { FormDefinition, LookupListDetails, RecordData } from '../api/types';
import { isServerSearch, useDataLabel } from './masters';

/**
 * Loads every dropdown list a form uses. Returns list code → items (code → label).
 * Very large lists (locations, departments) are never loaded whole: pass the records being shown and only the codes
 * they use are fetched, so their names can be displayed.
 */
export function useLookups(def: FormDefinition | undefined, records: (RecordData | null | undefined)[] = []): Map<string, Map<string, string>> {
  const fields = (def?.fields ?? []).filter((f) => !!f.lookupList);
  const codes = [...new Set(fields.map((f) => f.lookupList!))].sort();
  const wanted = (list: string) => {
    const found = new Set<string>();
    for (const f of fields.filter((x) => x.lookupList === list)) {
      for (const r of records) {
        const v = r?.[f.code];
        for (const c of Array.isArray(v) ? v : [v]) if (typeof c === 'string' && c) found.add(c);
      }
    }
    return [...found].sort().slice(0, 500);
  };
  const queries = codes.map((code) => {
    const remote = isServerSearch(code);
    const only = remote ? wanted(code) : [];
    return {
      queryKey: remote ? ['lookup', code, 'codes', only.join(',')] : ['lookup', code],
      queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${encodeURIComponent(code)}${remote ? qs({ codes: only.join(',') }) : ''}`),
      enabled: !remote || only.length > 0,
      staleTime: 60_000,
    };
  });
  const results = useQueries({ queries });
  const label = useDataLabel();
  const map = new Map<string, Map<string, string>>();
  results.forEach((r, i) => {
    if (r.data) {
      // Inactive items keep their names so saved values still read well.
      map.set(codes[i]!, new Map([...r.data.items].sort((a, b) => a.sortOrder - b.sortOrder).map((it) => [it.code, label(codes[i], it.code, it.label)])));
    }
  });
  return map;
}
