import { useId, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { qs, type TreeMasterRoute, type TreeNode } from '../api/platform';
import { useDebounced } from './ui';

/** A code box that suggests departments or locations as you type (code or name prefix). */
export function CodePicker({ master, value, onChange, label, disabled }: { master: TreeMasterRoute; value: string; onChange: (code: string) => void; label: string; disabled?: boolean }) {
  const id = useId();
  const [focused, setFocused] = useState(false);
  const term = useDebounced(value.trim(), 250);
  const found = useQuery({
    queryKey: ['tree-search', master, term],
    queryFn: () => api.get<TreeNode[]>(`/platform/${master}/search${qs({ q: term, top: 10 })}`),
    enabled: focused && term.length >= 1,
  });
  return (
    <label className="field">
      <span className="label">{label}</span>
      <input className="input" list={id} value={value} disabled={disabled} onFocus={() => setFocused(true)} onChange={(e) => onChange(e.target.value.toUpperCase())} placeholder="Type a code or name" />
      <datalist id={id}>
        {found.data?.map((n) => (
          <option key={n.code} value={n.code}>{n.name}{n.parentPath ? ` (${n.parentPath})` : ''}</option>
        ))}
      </datalist>
    </label>
  );
}
