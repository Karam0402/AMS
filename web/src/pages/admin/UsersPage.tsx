import { useState, type FormEvent } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { PagedList } from '../../api/types';
import { ACCESS_LEVELS, localTime, qs, type EffectiveAccess, type RoleListItem, type UserDetails, type UserListItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { SessionsList } from '../../components/AccountDialogs';
import { MasterSelect, SearchSelect, type SelectItem } from '../../components/SearchSelect';
import { SCREENS, useLanguageOptions, useCurrencyOptions, useLanguageName, timeZoneOptions } from '../../api/regional';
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

/** The user's access once their saved roles are combined: for each product the highest level any role gives. */
function EffectiveAccessPanel({ id }: { id: string }) {
  const access = useQuery({ queryKey: ['user-access', id], queryFn: () => api.get<EffectiveAccess>(`/platform/users/${id}/access`) });
  return (
    <fieldset className="perm-group">
      <legend>Effective access</legend>
      <ErrorAlert error={access.error} />
      {access.data?.isAdministrator && <p className="note">Administrator: full access to every product.</p>}
      {access.data && !access.data.isAdministrator && (
        <>
          <p className="help">From the saved roles combined. For each product the highest level wins.</p>
          <dl className="kv">
            {access.data.products.map((p) => (
              <div key={p.productCode} style={{ display: 'contents' }}>
                <dt>{p.productName}</dt>
                <dd>{p.level > 0 ? <><strong>{ACCESS_LEVELS[p.level]}</strong>{p.fromRoles && <span className="help"> from {p.fromRoles}</span>}</> : <span className="help">No access</span>}</dd>
              </div>
            ))}
          </dl>
          {access.data.extraPermissions.length > 0 && (
            <>
              <p className="help">Extra permissions given one by one:</p>
              <ul className="plain-list">
                {access.data.extraPermissions.map((x) => <li key={x.permissionCode}>{x.description} <span className="help">from {x.fromRoles}</span></li>)}
              </ul>
            </>
          )}
        </>
      )}
    </fieldset>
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
  const [prefs, setPrefs] = useState<Prefs>(NO_PREFS);
  const set = (patch: Partial<typeof f>) => setF((s) => ({ ...s, ...patch }));
  const create = useMutation({
    mutationFn: () => api.post<{ userId: string }>('/platform/users', {
      ...f,
      email: f.email.trim() || null,
      phone: f.phone.trim() || null,
      departmentCode: f.departmentCode.trim() || null,
      locationCode: f.locationCode.trim() || null,
      ...prefsPayload(prefs),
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
          <MasterSelect canAdd master="locations" label="Primary location" value={f.locationCode} onChange={(v) => set({ locationCode: v })} />
        </div>
        <PreferenceFields value={prefs} onChange={setPrefs} />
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
  const [prefs, setPrefs] = useState<Prefs | null>(null);
  const [roleCodes, setRoleCodes] = useState<string[] | null>(null);
  const [tempPassword, setTempPassword] = useState('');
  const [message, setMessage] = useState<string | null>(null);
  const u = user.data;
  if (u && !form) setForm({ displayName: u.displayName, email: u.email ?? '', phone: u.phone ?? '', departmentCode: u.departmentCode ?? '', locationCode: u.locationCode ?? '', isActive: u.isActive });
  if (u && !roleCodes) setRoleCodes(u.roles.map((r) => r.code));
  if (u && !prefs) setPrefs(prefsOf(u));

  const refresh = async (text: string) => {
    setMessage(text);
    setForm(null);
    setRoleCodes(null);
    setPrefs(null);
    await queryClient.invalidateQueries({ queryKey: ['user', id] });
    await queryClient.invalidateQueries({ queryKey: ['user-access', id] });
    await queryClient.invalidateQueries({ queryKey: ['users'] });
  };
  const save = useMutation({
    mutationFn: () => api.put(`/platform/users/${id}`, { ...form, email: form!.email.trim() || null, phone: form!.phone.trim() || null, departmentCode: form!.departmentCode.trim() || null, locationCode: form!.locationCode.trim() || null, ...prefsPayload(prefs ?? NO_PREFS), rowVersion: u!.rowVersion }),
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
            <MasterSelect canAdd master="locations" label="Primary location" value={form.locationCode} disabled={!canManage} onChange={(v) => setForm({ ...form, locationCode: v })} />
          </div>
          {prefs && (
            <PreferenceFields
              value={prefs}
              onChange={setPrefs}
              disabled={!canManage}
              self={u.userName}
              knownManager={u.reportingManagerUserName ? managerItem({ userName: u.reportingManagerUserName, displayName: u.reportingManagerName ?? u.reportingManagerUserName, email: u.reportingManagerEmail }) : undefined}
              org={{ languageCode: u.organizationLanguageCode, currencyCode: u.organizationCurrencyCode, timeZone: u.organizationTimeZone }}
            />
          )}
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
          <EffectiveAccessPanel id={id} />
        </>
      )}
      {tab === 'sessions' && <SessionsList path={`/platform/users/${id}/sessions`} canRevoke={false} />}
      {tab === 'history' && <HistoryPanel module="Platform" entityType="User" entityId={id} />}
    </Dialog>
  );
}

/** Reporting manager, language, currency, time zone and default screen, as edited on the user screens. Empty = not set. */
type Prefs = { reportingManagerUserName: string; languageCode: string; currencyCode: string; timeZone: string; defaultScreen: string };
const NO_PREFS: Prefs = { reportingManagerUserName: '', languageCode: '', currencyCode: '', timeZone: '', defaultScreen: '' };

function prefsOf(u: UserDetails): Prefs {
  return {
    reportingManagerUserName: u.reportingManagerUserName ?? '',
    languageCode: u.languageCode ?? '',
    currencyCode: u.currencyCode ?? '',
    timeZone: u.timeZone ?? '',
    defaultScreen: u.defaultScreen ?? '',
  };
}

/** The API takes null for "not set": language, currency and time zone then follow the organisation. */
function prefsPayload(p: Prefs) {
  const v = (s: string) => s.trim() || null;
  return { reportingManagerUserName: v(p.reportingManagerUserName), languageCode: v(p.languageCode), currencyCode: v(p.currencyCode), timeZone: v(p.timeZone), defaultScreen: v(p.defaultScreen) };
}

const managerItem = (u: { userName: string; displayName: string; email?: string | null }): SelectItem =>
  ({ code: u.userName, label: u.email ? `${u.displayName} (${u.email})` : u.displayName });

/** Active users of the organisation, searched on the server, shown as "Name (email)". */
function ManagerSelect({ value, onChange, disabled, self, known }: { value: string; onChange: (userName: string) => void; disabled?: boolean; self?: string; known?: SelectItem }) {
  const [opened, setOpened] = useState(false);
  const [term, setTerm] = useState('');
  const debounced = useDebounced(term.trim(), 250);
  const found = useQuery({
    queryKey: ['users', 'managers', debounced],
    queryFn: () => api.get<PagedList<UserListItem>>(`/platform/users${qs({ search: debounced, status: 'active', pageSize: 50 })}`),
    enabled: opened,
    staleTime: 60_000,
  });
  return (
    <SearchSelect
      items={opened ? (found.data?.items ?? []).map(managerItem) : undefined}
      loading={found.isFetching}
      value={value}
      onChange={onChange}
      emptyLabel="No reporting manager"
      placeholder="Select an option"
      disabled={disabled}
      exclude={self ? new Set([self]) : undefined}
      onOpen={() => setOpened(true)}
      onTermChange={setTerm}
      known={known ? [known] : undefined}
      more={(found.data?.items.length ?? 0) >= 50}
    />
  );
}

function PreferenceFields({ value, onChange, disabled, self, knownManager, org }: {
  value: Prefs;
  onChange: (p: Prefs) => void;
  disabled?: boolean;
  self?: string;
  knownManager?: SelectItem;
  /** The organisation's values, shown as the default when the user has none. */
  org?: { languageCode: string; currencyCode?: string | null; timeZone?: string | null };
}) {
  const languageOptions = useLanguageOptions(value.languageCode);
  const currencyItems = useCurrencyOptions(value.currencyCode);
  const languageName = useLanguageName();
  const set = (patch: Partial<Prefs>) => onChange({ ...value, ...patch });
  const orgLabel = (v?: string | null) => (v ? `Organisation default (${v})` : 'Organisation default');
  return (
    <div className="row2">
      <div className="field">
        <span className="label">Reporting manager</span>
        <ManagerSelect value={value.reportingManagerUserName} onChange={(v) => set({ reportingManagerUserName: v })} disabled={disabled} self={self} known={knownManager} />
      </div>
      <div className="field">
        <span className="label">Time zone</span>
        <SearchSelect items={timeZoneOptions(value.timeZone)} value={value.timeZone} onChange={(v) => set({ timeZone: v })} disabled={disabled} emptyLabel={orgLabel(org?.timeZone)} placeholder={orgLabel(org?.timeZone)} />
        <span className="help">Used for PDFs and emails. Dates on screen follow the user's own device. Overrides the organisation time zone.</span>
      </div>
      <div className="field">
        <span className="label">Language</span>
        <SearchSelect items={languageOptions} value={value.languageCode} onChange={(v) => set({ languageCode: v })} disabled={disabled} emptyLabel={orgLabel(org && languageName(org.languageCode))} placeholder={orgLabel(org && languageName(org.languageCode))} />
      </div>
      <div className="field">
        <span className="label">Currency</span>
        <SearchSelect items={currencyItems} value={value.currencyCode} onChange={(v) => set({ currencyCode: v })} disabled={disabled} emptyLabel={orgLabel(org?.currencyCode)} placeholder={orgLabel(org?.currencyCode)} />
        <span className="help">Assets this user adds are priced in it.</span>
      </div>
      <div className="field">
        <span className="label">Default screen</span>
        <SearchSelect items={SCREENS} value={value.defaultScreen} onChange={(v) => set({ defaultScreen: v })} disabled={disabled} emptyLabel="Usual home page" placeholder="Usual home page" />
        <span className="help">Opens after sign-in. Overrides the usual home page.</span>
      </div>
    </div>
  );
}
