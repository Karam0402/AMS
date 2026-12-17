import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { PermissionInfo, RoleDetails, RoleListItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';

const ROLE_CODE = /^[A-Z][A-Z0-9_]{1,49}$/;

export function RolesPage() {
  const { can } = useAuth();
  const canManage = can('Platform.Roles.Manage');
  const roles = useQuery({ queryKey: ['roles'], queryFn: () => api.get<RoleListItem[]>('/platform/roles') });
  const [open, setOpen] = useState<string | null>(null);

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration › Manage User</p>
          <h1 className="page-title">Roles</h1>
          <p className="sub">A role is a named set of permissions. Users get every permission of every role they hold.</p>
        </div>
        {canManage && <div className="actions"><button type="button" className="btn primary" onClick={() => setOpen('')}>New role</button></div>}
      </div>
      <ErrorAlert error={roles.error} />
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Role</th><th>Description</th><th>Permissions</th><th>Users</th></tr></thead>
          <tbody>
            {roles.data?.map((r) => (
              <tr key={r.code} className="clickable" onClick={() => setOpen(r.code)}>
                <td><button type="button" className="row-link" onClick={() => setOpen(r.code)}>{r.name}</button><div className="help num">{r.code}{r.isSystem && ' · built in'}</div></td>
                <td>{r.description}</td>
                <td>{r.isAdministrator ? 'All (administrator)' : r.permissionCount}</td>
                <td>{r.userCount}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {open !== null && <RoleDialog code={open || null} canManage={canManage} onClose={() => setOpen(null)} />}
    </>
  );
}

function RoleDialog({ code, canManage, onClose }: { code: string | null; canManage: boolean; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'permissions' | 'users' | 'history'>('permissions');
  const role = useQuery({ queryKey: ['role', code], queryFn: () => api.get<RoleDetails>(`/platform/roles/${code}`), enabled: !!code });
  const catalogue = useQuery({ queryKey: ['permissions'], queryFn: () => api.get<PermissionInfo[]>('/platform/permissions') });
  const [state, setState] = useState<{ code: string; name: string; description: string; permissions: Set<string> } | null>(code ? null : { code: '', name: '', description: '', permissions: new Set() });
  if (code && role.data && !state) setState({ code: role.data.code, name: role.data.name, description: role.data.description ?? '', permissions: new Set(role.data.permissions) });

  const groups = useMemo(() => {
    const m = new Map<string, PermissionInfo[]>();
    for (const p of catalogue.data ?? []) m.set(p.module, [...(m.get(p.module) ?? []), p]);
    return [...m.entries()];
  }, [catalogue.data]);

  const locked = !canManage || !!role.data?.isAdministrator;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/roles/${state!.code}`, { name: state!.name.trim(), description: state!.description.trim() || null, permissions: [...state!.permissions], rowVersion: role.data?.rowVersion ?? null }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['roles'] });
      await queryClient.invalidateQueries({ queryKey: ['role', state!.code] });
      onClose();
    },
  });
  const remove = useMutation({
    mutationFn: () => api.delete(`/platform/roles/${code}`),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['roles'] });
      onClose();
    },
  });
  const toggle = (p: string, on: boolean) => setState((s) => {
    if (!s) return s;
    const next = new Set(s.permissions);
    if (on) next.add(p); else next.delete(p);
    return { ...s, permissions: next };
  });
  const codeInvalid = !code && !!state?.code && !ROLE_CODE.test(state.code);

  return (
    <Dialog
      title={code ? (role.data?.name ?? code) : 'New role'}
      onClose={onClose}
      variant="drawer"
      footer={canManage && !role.data?.isAdministrator ? (
        <>
          {code && !role.data?.isSystem && <button type="button" className="btn danger" style={{ marginRight: 'auto' }} disabled={remove.isPending} onClick={() => remove.mutate()}>Delete role</button>}
          <button type="button" className="btn" onClick={onClose}>Cancel</button>
          <button type="button" className="btn primary" disabled={save.isPending || !state?.code || !state?.name.trim() || codeInvalid} onClick={() => save.mutate()}>Save role</button>
        </>
      ) : undefined}
    >
      <ErrorAlert error={role.error ?? catalogue.error ?? save.error ?? remove.error} />
      {state && (
        <>
          <div className="row2">
            <label className="field">
              <span className="label">Code</span>
              <input className="input mono" value={state.code} disabled={!!code} aria-invalid={codeInvalid} onChange={(e) => setState({ ...state, code: e.target.value.toUpperCase() })} placeholder="STORE_MANAGER" />
              {codeInvalid && <span className="error-text">Capital letters, digits and underscore; starts with a letter.</span>}
            </label>
            <label className="field"><span className="label">Name</span><input className="input" value={state.name} disabled={locked} onChange={(e) => setState({ ...state, name: e.target.value })} /></label>
          </div>
          <label className="field"><span className="label">Description</span><input className="input" value={state.description} disabled={locked} onChange={(e) => setState({ ...state, description: e.target.value })} /></label>
          {code && <Tabs tabs={[{ id: 'permissions', label: 'Permissions' }, { id: 'users', label: `Users (${role.data?.users.length ?? 0})` }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Role sections" />}
          {tab === 'permissions' && (
            role.data?.isAdministrator ? <p className="note">The administrator role always has every permission, including ones added by later updates.</p> : (
              groups.map(([module, items]) => (
                <fieldset key={module} className="perm-group">
                  <legend>{module}</legend>
                  {items.map((p) => (
                    <label key={p.code} className="check">
                      <input type="checkbox" disabled={locked} checked={state.permissions.has(p.code)} onChange={(e) => toggle(p.code, e.target.checked)} />
                      <span>{p.description} <span className="help num">{p.code}</span></span>
                    </label>
                  ))}
                </fieldset>
              ))
            )
          )}
          {tab === 'users' && (
            <ul className="plain-list">
              {role.data?.users.map((u) => <li key={u.publicId}>{u.displayName} <span className="help num">{u.userName}</span>{!u.isActive && <span className="chip neutral">Inactive</span>}</li>)}
              {role.data?.users.length === 0 && <li className="help">Nobody holds this role.</li>}
            </ul>
          )}
          {tab === 'history' && code && <HistoryPanel module="Platform" entityType="Role" entityId={code} />}
        </>
      )}
    </Dialog>
  );
}
