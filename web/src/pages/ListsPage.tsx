import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import { api } from '../api/client';
import type { LookupListDetails, LookupListSummary } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { ErrorAlert } from '../components/ui';

const LIST_CODE = /^[A-Z][A-Z0-9_]{1,49}$/;

export function ListsPage() {
  const { code } = useParams();
  const { can } = useAuth();
  const navigate = useNavigate();
  const lists = useQuery({ queryKey: ['lookups'], queryFn: () => api.get<LookupListSummary[]>('/configuration/lookups') });
  const canManage = can('Configuration.Lookups.Manage');

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Configuration</p>
          <h1 className="page-title">Dropdown lists</h1>
          <p className="sub">Lists feed dropdown and multi-select fields. Records store the item code, so labels can change safely.</p>
        </div>
        {canManage && <div className="actions"><button type="button" className="btn primary" onClick={() => navigate('/lists/new')}>New list</button></div>}
      </div>
      <ErrorAlert error={lists.error} />
      <div className="builder">
        <div className="table-wrap" style={{ flex: '1 1 320px', maxWidth: 420 }}>
          <table className="t">
            <thead><tr><th>List</th><th>Items</th></tr></thead>
            <tbody>
              {lists.data?.map((l) => (
                <tr key={l.code} style={l.code === code ? { background: 'var(--accent-soft)' } : undefined}>
                  <td><Link to={`/lists/${l.code}`}><strong>{l.name}</strong></Link><div className="help num">{l.code}{!l.isActive && ' · inactive'}</div></td>
                  <td>{l.itemCount}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {lists.data?.length === 0 && <div className="empty">No lists yet.</div>}
        </div>
        <div style={{ flex: '3 1 480px', minWidth: 0 }}>
          {code ? <ListEditor key={code} code={code === 'new' ? null : code} canManage={canManage} /> : <div className="panel empty">Choose a list to see or change its items.</div>}
        </div>
      </div>
    </>
  );
}

interface Row { code: string; label: string; isActive: boolean }

function ListEditor({ code, canManage }: { code: string | null; canManage: boolean }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const details = useQuery({
    queryKey: ['lookup', code],
    queryFn: () => api.get<LookupListDetails>(`/configuration/lookups/${code}`),
    enabled: !!code,
  });
  const [state, setState] = useState<{ code: string; name: string; isActive: boolean; rows: Row[] } | null>(code ? null : { code: '', name: '', isActive: true, rows: [{ code: '', label: '', isActive: true }] });
  const location = useLocation();
  const [saved, setSaved] = useState(() => (location.state as { saved?: boolean } | null)?.saved === true);

  if (code && details.data && !state) {
    const d = details.data;
    setState({ code: d.code, name: d.name, isActive: d.isActive, rows: [...d.items].sort((a, b) => a.sortOrder - b.sortOrder).map((i) => ({ code: i.code, label: i.label, isActive: i.isActive })) });
  }

  const save = useMutation({
    mutationFn: () => api.put<LookupListDetails>(`/configuration/lookups/${state!.code}`, {
      name: state!.name.trim(),
      isActive: state!.isActive,
      items: state!.rows.filter((r) => r.code.trim() || r.label.trim()).map((r, i) => ({ code: r.code.trim(), label: r.label.trim(), sortOrder: (i + 1) * 10, isActive: r.isActive })),
    }),
    onSuccess: async (d) => {
      setSaved(true);
      await queryClient.invalidateQueries({ queryKey: ['lookups'] });
      await queryClient.invalidateQueries({ queryKey: ['lookup', d.code] });
      if (!code) navigate(`/lists/${d.code}`, { state: { saved: true } });
    },
  });

  if (details.error) return <ErrorAlert error={details.error} />;
  if (!state) return <div className="panel empty">Loading…</div>;

  const set = (patch: Partial<typeof state>) => { setState({ ...state, ...patch }); setSaved(false); };
  const setRow = (i: number, patch: Partial<Row>) => set({ rows: state.rows.map((r, k) => (k === i ? { ...r, ...patch } : r)) });
  const move = (i: number, d: number) => {
    const rows = [...state.rows];
    const j = i + d;
    if (j < 0 || j >= rows.length) return;
    [rows[i], rows[j]] = [rows[j]!, rows[i]!];
    set({ rows });
  };
  const codeOk = LIST_CODE.test(state.code);
  const ro = !canManage;

  function submit(e: FormEvent) {
    e.preventDefault();
    save.mutate();
  }

  return (
    <form className="panel" onSubmit={submit} style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <h2 className="panel-title">{code ? state.name || code : 'New list'}</h2>
      {saved && <div className="success" role="status">Saved.</div>}
      <ErrorAlert error={save.error} />
      <div className="row2">
        <label className="field"><span className="label">Name</span>
          <input className="input" value={state.name} disabled={ro} maxLength={200} required onChange={(e) => set({ name: e.target.value })} />
        </label>
        <label className="field"><span className="label">Code</span>
          <input className="input mono" value={state.code} disabled={ro || !!code} maxLength={50} aria-invalid={!!state.code && !codeOk}
            onChange={(e) => set({ code: e.target.value.toUpperCase() })} placeholder="LAPTOP_STATUS" required />
          {!code && <span className={state.code && !codeOk ? 'error-text' : 'help'}>Capital letters, digits and underscores, starting with a letter.</span>}
        </label>
      </div>
      <label className="check"><input type="checkbox" checked={state.isActive} disabled={ro} onChange={(e) => set({ isActive: e.target.checked })} />List is active</label>
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Item code</th><th>Label</th><th>Active</th><th><span className="sr-only">Order</span></th></tr></thead>
          <tbody>
            {state.rows.map((r, i) => (
              <tr key={i}>
                <td><input className="input mono" aria-label={`Item ${i + 1} code`} value={r.code} disabled={ro} maxLength={50} onChange={(e) => setRow(i, { code: e.target.value })} /></td>
                <td><input className="input" aria-label={`Item ${i + 1} label`} value={r.label} disabled={ro} maxLength={200} onChange={(e) => setRow(i, { label: e.target.value })} /></td>
                <td><input type="checkbox" aria-label={`Item ${i + 1} active`} checked={r.isActive} disabled={ro} onChange={(e) => setRow(i, { isActive: e.target.checked })} style={{ width: 18, height: 18, accentColor: 'var(--accent)' }} /></td>
                <td style={{ whiteSpace: 'nowrap' }}>
                  <button type="button" className="icon-btn" aria-label={`Move item ${i + 1} up`} disabled={ro || i === 0} onClick={() => move(i, -1)}>↑</button>{' '}
                  <button type="button" className="icon-btn" aria-label={`Move item ${i + 1} down`} disabled={ro || i === state.rows.length - 1} onClick={() => move(i, 1)}>↓</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="help">To retire an item, untick Active. Records that use it keep their value.</p>
      {canManage && (
        <div className="actions" style={{ justifyContent: 'space-between' }}>
          <button type="button" className="btn" onClick={() => set({ rows: [...state.rows, { code: '', label: '', isActive: true }] })}>Add item</button>
          <button type="submit" className="btn primary" disabled={save.isPending || !codeOk || !state.name.trim()}>{save.isPending ? 'Saving…' : 'Save list'}</button>
        </div>
      )}
    </form>
  );
}
