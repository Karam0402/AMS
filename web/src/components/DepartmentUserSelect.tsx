import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import type { AssigneeItem } from '../api/asset';
import { qs } from '../api/platform';
import { SearchSelect, type SelectItem } from './SearchSelect';
import { useDebounced } from './ui';

/** Active users, searched on the server. With a department code: that department's users plus users with no department.
 *  With atMyLocation: users at the signed-in user's location plus users with no location. */
export function fetchDepartmentUsers(opts: { search?: string; userNames?: string; departmentCode?: string; atMyLocation?: boolean }) {
  return api.get<AssigneeItem[]>(`/asset/assignees${qs({ search: opts.search || undefined, userNames: opts.userNames || undefined, departmentCode: opts.departmentCode || undefined, atMyLocation: opts.atMyLocation ? 'true' : undefined })}`);
}

/**
 * When the department changes, clears a chosen user who is not in it (users with no department always fit).
 * Only a change made on the screen clears the user: a saved record that opens with a mismatch is left as it is.
 */
export function useClearUserOutsideDepartment(departmentCode: string, userName: string, clear: () => void) {
  const initial = useRef(departmentCode);
  const changed = departmentCode !== initial.current;
  const fit = useQuery({
    queryKey: ['assignees', 'fit', departmentCode, userName],
    queryFn: () => fetchDepartmentUsers({ userNames: userName, departmentCode }),
    enabled: changed && !!departmentCode && !!userName,
    staleTime: 30_000,
  });
  const clearRef = useRef(clear);
  clearRef.current = clear;
  useEffect(() => {
    if (changed && departmentCode && userName && fit.data && fit.data.length === 0) clearRef.current();
  }, [changed, departmentCode, userName, fit.data]);
}

/**
 * A user dropdown filtered by department. With no department: all active users. With one: users of that department
 * plus users whose department is empty in the user master. Changing the department clears a user who no longer fits.
 * Reuse it on any screen that has a Department field next to a user field.
 */
export function DepartmentUserSelect({ label, departmentCode, atMyLocation, value, onChange, required, disabled, known, error, emptyLabel = 'Nobody', placeholder = 'Choose a user' }: {
  label: string;
  departmentCode?: string;
  /** Offer only users at the signed-in user's location, plus users whose location is empty in the user master. */
  atMyLocation?: boolean;
  value: string;
  onChange: (userName: string) => void;
  required?: boolean;
  disabled?: boolean;
  known?: AssigneeItem;
  error?: string;
  emptyLabel?: string;
  placeholder?: string;
}) {
  const department = departmentCode ?? '';
  const [term, setTerm] = useState('');
  const [opened, setOpened] = useState(false);
  const debounced = useDebounced(term.trim(), 250);
  const found = useQuery({
    queryKey: ['assignees', 'dept', department, !!atMyLocation, debounced],
    queryFn: () => fetchDepartmentUsers({ search: debounced, departmentCode: department, atMyLocation }),
    enabled: opened,
    staleTime: 60_000,
  });
  const current = useQuery({
    queryKey: ['assignees', 'names', value],
    queryFn: () => fetchDepartmentUsers({ userNames: value }),
    enabled: !!value && known?.userName !== value,
    staleTime: 60_000,
  });
  useClearUserOutsideDepartment(department, value, () => onChange(''));
  const toItem = (u: AssigneeItem): SelectItem => ({ code: u.userName, label: u.displayName, hint: u.userName });
  const knownItems = [...(known ? [toItem(known)] : []), ...(current.data ?? []).map(toItem)];
  return (
    <div className="field">
      <span className="label">{label}{required && <span className="req">*</span>}</span>
      <SearchSelect
        items={opened ? (found.data ?? []).map(toItem) : undefined}
        loading={found.isFetching}
        value={value}
        onChange={onChange}
        emptyLabel={emptyLabel}
        placeholder={placeholder}
        invalid={!!error}
        disabled={disabled}
        onOpen={() => setOpened(true)}
        onTermChange={setTerm}
        known={knownItems}
        more={(found.data?.length ?? 0) >= 50}
      />
      {error && <span className="error-text">{error}</span>}
    </div>
  );
}

/** Several active users, searched on the server (for example the people copied on a transfer). */
export function UsersMultiSelect({ label, value, onChange, help, placeholder }: {
  label: string;
  value: string[];
  onChange: (userNames: string[]) => void;
  help?: string;
  placeholder?: string;
}) {
  const [term, setTerm] = useState('');
  const [opened, setOpened] = useState(false);
  const debounced = useDebounced(term.trim(), 250);
  const found = useQuery({
    queryKey: ['assignees', 'all', debounced],
    queryFn: () => fetchDepartmentUsers({ search: debounced }),
    enabled: opened,
    staleTime: 60_000,
  });
  const names = value.join(',');
  const current = useQuery({
    queryKey: ['assignees', 'names', names],
    queryFn: () => fetchDepartmentUsers({ userNames: names }),
    enabled: value.length > 0,
    staleTime: 60_000,
  });
  const toItem = (u: AssigneeItem): SelectItem => ({ code: u.userName, label: u.displayName, hint: u.userName });
  return (
    <div className="field">
      <span className="label">{label}</span>
      <SearchSelect
        multiple
        items={opened ? (found.data ?? []).map(toItem) : undefined}
        loading={found.isFetching}
        value={value}
        onChange={onChange}
        placeholder={placeholder}
        onOpen={() => setOpened(true)}
        onTermChange={setTerm}
        known={(current.data ?? []).map(toItem)}
        more={(found.data?.length ?? 0) >= 50}
      />
      {help && <span className="help">{help}</span>}
    </div>
  );
}
