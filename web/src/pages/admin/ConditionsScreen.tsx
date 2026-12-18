import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { qs } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { ChangedCell, MasterHistory, MasterToolbar, SortTh, sortRows, type MasterView, type SortState } from '../../components/MasterParts';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { ActiveChip, CodeField } from './CategoriesScreen';
import { useT } from '../../i18n';

export const CONDITION_MANAGE = 'Platform.Organization.Manage';
const MANAGE = CONDITION_MANAGE;
/** Condition codes are stored on every asset, which holds at most 20 characters. */
const CONDITION_CODE = /^[A-Z0-9][A-Z0-9._-]{0,19}$/;

/** One asset condition (Core.Condition). */
export interface ConditionItem {
  code: string; name: string; description?: string | null; isDamaged: boolean; sortOrder: number; isActive: boolean; assetCount: number;
  changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

function hit(term: string, ...texts: (string | null | undefined)[]): boolean {
  const t = term.trim().toLocaleLowerCase();
  return !t || texts.some((x) => !!x && x.toLocaleLowerCase().includes(t));
}

/** The condition master (Core.Condition): New, Good, Fair, Poor, Damaged and any the organisation adds. Flat, in display order. */
export function ConditionsScreen() {
  const t = useT();
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<ConditionItem | 'new' | null>(null);
  const list = useQuery({ queryKey: ['conditions', inactive], queryFn: () => api.get<ConditionItem[]>(`/platform/conditions${qs({ includeInactive: inactive })}`) });
  const all = list.data ?? [];
  const rows = sortRows(all.filter((c) => hit(search, c.code, c.name, c.description)), sort, (c, by) => ({
    name: c.name, code: c.code, order: c.sortOrder, damaged: c.isDamaged, assets: c.assetCount, active: c.isActive, changed: c.changedAt,
  })[by]);
  const nextOrder = all.reduce((m, c) => Math.max(m, c.sortOrder), 0) + 10;
  return (
    <>
      <MasterToolbar plural="conditions" singular="condition" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>{t('masters.condition.newCondition', 'New condition')}</button>}
      </MasterToolbar>
      {view === 'history' && <MasterHistory module="Platform" entityType="Condition" noun="conditions" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label={t('masters.condition.condition', 'Condition')} by="name" sort={sort} onSort={setSort} />
                <SortTh label={t('common.code', 'Code')} by="code" sort={sort} onSort={setSort} />
                <SortTh label={t('common.order', 'Order')} by="order" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.condition.countsAsDamaged', 'Counts as damaged')} by="damaged" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.condition.assets', 'Assets')} by="assets" sort={sort} onSort={setSort} />
                <SortTh label={t('common.status', 'Status')} by="active" sort={sort} onSort={setSort} />
                <SortTh label={t('common.lastChanged', 'Last changed')} by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((c) => (
                  <tr key={c.code} tabIndex={0} onClick={() => setOpen(c)} onKeyDown={(e) => e.key === 'Enter' && setOpen(c)}>
                    <td><strong>{c.name}</strong>{c.description && <div className="help">{c.description}</div>}</td>
                    <td className="num">{c.code}</td>
                    <td>{c.sortOrder}</td>
                    <td>{c.isDamaged ? 'Yes' : 'No'}</td>
                    <td>{c.assetCount}</td>
                    <td><ActiveChip active={c.isActive} /></td>
                    <td><ChangedCell by={c.changedBy} at={c.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">{t('masters.condition.noConditionsYetAddConditions', 'No conditions yet. Add conditions such as New, Good or Damaged.')}</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No condition matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <ConditionDialog item={open === 'new' ? null : open} nextOrder={nextOrder} onClose={() => setOpen(null)} />}
    </>
  );
}

export function ConditionDialog({ item, nextOrder, onClose, onSaved }: { item: ConditionItem | null; nextOrder?: number; onClose: () => void; onSaved?: (code: string) => void }) {
  const t = useT();
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({
    code: item?.code ?? '', name: item?.name ?? '', description: item?.description ?? '', isDamaged: item?.isDamaged ?? false,
    sortOrder: String(item?.sortOrder ?? nextOrder ?? 100), isActive: item?.isActive ?? true,
  });
  const blank = (s: string) => s.trim() || null;
  const order = Number(f.sortOrder);
  const orderOk = Number.isInteger(order) && order >= 0 && order <= 100000;
  const save = useMutation({
    mutationFn: () => api.put(`/platform/conditions/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), description: blank(f.description), isDamaged: f.isDamaged, sortOrder: order, isActive: f.isActive, rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['conditions'] });
      await queryClient.invalidateQueries({ queryKey: ['lookup'] });
      await queryClient.invalidateQueries({ queryKey: ['master-history'] });
      onSaved?.(f.code);
      onClose();
    },
  });
  return (
    <Dialog title={item ? item.name : 'New condition'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button><button type="button" className="btn primary" disabled={save.isPending || !CONDITION_CODE.test(f.code) || !f.name.trim() || !orderOk} onClick={() => save.mutate()}>{t('common.save', 'Save')}</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label={t('common.sections', 'Sections')} />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code: code.slice(0, 20) })} locked={!!item} />
            <label className="field"><span className="label">{t('masters.condition.conditionName', 'Condition name')}<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={100} placeholder={t('masters.condition.forExampleDamaged', 'For example Damaged')} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <label className="field"><span className="label">{t('masters.condition.displayOrder', 'Display order')}</span><input className="input" type="number" min={0} max={100000} step={1} value={f.sortOrder} disabled={!canManage} onChange={(e) => setF({ ...f, sortOrder: e.target.value })} /><span className="help">{t('masters.condition.lowerNumbersComeFirstIn', 'Lower numbers come first in dropdowns.')}</span></label>
          </div>
          <label className="field"><span className="label">{t('common.description', 'Description')}</span><textarea className="textarea" value={f.description} disabled={!canManage} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isDamaged} disabled={!canManage} onChange={(e) => setF({ ...f, isDamaged: e.target.checked })} /> Counts as damaged (asset audits flag items found in this condition)</label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> {t('common.active', 'Active')}</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Platform" entityType="Condition" entityId={item.code} />}
    </Dialog>
  );
}
