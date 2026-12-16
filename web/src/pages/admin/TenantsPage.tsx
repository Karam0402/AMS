import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { localTime, type TenantSummary } from '../../api/platform';
import { Dialog, ErrorAlert } from '../../components/ui';

const STATUS: Record<number, string> = { 1: 'Active', 2: 'Suspended', 3: 'Closed' };

/** Platform operator only: every organisation on this AMS installation. */
export function TenantsPage() {
  const queryClient = useQueryClient();
  const tenants = useQuery({ queryKey: ['tenants'], queryFn: () => api.get<TenantSummary[]>('/system/tenants') });
  const [creating, setCreating] = useState(false);
  const setStatus = useMutation({
    mutationFn: ({ code, action }: { code: string; action: 'suspend' | 'reactivate' }) => api.post(`/system/tenants/${code}/${action}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['tenants'] }),
  });
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Platform</p>
          <h1 className="page-title">Organisations on this installation</h1>
          <p className="sub">Each organisation's data is kept apart by the database. Suspending one stops its users signing in; nothing is deleted.</p>
        </div>
        <div className="actions"><button type="button" className="btn primary" onClick={() => setCreating(true)}>New organisation</button></div>
      </div>
      <ErrorAlert error={tenants.error ?? setStatus.error} />
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Code</th><th>Name</th><th>Status</th><th>Active users</th><th>Locations</th><th>Last sign-in</th><th aria-label="Actions" /></tr></thead>
          <tbody>
            {tenants.data?.map((t) => (
              <tr key={t.code}>
                <td className="num">{t.code}</td><td>{t.name}</td>
                <td><span className={t.status === 1 ? 'chip published' : 'chip draft'}>{STATUS[t.status]}</span></td>
                <td>{t.usage?.activeUsers ?? ''}</td><td>{t.usage?.locations.toLocaleString() ?? ''}</td>
                <td>{localTime(t.usage?.lastSignInAt)}</td>
                <td>
                  {t.code !== 'SYSTEM' && t.status === 1 && <button type="button" className="btn small danger" disabled={setStatus.isPending} onClick={() => setStatus.mutate({ code: t.code, action: 'suspend' })}>Suspend</button>}
                  {t.status === 2 && <button type="button" className="btn small" disabled={setStatus.isPending} onClick={() => setStatus.mutate({ code: t.code, action: 'reactivate' })}>Reactivate</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {creating && <NewTenantDialog onClose={() => setCreating(false)} />}
    </>
  );
}

function NewTenantDialog({ onClose }: { onClose: () => void }) {
  const queryClient = useQueryClient();
  const [f, setF] = useState({ code: '', name: '', adminUserName: 'admin', adminDisplayName: 'Administrator', adminEmail: '', temporaryPassword: '' });
  const create = useMutation({
    mutationFn: () => api.post('/system/tenants', { ...f, adminEmail: f.adminEmail || null }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['tenants'] });
      onClose();
    },
  });
  const set = (patch: Partial<typeof f>) => setF((s) => ({ ...s, ...patch }));
  return (
    <Dialog title="New organisation" onClose={onClose} footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={create.isPending || !f.code || !f.name || !f.temporaryPassword} onClick={() => create.mutate()}>Create</button></>}>
      <ErrorAlert error={create.error} />
      <div className="row2">
        <label className="field"><span className="label">Code</span><input className="input mono" value={f.code} onChange={(e) => set({ code: e.target.value.toUpperCase() })} /></label>
        <label className="field"><span className="label">Name</span><input className="input" value={f.name} onChange={(e) => set({ name: e.target.value })} /></label>
        <label className="field"><span className="label">Administrator user name</span><input className="input" value={f.adminUserName} onChange={(e) => set({ adminUserName: e.target.value })} /></label>
        <label className="field"><span className="label">Administrator name</span><input className="input" value={f.adminDisplayName} onChange={(e) => set({ adminDisplayName: e.target.value })} /></label>
        <label className="field"><span className="label">Administrator email</span><input className="input" type="email" value={f.adminEmail} onChange={(e) => set({ adminEmail: e.target.value })} /></label>
        <label className="field"><span className="label">Temporary password</span><input className="input mono" value={f.temporaryPassword} autoComplete="off" onChange={(e) => set({ temporaryPassword: e.target.value })} /></label>
      </div>
      <p className="help">The administrator must change this password at first sign-in, within 72 hours.</p>
    </Dialog>
  );
}
