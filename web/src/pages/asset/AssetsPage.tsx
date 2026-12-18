import { useEffect, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useNavigate, useSearchParams } from 'react-router';
import { api } from '../../api/client';
import { StatusChip, dateOnly, money, type AssetListItem } from '../../api/asset';
import { qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { MasterSelect } from '../../components/SearchSelect';
import { MASTER_LISTS, useConditions, useDataLabel } from '../../forms/masters';
import { ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';
import { PrintLabelsDialog } from '../../labels/LazyPrint';
import { BulkBar, RowCheckbox, SelectAllCheckbox, selCell, useSelection } from '../../components/BulkSelect';
import { useT } from '../../i18n';
import { BulkMoveDialog, bulkSkipReason, type BulkAssetAction } from './BulkMoveDialog';
import { assetRows } from '../../labels/rows';

const PAGE_SIZE = 25;

/** The asset register: search and filters on the left of the table, a register button on top. Filters live in the URL so a view can be shared. */
export function AssetsPage() {
  const { can, user } = useAuth();
  const navigate = useNavigate();
  const { label: conditionLabel } = useConditions();
  const dataLabel = useDataLabel();
  const [printing, setPrinting] = useState<AssetListItem[] | null>(null);
  const t = useT();
  const selection = useSelection<AssetListItem>((a) => a.assetTag);
  const [bulk, setBulk] = useState<BulkAssetAction | null>(null);
  const fits = (action: BulkAssetAction) => selection.items.filter((a) => !bulkSkipReason(action, a, t)).length;
  const bulkAction = (id: BulkAssetAction, label: string, permission: string, extra: { danger?: boolean; primary?: boolean } = {}) => {
    const n = fits(id);
    return {
      id, label: n === selection.count ? label : `${label} (${n})`, onClick: () => setBulk(id), hidden: !can(permission), disabled: n === 0, ...extra,
      title: n === 0 ? t('bulk.asset.noneFit', 'None of the selected assets can take this step.') : n < selection.count ? t('bulk.asset.someFit', '{{n}} of {{count}} selected assets can take this step; the rest will be skipped.', { n, count: selection.count }) : undefined,
    };
  };
  const [params, setParams] = useSearchParams();
  const [showFilters, setShowFilters] = useState(false);
  const get = (k: string) => params.get(k) ?? '';
  const page = Number(params.get('page') ?? '1') || 1;
  const set = (patch: Record<string, string>) => {
    const next = new URLSearchParams(params);
    for (const [k, v] of Object.entries(patch)) {
      if (v) next.set(k, v);
      else next.delete(k);
    }
    if (!('page' in patch)) next.delete('page');
    setParams(next, { replace: true });
  };
  const [search, setSearch] = useState(get('search'));
  const term = useDebounced(search.trim());
  useEffect(() => {
    if (term !== (params.get('search') ?? '')) set({ search: term });
    // Only the debounced text drives this; the URL is read fresh each time.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [term]);

  const filters = {
    search: get('search'),
    categoryCode: get('category'),
    statusCode: get('status'),
    locationCode: get('location'),
    departmentCode: get('department'),
    warrantyWithinDays: get('warranty'),
    sortBy: get('sort') || 'Recent',
  };
  const assets = useQuery({
    queryKey: ['assets', filters, page],
    queryFn: () => api.get<PagedList<AssetListItem>>(`/asset/assets${qs({ ...filters, page, pageSize: PAGE_SIZE })}`),
    placeholderData: keepPreviousData,
  });
  // Keep selected rows up to date with what the server last sent (a status may have changed since they were picked).
  useEffect(() => {
    const fresh = assets.data?.items.filter(selection.has);
    if (fresh?.length) selection.setMany(fresh, true);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [assets.data]);
  const active = ['category', 'status', 'location', 'department', 'warranty'].filter((k) => get(k)).length;

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Assets</p>
          <h1 className="page-title">Asset register</h1>
          <p className="sub">Every asset with where it is, who has it and its warranty. Open one to allocate, transfer, send to repair or dispose of it.</p>
        </div>
        <div className="actions">
          <button type="button" className="btn" disabled={!assets.data?.items.length} onClick={() => setPrinting(assets.data?.items ?? [])} title="Print barcode labels for the assets on this page">Print labels</button>
          {can('Asset.Assets.Manage') && <button type="button" className="btn primary" onClick={() => navigate('/assets/new')}>Add asset</button>}
        </div>
      </div>

      <div className="toolbar">
        <SearchBox busy={assets.isFetching} value={search} onChange={setSearch} placeholder="Search tag, name, serial number or model" label="Search assets" />
        <div style={{ width: 200 }}><MasterSelect master="statuses" emptyLabel="All statuses" value={get('status')} onChange={(v) => set({ status: v })} /></div>
        <select className="select" aria-label="Sort by" value={get('sort') || 'Recent'} onChange={(e) => set({ sort: e.target.value === 'Recent' ? '' : e.target.value })} style={{ width: 170 }}>
          <option value="Recent">Newest first</option>
          <option value="Tag">Asset tag</option>
          <option value="Name">Name</option>
          <option value="Warranty">Warranty ending soonest</option>
        </select>
        <button type="button" className="btn" aria-expanded={showFilters} onClick={() => setShowFilters(!showFilters)}>More filters{active > (get('status') ? 1 : 0) ? ` (${active - (get('status') ? 1 : 0)})` : ''}</button>
        {active > 0 && <button type="button" className="btn" onClick={() => { setSearch(''); setParams(new URLSearchParams(), { replace: true }); }}>Clear</button>}
      </div>

      {showFilters && (
        <div className="panel filter-panel">
          <MasterSelect master="categories" label="Category (includes sub-categories)" emptyLabel="All categories" value={get('category')} onChange={(v) => set({ category: v })} />
          <MasterSelect master="locations" label="Location (includes everything inside)" emptyLabel="All locations" value={get('location')} onChange={(v) => set({ location: v })} />
          <MasterSelect master="departments" label="Department (includes sub-departments)" emptyLabel="All departments" value={get('department')} onChange={(v) => set({ department: v })} />
          <label className="field">
            <span className="label">Warranty ends within</span>
            <select className="select" value={get('warranty')} onChange={(e) => set({ warranty: e.target.value })}>
              <option value="">Any time</option>
              <option value="30">30 days</option>
              <option value="60">60 days</option>
              <option value="90">90 days</option>
              <option value="180">6 months</option>
            </select>
          </label>
        </div>
      )}

      <ErrorAlert error={assets.error} />
      <BulkBar selection={selection} noun={t('bulk.asset.noun', 'assets')} actions={[
        bulkAction('Allocate', t('bulk.asset.allot', 'Allot'), 'Asset.Assets.Move', { primary: true }),
        bulkAction('Transfer', t('bulk.asset.transfer', 'Transfer'), 'Asset.Assets.Move'),
        bulkAction('Dispose', t('bulk.asset.dispose', 'Discard / dispose'), 'Asset.Assets.Dispose', { danger: true }),
        { id: 'labels', label: t('bulk.asset.labels', 'Generate labels'), onClick: () => setPrinting(selection.items) },
      ]} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead>
            <tr><th className="sel-col"><SelectAllCheckbox selection={selection} items={assets.data?.items ?? []} /></th><th>Asset</th><th>Category</th><th>Status</th><th>Brand / model</th><th>Transferred to</th><th>Location</th><th>Warranty end</th><th style={{ textAlign: 'right' }}>Purchase price</th></tr>
          </thead>
          <tbody>
            {assets.data?.items.map((a) => (
              <tr key={a.assetTag} tabIndex={0} className={selection.has(a) ? 'selected' : undefined} onClick={() => navigate(`/assets/${encodeURIComponent(a.assetTag)}`)} onKeyDown={(e) => e.key === 'Enter' && navigate(`/assets/${encodeURIComponent(a.assetTag)}`)}>
                <td {...selCell}><RowCheckbox selection={selection} item={a} /></td>
                <td><div className="num">{a.assetTag}</div><div>{a.name}</div>{a.serialNumber && <div className="help">SN {a.serialNumber}</div>}</td>
                <td>{a.categoryName}</td>
                <td><StatusChip status={a.status} name={a.statusName && dataLabel(MASTER_LISTS.statuses, a.statusCode, a.statusName)} /><div className="help">{conditionLabel(a.condition)}</div></td>
                <td>{a.brandName ?? <span className="help">–</span>}{a.modelName && <div className="help">{a.modelName}</div>}</td>
                <td>{a.assignedUserDisplayName ?? <span className="help">Nobody</span>}<div className="help">{a.departmentName}</div></td>
                <td>{a.locationName ?? <span className="help">Not set</span>}</td>
                <td className={warrantyClass(a.warrantyExpiry)}>{dateOnly(a.warrantyExpiry)}</td>
                <td style={{ textAlign: 'right' }}>{money(a.purchaseCost, a.currencyCode)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {assets.data?.items.length === 0 && (
          <div className="empty">{active || filters.search ? 'No assets match these filters.' : 'No assets registered yet.'}</div>
        )}
        {assets.isLoading && <div className="empty">Loading assets…</div>}
      </div>
      {assets.data && <Pager busy={assets.isFetching} page={page} pageSize={PAGE_SIZE} total={assets.data.total} onPage={(p) => set({ page: String(p) })} />}

      {printing && <PrintLabelsDialog source="Asset" rows={assetRows(printing, user?.tenantName ?? '')} onClose={() => setPrinting(null)} />}
      {bulk && <BulkMoveDialog action={bulk} assets={selection.items} onClose={() => setBulk(null)} onDone={(saved) => { setBulk(null); selection.remove(saved); }} />}
    </>
  );
}

function warrantyClass(expiry: string | null | undefined): string | undefined {
  if (!expiry) return undefined;
  const days = (new Date(expiry).getTime() - Date.now()) / 86_400_000;
  if (days < 0) return 'muted';
  return days <= 30 ? 'warn-text' : undefined;
}
