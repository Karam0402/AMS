import { useId, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { qs, type UserListItem } from '../api/platform';
import type { PagedList } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { useDebounced } from './ui';

/** A user name box that suggests active users as you type (needs permission to read users; otherwise a plain box). */
export function UserPicker({ value, onChange, label, required }: { value: string; onChange: (userName: string) => void; label: string; required?: boolean }) {
  const id = useId();
  const { can } = useAuth();
  const [focused, setFocused] = useState(false);
  const term = useDebounced(value.trim(), 250);
  const found = useQuery({
    queryKey: ['user-search', term],
    queryFn: () => api.get<PagedList<UserListItem>>(`/platform/users${qs({ search: term, status: 'active', pageSize: 10 })}`),
    enabled: focused && term.length >= 1 && can('Platform.Users.Read'),
  });
  return (
    <label className="field">
      <span className="label">{label}{required && <span className="req">*</span>}</span>
      <input className="input" list={id} value={value} onFocus={() => setFocused(true)} onChange={(e) => onChange(e.target.value)} placeholder="Type a user name or display name" autoComplete="off" />
      <datalist id={id}>
        {found.data?.items.map((u) => <option key={u.publicId} value={u.userName}>{u.displayName}</option>)}
      </datalist>
    </label>
  );
}
