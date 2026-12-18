import { useState } from 'react';
import { useParams } from 'react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs, type TaxGroupItem, type TaxRateItem } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { ChangedCell, MasterHistory, MasterToolbar, SortTh, sortRows, type MasterView, type SortState } from '../../components/MasterParts';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { ActiveChip, CODE, CodeField } from './CategoriesScreen';
import { useT } from '../../i18n';

/*
  Tax settings (Core.TaxGroup, Core.TaxRate), under Administration › Manage Tax. A tax group (for example GST)
  holds tax rates (for example CGST 9%). Each has its own menu item so it can have its own permission later.
*/

const MANAGE = 'Platform.Organization.Manage';

function hit(term: string, ...texts: (string | null | undefined)[]): boolean {
  const t = term.trim().toLocaleLowerCase();
  return !t || texts.some((x) => !!x && x.toLocaleLowerCase().includes(t));
}

async function refresh(queryClient: ReturnType<typeof useQueryClient>) {
  await queryClient.invalidateQueries({ queryKey: ['tax-groups'] });
  await queryClient.invalidateQueries({ queryKey: ['tax-rates'] });
  await queryClient.invalidateQueries({ queryKey: ['master-history'] });
}

const PAGES = {
  rates: { title: 'Tax Rates', sub: 'Each tax rate is a percentage in one tax group, for example CGST 9% in GST.' },
  groups: { title: 'Tax Groups', sub: 'Groups of tax rates, for example GST or VAT.' },
} as const;

export function TaxPage() {
  const t = useT();
  const { kind } = useParams();
  const page = kind === 'groups' ? 'groups' : 'rates';
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">{t('masters.tax.administrationManageTax', 'Administration › Manage Tax')}</p>
          <h1 className="page-title">{PAGES[page].title}</h1>
          <p className="sub">{PAGES[page].sub}</p>
        </div>
      </div>
      {page === 'rates' ? <TaxRatesScreen /> : <TaxGroupsScreen />}
    </>
  );
}

const pct = (n: number) => `${n.toLocaleString(undefined, { maximumFractionDigits: 3 })}%`;

// ---------- Tax groups ----------

function TaxGroupsScreen() {
  const t = useT();
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<TaxGroupItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['tax-groups', inactive], queryFn: () => api.get<TaxGroupItem[]>(`/platform/tax-groups${qs({ includeInactive: inactive })}`) });
  const all = list.data ?? [];
  const rows = sortRows(all.filter((g) => hit(search, g.code, g.name)), sort, (g, by) => ({
    name: g.name, code: g.code, rates: g.rateCount, active: g.isActive, changed: g.changedAt,
  })[by]);
  return (
    <>
      <MasterToolbar plural="tax groups" singular="tax group" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>{t('masters.tax.newTaxGroup', 'New tax group')}</button>}
      </MasterToolbar>
      {view === 'history' && <MasterHistory module="Platform" entityType="TaxGroup" noun="tax groups" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label={t('masters.tax.taxGroup', 'Tax group')} by="name" sort={sort} onSort={setSort} />
                <SortTh label={t('common.code', 'Code')} by="code" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.tax.taxRates', 'Tax rates')} by="rates" sort={sort} onSort={setSort} />
                <SortTh label={t('common.status', 'Status')} by="active" sort={sort} onSort={setSort} />
                <SortTh label={t('common.lastChanged', 'Last changed')} by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((g) => (
                  <tr key={g.code} tabIndex={0} onClick={() => setOpen(g)} onKeyDown={(e) => e.key === 'Enter' && setOpen(g)}>
                    <td><strong>{g.name}</strong></td>
                    <td className="num">{g.code}</td>
                    <td>{g.rateCount}</td>
                    <td><ActiveChip active={g.isActive} /></td>
                    <td><ChangedCell by={g.changedBy} at={g.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">{t('masters.tax.noTaxGroupsYetAdd', 'No tax groups yet. Add groups such as GST or VAT.')}</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No tax group matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <TaxGroupDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function TaxGroupDialog({ item, onClose }: { item: TaxGroupItem | null; onClose: () => void }) {
  const t = useT();
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({ code: item?.code ?? '', name: item?.name ?? '', isActive: item?.isActive ?? true });
  const save = useMutation({
    mutationFn: () => api.put(`/platform/tax-groups/${encodeURIComponent(f.code)}`, { name: f.name.trim(), isActive: f.isActive, rowVersion: item?.rowVersion ?? null }),
    onSuccess: async () => { await refresh(queryClient); onClose(); },
  });
  return (
    <Dialog title={item ? item.name : 'Add tax group'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>{t('common.save', 'Save')}</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label={t('common.sections', 'Sections')} />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">{t('masters.tax.taxGroupName', 'Tax group name')}<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} placeholder={t('masters.tax.forExampleGst', 'For example GST')} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
          </div>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> {t('common.active', 'Active')}</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="TaxGroup" entityId={item.code} />}
    </Dialog>
  );
}

// ---------- Tax rates ----------

function TaxRatesScreen() {
  const t = useT();
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<TaxRateItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['tax-rates', inactive], queryFn: () => api.get<TaxRateItem[]>(`/platform/tax-rates${qs({ includeInactive: inactive })}`) });
  const all = list.data ?? [];
  const rows = sortRows(all.filter((r) => hit(search, r.code, r.name, r.taxGroupName)), sort, (r, by) => ({
    name: r.name, code: r.code, rate: r.ratePercent, group: r.taxGroupName, active: r.isActive, changed: r.changedAt,
  })[by]);
  return (
    <>
      <MasterToolbar plural="tax rates" singular="tax rate" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} searchHint={t('masters.tax.findATaxRateBy', 'Find a tax rate by code, name or tax group')} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>{t('masters.tax.newTaxRate', 'New tax rate')}</button>}
      </MasterToolbar>
      {view === 'history' && <MasterHistory module="Platform" entityType="TaxRate" noun="tax rates" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label={t('masters.tax.taxName', 'Tax name')} by="name" sort={sort} onSort={setSort} />
                <SortTh label={t('common.code', 'Code')} by="code" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.tax.taxRate', 'Tax rate (%)')} by="rate" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.tax.taxGroup', 'Tax group')} by="group" sort={sort} onSort={setSort} />
                <SortTh label={t('common.status', 'Status')} by="active" sort={sort} onSort={setSort} />
                <SortTh label={t('common.lastChanged', 'Last changed')} by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((r) => (
                  <tr key={r.code} tabIndex={0} onClick={() => setOpen(r)} onKeyDown={(e) => e.key === 'Enter' && setOpen(r)}>
                    <td><strong>{r.name}</strong></td>
                    <td className="num">{r.code}</td>
                    <td className="num">{pct(r.ratePercent)}</td>
                    <td>{r.taxGroupName}</td>
                    <td><ActiveChip active={r.isActive} /></td>
                    <td><ChangedCell by={r.changedBy} at={r.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">{t('masters.tax.noTaxRatesYetAdd', 'No tax rates yet. Add a tax group first, then its rates.')}</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No tax rate matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <TaxRateDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function TaxRateDialog({ item, onClose }: { item: TaxRateItem | null; onClose: () => void }) {
  const t = useT();
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const groups = useQuery({ queryKey: ['tax-groups', false], queryFn: () => api.get<TaxGroupItem[]>('/platform/tax-groups') });
  const [f, setF] = useState({ code: item?.code ?? '', name: item?.name ?? '', rate: item ? String(item.ratePercent) : '', group: item?.taxGroupCode ?? '', isActive: item?.isActive ?? true });
  const rate = Number(f.rate);
  const rateBad = f.rate.trim() !== '' && (!Number.isFinite(rate) || rate < 0 || rate > 100 || !/^\d{1,3}(\.\d{1,3})?$/.test(f.rate.trim()));
  const save = useMutation({
    mutationFn: () => api.put(`/platform/tax-rates/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), ratePercent: rate, taxGroupCode: f.group, isActive: f.isActive, rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await refresh(queryClient); onClose(); },
  });
  // Keep the current group selectable even if it has been made inactive.
  const options = [...(groups.data ?? [])];
  if (item && !options.some((g) => g.code === item.taxGroupCode)) options.push({ code: item.taxGroupCode, name: `${item.taxGroupName} (inactive)` } as TaxGroupItem);
  const ready = CODE.test(f.code) && !!f.name.trim() && f.rate.trim() !== '' && !rateBad && !!f.group;
  return (
    <Dialog title={item ? item.name : 'Add tax rate'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button><button type="button" className="btn primary" disabled={save.isPending || !ready} onClick={() => save.mutate()}>{t('common.save', 'Save')}</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label={t('common.sections', 'Sections')} />}
      <ErrorAlert error={save.error ?? groups.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">{t('masters.tax.taxName', 'Tax name')}<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} placeholder={t('masters.tax.forExampleCgst9', 'For example CGST 9%')} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <label className="field">
              <span className="label">Tax rate (%)<span className="req">*</span></span>
              <input className="input num" type="number" min={0} max={100} step="0.001" inputMode="decimal" value={f.rate} disabled={!canManage} aria-invalid={rateBad} placeholder={t('masters.tax.forExample9', 'For example 9')} onChange={(e) => setF({ ...f, rate: e.target.value })} />
              {rateBad && <span className="error-text">{t('masters.tax.aPercentageFrom0To', 'A percentage from 0 to 100, with at most 3 decimals.')}</span>}
            </label>
            <label className="field">
              <span className="label">{t('masters.tax.taxGroupName', 'Tax group name')}<span className="req">*</span></span>
              <select className="select" value={f.group} disabled={!canManage} onChange={(e) => setF({ ...f, group: e.target.value })}>
                <option value="">{t('masters.tax.selectAnOption', 'Select an option')}</option>
                {options.map((g) => <option key={g.code} value={g.code}>{g.name}</option>)}
              </select>
              {groups.data?.length === 0 && <span className="help">{t('masters.tax.noTaxGroupsYetAdd2', 'No tax groups yet. Add one under Tax Groups first.')}</span>}
            </label>
          </div>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> {t('common.active', 'Active')}</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="TaxRate" entityId={item.code} />}
    </Dialog>
  );
}
