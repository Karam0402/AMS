import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { ACCESS_LEVELS, type PermissionInfo, type ProductLevels, type RoleDetails, type RoleListItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';

const ROLE_CODE = /^[A-Z][A-Z0-9_]{1,49}$/;

type RoleState = { code: string; name: string; description: string; permissions: Set<string>; levels: Record<string, number> };

/** "Asset management: Use · Asset audit: View" from "ASSET:2,AUDIT:1". */
function productSummary(levels: string | null | undefined, products: ProductLevels[] | undefined): string {
  if (!levels) return '—';
  return levels.split(',').map((pair) => {
    const [code, level] = pair.split(':');
    return `${products?.find((p) => p.code === code)?.name ?? code}: ${ACCESS_LEVELS[Number(level)] ?? level}`;
  }).join(' · ');
}

/** What the chosen level gives, in a few words. */
function levelHelp(p: ProductLevels, level: number, describe: Map<string, string>): string {
  if (level === 0) return 'No access to this product.';
  const given = p.permissions.filter((x) => x.level <= level);
  const added = p.permissions.filter((x) => x.level === level);
  const shown = (added.length ? added : given).map((x) => describe.get(x.code) ?? x.code);
  return (level > 1 ? `Everything in ${ACCESS_LEVELS[level - 1]}, plus: ` : '') + shown.join('; ') + '.';
}

export function RolesPage() {
  const { can } = useAuth();
  const canManage = can('Platform.Roles.Manage');
  const roles = useQuery({ queryKey: ['roles'], queryFn: () => api.get<RoleListItem[]>('/platform/roles') });
  const products = useQuery({ queryKey: ['product-levels'], queryFn: () => api.get<ProductLevels[]>('/platform/product-levels') });
  const [open, setOpen] = useState<string | null>(null);

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration › Manage User</p>
          <h1 className="page-title">Roles</h1>
          <p className="sub">A role gives an access level in each product: View, Use, Manage or Full. A user with several roles gets the highest level any of them gives.</p>
        </div>
        {canManage && <div className="actions"><button type="button" className="btn primary" onClick={() => setOpen('')}>New role</button></div>}
      </div>
      <ErrorAlert error={roles.error} />
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Role</th><th>Description</th><th>Products</th><th>Permissions</th><th>Users</th></tr></thead>
          <tbody>
            {roles.data?.map((r) => (
              <tr key={r.code} className="clickable" onClick={() => setOpen(r.code)}>
                <td><button type="button" className="row-link" onClick={() => setOpen(r.code)}>{r.name}</button><div className="help num">{r.code}{r.isSystem && ' · built in'}</div></td>
                <td>{r.description}</td>
                <td>{r.isAdministrator ? 'Full in every product' : productSummary(r.productLevels, products.data)}</td>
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
  const products = useQuery({ queryKey: ['product-levels'], queryFn: () => api.get<ProductLevels[]>('/platform/product-levels') });
  const [state, setState] = useState<RoleState | null>(code ? null : { code: '', name: '', description: '', permissions: new Set(), levels: {} });
  if (code && role.data && !state) {
    setState({
      code: role.data.code, name: role.data.name, description: role.data.description ?? '', permissions: new Set(role.data.permissions),
      levels: Object.fromEntries(role.data.products.map((p) => [p.product, p.level])),
    });
  }
  const [customising, setCustomising] = useState<Set<string>>(new Set());

  const describe = useMemo(() => new Map((catalogue.data ?? []).map((p) => [p.code, p.description])), [catalogue.data]);
  /** Permissions in no product (platform-only, forms, endpoints), still given one by one. */
  const others = useMemo(() => {
    const inProducts = new Set((products.data ?? []).flatMap((p) => p.permissions.map((x) => x.code)));
    const m = new Map<string, PermissionInfo[]>();
    for (const p of catalogue.data ?? []) if (!inProducts.has(p.code)) m.set(p.module, [...(m.get(p.module) ?? []), p]);
    return [...m.entries()];
  }, [catalogue.data, products.data]);
  /** Permissions the chosen levels already give. */
  const fromLevels = useMemo(() => {
    const s = new Set<string>();
    for (const p of products.data ?? []) for (const x of p.permissions) if (x.level <= (state?.levels[p.code] ?? 0)) s.add(x.code);
    return s;
  }, [products.data, state?.levels]);

  const locked = !canManage || !!role.data?.isAdministrator;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/roles/${state!.code}`, {
      name: state!.name.trim(),
      description: state!.description.trim() || null,
      products: Object.entries(state!.levels).filter(([, level]) => level > 0).map(([product, level]) => ({ product, level })),
      permissions: [...state!.permissions].filter((p) => !fromLevels.has(p)),
      rowVersion: role.data?.rowVersion ?? null,
    }),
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
  const setLevel = (product: string, level: number) => setState((s) => (s ? { ...s, levels: { ...s.levels, [product]: level } } : s));
  const flipCustomise = (product: string) => setCustomising((c) => {
    const next = new Set(c);
    if (next.has(product)) next.delete(product); else next.add(product);
    return next;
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
      <ErrorAlert error={role.error ?? catalogue.error ?? products.error ?? save.error ?? remove.error} />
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
          {code && <Tabs tabs={[{ id: 'permissions', label: 'Products' }, { id: 'users', label: `Users (${role.data?.users.length ?? 0})` }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Role sections" />}
          {tab === 'permissions' && (
            role.data?.isAdministrator ? <p className="note">The administrator role always has every permission, including ones added by later updates.</p> : (
              <>
                <p className="help">Pick the access level in each product. A level includes everything of the levels before it. Use Customise only for a role that needs a single extra permission.</p>
                {(products.data ?? []).map((p) => {
                  const level = state.levels[p.code] ?? 0;
                  const top = Math.max(0, ...p.permissions.map((x) => x.level));
                  const extras = p.permissions.filter((x) => x.level > level && state.permissions.has(x.code)).length;
                  const open = customising.has(p.code);
                  return (
                    <fieldset key={p.code} className="perm-group">
                      <legend>{p.name}</legend>
                      <div style={{ display: 'flex', gap: 10, alignItems: 'center', flexWrap: 'wrap' }}>
                        <select className="input" style={{ width: 'auto', minWidth: 140 }} aria-label={`${p.name} access`} disabled={locked} value={level} onChange={(e) => setLevel(p.code, Number(e.target.value))}>
                          {ACCESS_LEVELS.map((name, i) => (i <= top ? <option key={name} value={i}>{name}</option> : null))}
                        </select>
                        <span className="help" style={{ flex: 1 }}>{levelHelp(p, level, describe)}{extras > 0 && ` + ${extras} extra`}</span>
                        {p.permissions.length > 0 && <button type="button" className="btn small" onClick={() => flipCustomise(p.code)}>{open ? 'Hide' : 'Customise'}</button>}
                      </div>
                      {open && p.permissions.map((x) => {
                        const inLevel = x.level <= level;
                        return (
                          <label key={x.code} className="check">
                            <input type="checkbox" disabled={locked || inLevel} checked={inLevel || state.permissions.has(x.code)} onChange={(e) => toggle(x.code, e.target.checked)} />
                            <span>{describe.get(x.code) ?? x.code} <span className="help num">{x.code}</span>{' '}
                              <span className="help">{inLevel ? `in ${ACCESS_LEVELS[level]}` : `from ${ACCESS_LEVELS[x.level]}`}</span></span>
                          </label>
                        );
                      })}
                    </fieldset>
                  );
                })}
                {others.length > 0 && (
                  <details>
                    <summary className="help">Other permissions, outside any product ({others.reduce((n, [, items]) => n + items.filter((x) => state.permissions.has(x.code)).length, 0)} given)</summary>
                    {others.map(([module, items]) => (
                      <fieldset key={module} className="perm-group">
                        <legend>{module}</legend>
                        {items.map((x) => (
                          <label key={x.code} className="check">
                            <input type="checkbox" disabled={locked} checked={state.permissions.has(x.code)} onChange={(e) => toggle(x.code, e.target.checked)} />
                            <span>{x.description} <span className="help num">{x.code}</span></span>
                          </label>
                        ))}
                      </fieldset>
                    ))}
                  </details>
                )}
              </>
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
