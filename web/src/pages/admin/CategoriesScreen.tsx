import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { CategoryItem } from '../../api/asset';
import { qs } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { MasterSelect } from '../../components/SearchSelect';
import { ChangedCell, MasterHistory, MasterToolbar, MemoryTree, SortTh, filterByText, sortRows, treeOrder, type MasterView, type SortState } from '../../components/MasterParts';
import { Dialog, ErrorAlert } from '../../components/ui';
import { useT } from '../../i18n';

export const CODE = /^[A-Z0-9][A-Z0-9._-]{0,49}$/;

export function ActiveChip({ active }: { active: boolean }) {
  const t = useT();
  return active ? <span className="chip published">{t('common.active', 'Active')}</span> : <span className="chip neutral">{t('common.inactive', 'Inactive')}</span>;
}

export function CodeField({ value, onChange, locked }: { value: string; onChange: (v: string) => void; locked: boolean }) {
  const t = useT();
  const invalid = !locked && !!value && !CODE.test(value);
  return (
    <label className="field">
      <span className="label">{t('common.code', 'Code')}<span className="req">*</span></span>
      <input className="input mono" value={value} disabled={locked} aria-invalid={invalid} onChange={(e) => onChange(e.target.value.toUpperCase())} maxLength={50} />
      {invalid && <span className="error-text">Letters, digits and . _ - (up to 50).</span>}
    </label>
  );
}

// ---------- Categories ----------

/** The category master (Core.Category), shown under Application Master. */
export function CategoriesScreen() {
  const t = useT();
  const { can } = useAuth();
  const canManage = can('Asset.Masters.Manage');
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [open, setOpen] = useState<{ item: CategoryItem | null; parent?: string } | null>(null);
  const list = useQuery({ queryKey: ['asset-categories', inactive], queryFn: () => api.get<CategoryItem[]>(`/asset/categories${qs({ includeInactive: inactive })}`) });
  const [sort, setSort] = useState<SortState>(null);
  const rows = sortRows(filterByText(treeOrder(list.data ?? []), search), sort, (c, by) => ({ name: c.name, code: c.code, life: c.usefulLifeMonths, assets: c.assetCount, active: c.isActive, changed: c.changedAt })[by]);
  return (
    <>
      <MasterToolbar plural="categories" singular="category" views={['table', 'tree', 'history']} view={view} onView={setView} search={search} onSearch={setSearch} busy={list.isFetching} inactive={inactive} onInactive={setInactive}>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen({ item: null })}>{t('masters.category.newCategory', 'New category')}</button>}
      </MasterToolbar>
      {view === 'tree' && <MemoryTree items={list.data ?? []} label={t('masters.category.categories', 'Categories')} search={search} maxLevel={4} onOpen={(c) => setOpen({ item: c })} onAddChild={canManage ? (c) => setOpen({ item: null, parent: c.code }) : undefined} />}
      {view === 'history' && <MasterHistory module="Asset" entityType="Category" noun="categories" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label={t('common.category', 'Category')} by="name" sort={sort} onSort={setSort} />
                <SortTh label={t('common.code', 'Code')} by="code" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.category.usefulLife', 'Useful life')} by="life" sort={sort} onSort={setSort} />
                <SortTh label={t('masters.category.assets', 'Assets')} by="assets" sort={sort} onSort={setSort} />
                <SortTh label={t('common.active', 'Active')} by="active" sort={sort} onSort={setSort} />
                <SortTh label={t('common.lastChanged', 'Last changed')} by="changed" sort={sort} onSort={setSort} />
                <th><span className="sr-only">{t('common.actions', 'Actions')}</span></th>
              </tr></thead>
              <tbody>
                {rows.map((c) => (
                  <tr key={c.code} tabIndex={0} onClick={() => setOpen({ item: c })} onKeyDown={(e) => e.key === 'Enter' && setOpen({ item: c })}>
                    {sort
                      ? <td>{c.name}{c.parentCode && <span className="help"> · under {list.data?.find((p) => p.code === c.parentCode)?.name ?? c.parentCode}</span>}</td>
                      : <td style={{ paddingLeft: 16 + (c.level - 1) * 22 }}>{c.level > 1 && <span className="tree-indent">└ </span>}{c.name}</td>}
                    <td className="num">{c.code}</td>
                    <td>{c.usefulLifeMonths ? `${c.usefulLifeMonths} months` : ''}</td>
                    <td>{c.assetCount}</td>
                    <td><ActiveChip active={c.isActive} /></td>
                    <td><ChangedCell by={c.changedBy} at={c.changedAt} /></td>
                    <td className="row-actions">{canManage && c.level < 5 && <button type="button" className="btn tiny" title={`Add a category under ${c.name}`} onClick={(e) => { e.stopPropagation(); setOpen({ item: null, parent: c.code }); }}>{t('common.addBelow', 'Add below')}</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {list.data?.length === 0 && <div className="empty">{t('masters.category.noCategoriesYetStartWith', 'No categories yet. Start with broad groups such as IT, Furniture and Vehicles.')}</div>}
            {!!list.data?.length && rows.length === 0 && <div className="empty">No category matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <CategoryDialog item={open.item} parent={open.parent} all={list.data ?? []} onClose={() => setOpen(null)} />}
    </>
  );
}

export function CategoryDialog({ item, parent, all, onClose, onSaved }: { item: CategoryItem | null; parent?: string; all: CategoryItem[]; onClose: () => void; onSaved?: (code: string) => void }) {
  const t = useT();
  const { can } = useAuth();
  const canManage = can('Asset.Masters.Manage');
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [f, setF] = useState({
    code: item?.code ?? '',
    name: item?.name ?? '',
    parentCode: item?.parentCode ?? parent ?? '',
    usefulLifeMonths: item?.usefulLifeMonths?.toString() ?? '',
    description: item?.description ?? '',
    isActive: item?.isActive ?? true,
  });
  const save = useMutation({
    mutationFn: () => api.put(`/asset/categories/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(),
      parentCode: f.parentCode || null,
      usefulLifeMonths: f.usefulLifeMonths ? Number(f.usefulLifeMonths) : null,
      description: f.description.trim() || null,
      isActive: f.isActive,
      rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['asset-categories'] }); await queryClient.invalidateQueries({ queryKey: ['lookup'] }); await queryClient.invalidateQueries({ queryKey: ['master-history'] }); onSaved?.(f.code); onClose(); },
  });
  // A category cannot sit under itself or its own children, and the tree stops at five levels.
  const descendants = new Set<string>();
  if (item) {
    descendants.add(item.code);
    let grew = true;
    while (grew) {
      grew = false;
      for (const c of all) if (c.parentCode && descendants.has(c.parentCode) && !descendants.has(c.code)) { descendants.add(c.code); grew = true; }
    }
  }
  const notParents = new Set([...descendants, ...all.filter((c) => c.depth >= 5).map((c) => c.code)]);
  return (
    <Dialog title={item ? item.name : parent ? `New category under ${all.find((c) => c.code === parent)?.name ?? parent}` : 'New category'} onClose={onClose} variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim()} onClick={() => save.mutate()}>{t('common.save', 'Save')}</button></> : undefined}>
      {item && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label={t('common.sections', 'Sections')} />}
      <ErrorAlert error={save.error} />
      {tab === 'details' && (
        <>
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            <label className="field"><span className="label">{t('common.name', 'Name')}<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} maxLength={200} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
            <MasterSelect master="categories" label={t('masters.category.parentCategory', 'Parent category')} emptyLabel={t('masters.category.noneTopLevel', 'None (top level)')} exclude={notParents} value={f.parentCode} disabled={!canManage} onChange={(v) => setF({ ...f, parentCode: v })} />
            <label className="field"><span className="label">Useful life (months)</span><input className="input" type="number" min={1} max={1200} value={f.usefulLifeMonths} disabled={!canManage} onChange={(e) => setF({ ...f, usefulLifeMonths: e.target.value })} /></label>
          </div>
          <label className="field"><span className="label">{t('common.description', 'Description')}</span><textarea className="textarea" value={f.description} disabled={!canManage} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> {t('common.active', 'Active')}</label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Asset" entityType="Category" entityId={item.code} />}
    </Dialog>
  );
}
