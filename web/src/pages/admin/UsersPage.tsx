import { useState, type FormEvent } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { PagedList } from '../../api/types';
import { localTime, qs, type RoleListItem, type UserDetails, type UserListItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { SessionsList } from '../../components/AccountDialogs';
import { MasterSelect } from '../../components/SearchSelect';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';

const PAGE_SIZE = 25;

function statusChip(u: { isActive: boolean; isLockedOut: boolean; mustChangePassword: boolean }) {
  if (!u.isActive) return <span className="chip neutral">Inactive</span>;
  if (u.isLockedOut) return <span className="chip draft">Locked</span>;
  if (u.mustChangePassword) return <span className="chip draft">Temporary password</span>;
  return <span className="chip published">Active</span>;
}

export function UsersPage() {
  const { can } = useAuth();
  const canManage = can('Platform.Users.Manage');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [role, setRole] = useState('');
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const term = useDebounced(search.trim());

  const roles = useQuery({ queryKey: ['roles'], queryFn: () => api.get<RoleListItem[]>('/platform/roles'), enabled: can('Platform.Roles.Read') });
  const users = useQuery({
    queryKey: ['users', term, status, role, page],
    queryFn: () => api.get<PagedList<UserListItem>>(`/platform/users${qs({ search: term, status, role, page, pageSize: PAGE_SIZE })}`),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration › Manage User</p>
          <h1 className="page-title">Users</h1>
          <p className="sub">People who can sign in to your organisation. New users get a temporary password and must change it within 72 hours.</p>
        </div>
        {canManage && <div className="actions"><button type="button" className="btn primary" onClick={() => setCreating(true)}>New user</button></div>}
      </div>
      <div className="filters">
        <SearchBox busy={users.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search by name, user name or email" label="Search users" />
        <select className="select" style={{ width: 170 }} value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} aria-label="Status">
          <option value="">All statuses</option>
          <option value="active">Active</option>
          <option value="inactive">Inactive</option>
          <option value="locked">Locked</option>
        </select>
        {roles.data && (
          <select className="select" style={{ width: 200 }} value={role} onChange={(e) => { setRole(e.target.value); setPage(1); }} aria-label="Role">
            <option value="">All roles</option>
            {roles.data.map((r) => <option key={r.code} value={r.code}>{r.name}</option>)}
          </select>
        )}
      </div>
      <ErrorAlert error={users.error} />
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Name</th><th>User name</th><th>Department</th><th>Roles</th><th>Status</th><th>Last sign-in</th></tr></thead>
          <tbody>
            {users.data?.items.map((u) => (
              <tr key={u.publicId} className="clickable" onClick={() => setOpen(u.publicId)}>
                <td><button type="button" className="row-link" onClick={() => setOpen(u.publicId)}>{u.displayName}</button><div className="help">{u.email}</div></td>
                <td className="num">{u.userName}</td>
                <td>{u.departmentName ?? ''}</td>
                <td>{u.roles}</td>
                <td>{statusChip(u)}</td>
                <td>{u.lastLoginAt ? localTime(u.lastLoginAt) : 'Never'}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {users.data?.items.length === 0 && <div className="empty">No users match.</div>}
        {users.data && <Pager busy={users.isFetching} page={page} pageSize={PAGE_SIZE} total={users.data.total} onPage={setPage} />}
      </div>
      {creating && <NewUserDialog roles={roles.data ?? []} onClose={() => setCreating(false)} onCreated={(id) => { setCreating(false); setOpen(id); }} />}
      {open && <UserDrawer id={open} roles={roles.data ?? []} canManage={canManage} onClose={() => setOpen(null)} />}
    </>
  );
}

function RoleChecks({ roles, value, onChange, disabled }: { roles: RoleListItem[]; value: string[]; onChange: (v: string[]) => void; disabled?: boolean }) {
  return (
    <div className="checks">
      {roles.map((r) => (
        <label key={r.code} className="check">
          <input type="checkbox" disabled={disabled} checked={value.includes(r.code)} onChange={(e) => onChange(e.target.checked ? [...value, r.code] : value.filter((c) => c !== r.code))} />
          <span><strong>{r.name}</strong>{r.description && <span className="help"> {r.description}</span>}</span>
        </label>
      ))}
      {roles.length === 0 && <span className="help">No roles available.</span>}
    </div>
  );
}

function NewUserDialog({ roles, onClose, onCreated }: { roles: RoleListItem[]; onClose: () => void; onCreated: (id: string) => void }) {
  const queryClient = useQueryClient();
  const [f, setF] = useState({ userName: '', displayName: '', email: '', phone: '', departmentCode: '', locationCode: '', temporaryPassword: '', roles: [] as string[] });
  const set = (patch: Partial<typeof f>) => setF((s) => ({ ...s, ...patch }));
  const create = useMutation({
    mutationFn: () => api.post<{ userId: string }>('/platform/users', {
      ...f,
      email: f.email.trim() || null,
      phone: f.phone.trim() || null,
      departmentCode: f.departmentCode.trim() || null,
      locationCode: f.locationCode.trim() || null,
    }),
    onSuccess: async (r) => {
      await queryClient.invalidateQueries({ queryKey: ['users'] });
      onCreated(r.userId);
    },
  });
  function submit(e: FormEvent) {
    e.preventDefault();
    create.mutate();
  }
  return (
    <Dialog title="New user" onClose={onClose} variant="wide" footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="submit" form="new-user" className="btn primary" disabled={create.isPending}>{create.isPending ? 'Creating…' : 'Create user'}</button></>}>
      <form id="new-user" onSubmit={submit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
        <ErrorAlert error={create.error} />
        <div className="row2">
          <label className="field"><span className="label">User name<span className="req">*</span></span><input className="input" value={f.userName} onChange={(e) => set({ userName: e.target.value })} required maxLength={100} /></label>
          <label className="field"><span className="label">Full name<span className="req">*</span></span><input className="input" value={f.displayName} onChange={(e) => set({ displayName: e.target.value })} required maxLength={200} /></label>
          <label className="field"><span className="label">Email</span><input className="input" type="email" value={f.email} onChange={(e) => set({ email: e.target.value })} maxLength={256} /></label>
          <label className="field"><span className="label">Phone</span><input className="input" value={f.phone} onChange={(e) => set({ phone: e.target.value })} maxLength={50} /></label>
          <MasterSelect canAdd master="departments" label="Department" value={f.departmentCode} onChange={(v) => set({ departmentCode: v })} />
          <MasterSelect canAdd master="locations" label="Location" value={f.locationCode} onChange={(v) => set({ locationCode: v })} />
        </div>
        <label className="field">
          <span className="label">Temporary password<span className="req">*</span></span>
          <input className="input mono" value={f.temporaryPassword} onChange={(e) => set({ temporaryPassword: e.target.value })} required autoComplete="off" />
          <span className="help">Give this to the user privately. They must change it at first sign-in, within 72 hours.</span>
        </label>
        <div className="field"><span className="label">Roles</span><RoleChecks roles={roles} value={f.roles} onChange={(v) => set({ roles: v })} /></div>
      </form>
    </Dialog>
  );
}

type UserTab = 'details' | 'roles' | 'sessions' | 'history';

function UserDrawer({ id, roles, canManage, onClose }: { id: string; roles: RoleListItem[]; canManage: boolean; onClose: () => void }) {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<UserTab>('details');
  const user = useQuery({ queryKey: ['user', id], queryFn: () => api.get<UserDetails>(`/platform/users/${id}`) });
  const [form, setForm] = useState<{ displayName: string; email: string; phone: string; departmentCode: string; locationCode: string; isActive: boolean } | null>(null);
  const [roleCodes, setRoleCodes] = useState<string[] | null>(null);
  const [tempPassword, setTempPassword] = useState('');
  const [message, setMessage] = useState<string | null>(null);
  const u = user.data;
  if (u && !form) setForm({ displayName: u.displayName, email: u.email ?? '', phone: u.phone ?? '', departmentCode: u.departmentCode ?? '', locationCode: u.locationCode ?? '', isActive: u.isActive });
  if (u && !roleCodes) setRoleCodes(u.roles.map((r) => r.code));

  const refresh = async (text: string) => {
    setMessage(text);
    setForm(null);
    setRoleCodes(null);
    await queryClient.invalidateQueries({ queryKey: ['user', id] });
    await queryClient.invalidateQueries({ queryKey: ['users'] });
  };
  const save = useMutation({
    mutationFn: () => api.put(`/platform/users/${id}`, { ...form, email: form!.email.trim() || null, phone: form!.phone.trim() || null, departmentCode: form!.departmentCode.trim() || null, locationCode: form!.locationCode.trim() || null, rowVersion: u!.rowVersion }),
    onSuccess: () => refresh('Saved.'),
  });
  const saveRoles = useMutation({ mutationFn: () => api.put(`/platform/users/${id}/roles`, { roles: roleCodes }), onSuccess: () => refresh('Roles saved. The user gets the new permissions within a minute.') });
  const reset = useMutation({ mutationFn: () => api.post(`/platform/users/${id}/reset-password`, { temporaryPassword: tempPassword }), onSuccess: () => { setTempPassword(''); void refresh('Temporary password set. The user must change it at next sign-in; their sessions were signed out.'); } });
  const unlock = useMutation({ mutationFn: () => api.post(`/platform/users/${id}/unlock`), onSuccess: () => refresh('Account unlocked.') });
  const signOutAll = useMutation({ mutationFn: () => api.delete(`/platform/users/${id}/sessions`), onSuccess: () => refresh('All sessions signed out.') });
  const error = user.error ?? save.error ?? saveRoles.error ?? reset.error ?? unlock.error ?? signOutAll.error;

  const tabs: { id: UserTab; label: string }[] = [{ id: 'details', label: 'Details' }, { id: 'roles', label: 'Roles' }];
  if (can('Platform.Sessions.Manage')) tabs.push({ id: 'sessions', label: 'Sessions' });
  tabs.push({ id: 'history', label: 'History' });

  return (
    <Dialog title={u ? u.displayName : 'User'} onClose={onClose} variant="drawer">
      {u && (
        <p className="help">
          <span className="num">{u.userName}</span> · created {localTime(u.createdAt)} · last sign-in {u.lastLoginAt ? localTime(u.lastLoginAt) : 'never'}
          {u.passwordChangedAt && <> · password changed {localTime(u.passwordChangedAt)}</>}
        </p>
      )}
      <Tabs tabs={tabs} value={tab} onChange={(t) => { setTab(t); setMessage(null); }} label="User sections" />
      <ErrorAlert error={error} />
      {message && <div className="success" role="status">{message}</div>}
      {tab === 'details' && form && u && (
        <>
          <div className="row2">
            <label className="field"><span className="label">Full name</span><input className="input" value={form.displayName} disabled={!canManage} onChange={(e) => setForm({ ...form, displayName: e.target.value })} /></label>
            <label className="field"><span className="label">Email</span><input className="input" type="email" value={form.email} disabled={!canManage} onChange={(e) => setForm({ ...form, email: e.target.value })} /></label>
            <label className="field"><span className="label">Phone</span><input className="input" value={form.phone} disabled={!canManage} onChange={(e) => setForm({ ...form, phone: e.target.value })} /></label>
            <div />
            <MasterSelect canAdd master="departments" label="Department" value={form.departmentCode} disabled={!canManage} onChange={(v) => setForm({ ...form, departmentCode: v })} />
            <MasterSelect canAdd master="locations" label="Location" value={form.locationCode} disabled={!canManage} onChange={(v) => setForm({ ...form, locationCode: v })} />
          </div>
          <label className="check"><input type="checkbox" checked={form.isActive} disabled={!canManage} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} /> Active (inactive users cannot sign in)</label>
          {canManage && <div className="actions"><button type="button" className="btn primary" disabled={save.isPending} onClick={() => save.mutate()}>Save changes</button></div>}
          {canManage && (
            <div className="panel" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
              <h3 className="panel-title">Password and access</h3>
              {u.isLockedOut && (
                <div className="actions" style={{ alignItems: 'center' }}>
                  <span className="chip draft">Locked until {localTime(u.lockoutEndUtc)}</span>
                  <button type="button" className="btn small" disabled={unlock.isPending} onClick={() => unlock.mutate()}>Unlock now</button>
                </div>
              )}
              <div className="actions" style={{ alignItems: 'flex-end' }}>
                <label className="field" style={{ flex: 1 }}><span className="label">New temporary password</span><input className="input mono" value={tempPassword} autoComplete="off" onChange={(e) => setTempPassword(e.target.value)} /></label>
                <button type="button" className="btn" disabled={!tempPassword || reset.isPending} onClick={() => reset.mutate()}>Reset password</button>
              </div>
              <div><button type="button" className="btn danger small" disabled={signOutAll.isPending} onClick={() => signOutAll.mutate()}>Sign out of all devices</button></div>
            </div>
          )}
        </>
      )}
      {tab === 'roles' && roleCodes && (
        <>
          <RoleChecks roles={roles} value={roleCodes} onChange={setRoleCodes} disabled={!canManage} />
          {canManage && <div className="actions"><button type="button" className="btn primary" disabled={saveRoles.isPending} onClick={() => saveRoles.mutate()}>Save roles</button></div>}
        </>
      )}
      {tab === 'sessions' && <SessionsList path={`/platform/users/${id}/sessions`} canRevoke={false} />}
      {tab === 'history' && <HistoryPanel module="Platform" entityType="User" entityId={id} />}
    </Dialog>
  );
}
