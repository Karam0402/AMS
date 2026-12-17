import { useSearchParams } from 'react-router';
import { useState, type ChangeEvent } from 'react';
import { keepPreviousData, useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { FormSummary, FormVersionDefinition, PagedList, RecordData } from '../../api/types';
import { qs, type ImportResult, type MasterFormLink, type OrganizationItem, type TreeMasterRoute, type TreeNode, type TreeNodeDetails, type TreeTableRow } from '../../api/platform';
import { useAuth } from '../../auth/AuthContext';
import { MasterSelect } from '../../components/SearchSelect';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert, Pager, useDebounced } from '../../components/ui';
import { ChangedCell, MasterHistory, MasterToolbar, SortTh, filterByText, sortRows, type MasterView, type SortState } from '../../components/MasterParts';
import { initialData, missingRequired, toPayload } from '../../forms/definition';
import { RecordForm } from '../../forms/RecordForm';
import { useLookups } from '../../forms/useLookups';
import { IMPORT_TEMPLATES, downloadCsv, parseCsv, toCsvText } from './csv';
import { CategoriesScreen } from '../asset/AssetSetupPage';
import { StatusesScreen } from './StatusesScreen';
import { VendorsScreen } from './VendorsScreen';
import { BranchesScreen, ModelsScreen } from './BranchModelScreens';

type OrgTab = 'locations' | 'departments' | 'categories' | 'statuses' | 'vendors' | 'branches' | 'models' | 'organizations' | 'forms';
const PAGE_SIZE = 50;
const ORG_TABS: OrgTab[] = ['locations', 'departments', 'categories', 'statuses', 'vendors', 'branches', 'models', 'organizations', 'forms'];
const CODE = /^[A-Z0-9][A-Z0-9._/-]{0,49}$/;
const LOCATION_TYPES = ['Country', 'State', 'District', 'SubDistrict', 'City', 'Town', 'Village', 'Site', 'Building', 'Floor', 'Room', 'Area'];

export function OrganizationPage() {
  const [params, setParams] = useSearchParams();
  const tab = ORG_TABS.find((t) => t === params.get('tab')) ?? 'locations';
  const setTab = (t: OrgTab) => setParams({ tab: t }, { replace: true });
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration</p>
          <h1 className="page-title">Organisation</h1>
          <p className="sub">The masters every module uses. Locations, departments and categories are trees; statuses each belong to a fixed status type; vendors, branches and models are flat lists.</p>
        </div>
      </div>
      <Tabs
        tabs={[{ id: 'locations', label: 'Locations' }, { id: 'departments', label: 'Departments' }, { id: 'categories', label: 'Categories' }, { id: 'statuses', label: 'Statuses' }, { id: 'vendors', label: 'Vendors' }, { id: 'branches', label: 'Branches' }, { id: 'models', label: 'Models' }, { id: 'organizations', label: 'Companies' }, { id: 'forms', label: 'Extra fields' }]}
        value={tab}
        onChange={setTab}
        label="Organisation masters"
      />
      {tab === 'locations' && <TreeScreen key="locations" master="locations" />}
      {tab === 'departments' && <TreeScreen key="departments" master="departments" />}
      {tab === 'categories' && <CategoriesScreen />}
      {tab === 'statuses' && <StatusesScreen />}
      {tab === 'vendors' && <VendorsScreen />}
      {tab === 'branches' && <BranchesScreen />}
      {tab === 'models' && <ModelsScreen />}
      {tab === 'organizations' && <OrganizationsScreen />}
      {tab === 'forms' && <MasterFormsScreen />}
    </>
  );
}

const MASTER_TYPE: Record<TreeMasterRoute, 'Location' | 'Department'> = { locations: 'Location', departments: 'Department' };

/** The published form linked to a master, if any, for its extra fields. */
function useMasterForm(masterType: string) {
  const links = useQuery({ queryKey: ['master-forms'], queryFn: () => api.get<MasterFormLink[]>('/platform/master-forms') });
  const link = links.data?.find((l) => l.masterType === masterType && l.publishedVersionNo);
  const definition = useQuery({
    queryKey: ['definition', link?.formCode],
    queryFn: () => api.get<FormVersionDefinition>(`/forms/${link!.formCode}/definition`),
    enabled: !!link,
  });
  return definition.data?.definition;
}


function TreeScreen({ master }: { master: TreeMasterRoute }) {
  const { can } = useAuth();
  const canManage = can('Platform.Organization.Manage');
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [includeInactive, setIncludeInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [editing, setEditing] = useState<{ code: string | null; parent: string | null } | null>(null);
  const [importing, setImporting] = useState(false);
  const term = useDebounced(search.trim(), 300);
  const table = useQuery({
    queryKey: ['tree-table', master, term, includeInactive, page, sort?.by, sort?.desc],
    queryFn: () => api.get<PagedList<TreeTableRow>>(`/platform/${master}/table${qs({ q: term, includeInactive, page, pageSize: PAGE_SIZE, sort: sort?.by, desc: sort?.desc })}`),
    placeholderData: keepPreviousData,
    enabled: view === 'table' || (view === 'tree' && !!term),
  });
  const noun = master === 'locations' ? 'location' : 'department';
  const onSort = (s: SortState) => { setSort(s); setPage(1); };
  const addBelow = canManage ? (parent: string) => setEditing({ code: null, parent }) : undefined;

  return (
    <>
      <MasterToolbar plural={master} singular={noun} views={['table', 'tree', 'history']} view={view} onView={setView}
        search={search} onSearch={(v) => { setSearch(v); setPage(1); }} busy={table.isFetching} searchHint={`Find a ${noun} by code or name (start of the word)`}
        inactive={includeInactive} onInactive={(v) => { setIncludeInactive(v); setPage(1); }}>
        {canManage && <button type="button" className="btn" onClick={() => setImporting(true)}>Import CSV</button>}
        {canManage && <button type="button" className="btn primary" onClick={() => setEditing({ code: null, parent: null })}>New {noun}</button>}
      </MasterToolbar>
      {(view === 'table' || (view === 'tree' && !!term)) && (
        <>
          <ErrorAlert error={table.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label="Code" by="code" sort={sort} onSort={onSort} />
                <SortTh label="Name" by="name" sort={sort} onSort={onSort} />
                <SortTh label="Under" by="parent" sort={sort} onSort={onSort} />
                {master === 'locations' && <SortTh label="Type" by="type" sort={sort} onSort={onSort} />}
                <SortTh label="Active" by="active" sort={sort} onSort={onSort} />
                <SortTh label="Last changed" by="changed" sort={sort} onSort={onSort} />
                <th><span className="sr-only">Actions</span></th>
              </tr></thead>
              <tbody>
                {table.data?.items.map((n) => (
                  <tr key={n.code} tabIndex={0} onClick={() => setEditing({ code: n.code, parent: null })} onKeyDown={(e) => e.key === 'Enter' && setEditing({ code: n.code, parent: null })}>
                    <td className="num">{n.code}</td>
                    <td><strong>{n.name}</strong>{n.hasChildren && <span className="help"> · has sub-{master}</span>}</td>
                    <td>{n.parentName ? <>{n.parentName} <span className="help num">{n.parentCode}</span></> : <span className="help">Top level</span>}</td>
                    {master === 'locations' && <td>{n.locationType}</td>}
                    <td>{n.isActive ? <span className="chip published">Active</span> : <span className="chip neutral">Inactive</span>}</td>
                    <td><ChangedCell by={n.changedBy} at={n.changedAt} /></td>
                    <td className="row-actions">{addBelow && <button type="button" className="btn tiny" onClick={(e) => { e.stopPropagation(); addBelow(n.code); }} title={`Add a ${noun} under ${n.name}`}>Add below</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {table.data?.items.length === 0 && <div className="empty">{term ? `No ${noun} code or name starts with "${term}".` : `No ${master} yet.`}</div>}
          </div>
          {table.data && <Pager busy={table.isFetching} page={page} pageSize={PAGE_SIZE} total={table.data.total} onPage={setPage} />}
        </>
      )}
      {view === 'tree' && term && <p className="help">Searching shows the matching {master} as a table. Clear the search to browse the tree.</p>}
      {view === 'tree' && !term && (
        <div className="panel tree" role="tree" aria-label={master}>
          <TreeLevel master={master} parent={null} includeInactive={includeInactive} onOpen={(code) => setEditing({ code, parent: null })} onAddChild={addBelow} />
        </div>
      )}
      {view === 'history' && <MasterHistory module="Platform" entityType={MASTER_TYPE[master]} noun={master} />}
      {editing && <NodeDrawer master={master} code={editing.code} parent={editing.parent} canManage={canManage} onClose={() => setEditing(null)} />}
      {importing && <ImportDialog master={master} onClose={() => setImporting(false)} />}
    </>
  );
}

function TreeLevel({ master, parent, includeInactive, onOpen, onAddChild }: { master: TreeMasterRoute; parent: string | null; includeInactive: boolean; onOpen: (code: string) => void; onAddChild?: (parent: string) => void }) {
  const level = useInfiniteQuery({
    queryKey: ['tree', master, parent, includeInactive],
    queryFn: ({ pageParam }) => api.get<PagedList<TreeNode>>(`/platform/${master}${qs({ parent, includeInactive, page: pageParam, pageSize: 100 })}`),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.total ? last.page + 1 : undefined),
  });
  const nodes = level.data?.pages.flatMap((p) => p.items) ?? [];
  const total = level.data?.pages[0]?.total ?? 0;
  return (
    <ul role="group" className="tree-level">
      <ErrorAlert error={level.error} />
      {level.isLoading && <li className="help">Loading…</li>}
      {!level.isLoading && nodes.length === 0 && parent === null && <li className="help">Nothing here yet.</li>}
      {nodes.map((n) => <TreeItem key={n.code} master={master} node={n} includeInactive={includeInactive} onOpen={onOpen} onAddChild={onAddChild} />)}
      {level.hasNextPage && (
        <li>
          <button type="button" className="btn small" disabled={level.isFetchingNextPage} onClick={() => void level.fetchNextPage()}>
            {level.isFetchingNextPage ? 'Loading…' : `Show more (${nodes.length} of ${total.toLocaleString()})`}
          </button>
        </li>
      )}
    </ul>
  );
}

function TreeItem({ master, node, includeInactive, onOpen, onAddChild }: { master: TreeMasterRoute; node: TreeNode; includeInactive: boolean; onOpen: (code: string) => void; onAddChild?: (parent: string) => void }) {
  const [open, setOpen] = useState(false);
  return (
    <li role="treeitem" aria-expanded={node.hasChildren ? open : undefined}>
      <div className="tree-row">
        {node.hasChildren ? (
          <button type="button" className="icon-btn tree-toggle" aria-label={open ? `Close ${node.name}` : `Open ${node.name}`} onClick={() => setOpen(!open)}>{open ? '▾' : '▸'}</button>
        ) : <span className="tree-toggle" aria-hidden="true" />}
        <button type="button" className="row-link" onClick={() => onOpen(node.code)}>{node.name}</button>
        <span className="help num">{node.code}</span>
        {node.locationType && <span className="chip neutral">{node.locationType}</span>}
        {!node.isActive && <span className="chip draft">Inactive</span>}
        {onAddChild && node.depth < 10 && <button type="button" className="link-add" onClick={() => onAddChild(node.code)}>+ Add below</button>}
      </div>
      {open && <TreeLevel master={master} parent={node.code} includeInactive={includeInactive} onOpen={onOpen} onAddChild={onAddChild} />}
    </li>
  );
}

function parseExtra(json: string | null | undefined): RecordData | null {
  if (!json) return null;
  try {
    return JSON.parse(json) as RecordData;
  } catch {
    return null;
  }
}

function NodeDrawer({ master, code, parent, canManage, onClose }: { master: TreeMasterRoute; code: string | null; parent: string | null; canManage: boolean; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const details = useQuery({ queryKey: ['tree-node', master, code], queryFn: () => api.get<TreeNodeDetails>(`/platform/${master}/${encodeURIComponent(code!)}`), enabled: !!code });
  const extraForm = useMasterForm(MASTER_TYPE[master]);
  const lookups = useLookups(extraForm);
  const [f, setF] = useState<{ code: string; name: string; parentCode: string; organizationCode: string; locationType: string; address: string; isActive: boolean; extra: RecordData | null } | null>(
    code ? null : { code: '', name: '', parentCode: parent ?? '', organizationCode: '', locationType: master === 'locations' ? 'Site' : '', address: '', isActive: true, extra: null },
  );
  const [extraErrors, setExtraErrors] = useState<Record<string, string>>({});
  const d = details.data;
  if (code && d && !f) setF({ code: d.code, name: d.name, parentCode: d.parentCode ?? '', organizationCode: d.organizationCode ?? '', locationType: d.locationType ?? '', address: d.address ?? '', isActive: d.isActive, extra: parseExtra(d.extraJson) });
  const extra = f?.extra ?? (extraForm ? initialData(extraForm) : {});

  const save = useMutation({
    mutationFn: () => api.put(`/platform/${master}/${encodeURIComponent(f!.code)}`, {
      name: f!.name.trim(),
      parentCode: f!.parentCode.trim() || null,
      organizationCode: f!.organizationCode.trim() || null,
      locationType: master === 'locations' ? f!.locationType || null : null,
      address: master === 'locations' ? f!.address.trim() || null : null,
      isActive: f!.isActive,
      extraFields: extraForm ? toPayload(extraForm, extra) : f!.extra,
      rowVersion: d?.rowVersion ?? null,
    }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['tree', master] });
      await queryClient.invalidateQueries({ queryKey: ['tree-node', master] });
      await queryClient.invalidateQueries({ queryKey: ['tree-search', master] });
      await queryClient.invalidateQueries({ queryKey: ['tree-table', master] });
      await queryClient.invalidateQueries({ queryKey: ['master-history'] });
      await queryClient.invalidateQueries({ queryKey: ['lookup'] });
      onClose();
    },
  });

  function submit() {
    if (extraForm) {
      const missing = missingRequired(extraForm, extra);
      setExtraErrors(missing);
      if (Object.keys(missing).length) return;
    }
    save.mutate();
  }

  const codeInvalid = !code && !!f?.code && !CODE.test(f.code);
  const noun = master === 'locations' ? 'location' : 'department';
  return (
    <Dialog
      title={code ? (d?.name ?? code) : `New ${noun}`}
      onClose={onClose}
      variant="drawer"
      footer={canManage ? <><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !f?.code || !f?.name.trim() || codeInvalid} onClick={submit}>Save</button></> : undefined}
    >
      {code && <Tabs tabs={[{ id: 'details', label: 'Details' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Sections" />}
      <ErrorAlert error={details.error ?? save.error} />
      {tab === 'details' && f && (
        <>
          {d && <p className="help">Level {d.depth}{d.parentName && <> · under {d.parentName}</>}</p>}
          <div className="row2">
            <label className="field">
              <span className="label">Code<span className="req">*</span></span>
              <input className="input mono" value={f.code} disabled={!!code} aria-invalid={codeInvalid} onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} />
              {codeInvalid && <span className="error-text">Letters, digits and . _ / - (up to 50).</span>}
            </label>
            <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} disabled={!canManage} onChange={(e) => setF({ ...f, name: e.target.value })} maxLength={200} /></label>
            <MasterSelect master={master} label={`Parent ${noun}`} emptyLabel="None (top level)" exclude={code ? new Set([code]) : undefined} value={f.parentCode} disabled={!canManage} onChange={(v) => setF({ ...f, parentCode: v })} />
            <label className="field"><span className="label">Company code</span><input className="input mono" value={f.organizationCode} disabled={!canManage} onChange={(e) => setF({ ...f, organizationCode: e.target.value.toUpperCase() })} /></label>
            {master === 'locations' && (
              <label className="field">
                <span className="label">Type</span>
                <select className="select" value={f.locationType} disabled={!canManage} onChange={(e) => setF({ ...f, locationType: e.target.value })}>
                  {LOCATION_TYPES.map((t) => <option key={t}>{t}</option>)}
                </select>
              </label>
            )}
          </div>
          {master === 'locations' && <label className="field"><span className="label">Address</span><textarea className="textarea" value={f.address} disabled={!canManage} onChange={(e) => setF({ ...f, address: e.target.value })} maxLength={500} /></label>}
          <label className="check"><input type="checkbox" checked={f.isActive} disabled={!canManage} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active</label>
          {extraForm && (
            <div className="panel stack">
              <h3 className="panel-title">Extra fields</h3>
              <RecordForm definition={extraForm} data={extra} onChange={(data) => setF({ ...f, extra: data })} errors={extraErrors} lookups={lookups} readOnly={!canManage} />
            </div>
          )}
        </>
      )}
      {tab === 'history' && code && <HistoryPanel module="Platform" entityType={MASTER_TYPE[master]} entityId={code} />}
    </Dialog>
  );
}

function ImportDialog({ master, onClose }: { master: TreeMasterRoute; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [rows, setRows] = useState<{ code: string; name: string; parentCode: string; locationType: string; address: string }[]>([]);
  const [fileError, setFileError] = useState<string | null>(null);
  const [preview, setPreview] = useState<ImportResult | null>(null);
  const [done, setDone] = useState<ImportResult | null>(null);
  const run = useMutation({
    mutationFn: (validateOnly: boolean) => api.post<ImportResult>(`/platform/${master}/import${qs({ validateOnly })}`, {
      rows: rows.map((r) => ({ code: r.code, name: r.name, parentCode: r.parentCode || null, locationType: r.locationType || null, address: r.address || null })),
    }),
    onSuccess: async (r, validateOnly) => {
      if (validateOnly) setPreview(r);
      else {
        setDone(r);
        await queryClient.invalidateQueries({ queryKey: ['tree', master] });
        await queryClient.invalidateQueries({ queryKey: ['tree-table', master] });
        await queryClient.invalidateQueries({ queryKey: ['lookup'] });
      }
    },
  });

  async function onFile(e: ChangeEvent<HTMLInputElement>) {
    setPreview(null);
    setDone(null);
    setFileError(null);
    const file = e.target.files?.[0];
    if (!file) return;
    const table = parseCsv(await file.text());
    const header = (table[0] ?? []).map((h) => h.trim().toLowerCase().replace(/[^a-z]/g, ''));
    const col = (...names: string[]) => header.findIndex((h) => names.includes(h));
    const [c, n, p, t, a] = [col('code'), col('name'), col('parentcode', 'parent'), col('locationtype', 'type'), col('address')];
    if (c < 0 || n < 0) {
      setFileError('The first row must name the columns. Code and Name are required; ParentCode, LocationType and Address are optional.');
      setRows([]);
      return;
    }
    const parsed = table.slice(1).filter((r) => r.some((v) => v.trim())).map((r) => ({
      code: (r[c] ?? '').trim().toUpperCase(),
      name: (r[n] ?? '').trim(),
      parentCode: p >= 0 ? (r[p] ?? '').trim().toUpperCase() : '',
      locationType: t >= 0 ? (r[t] ?? '').trim() : '',
      address: a >= 0 ? (r[a] ?? '').trim() : '',
    }));
    if (parsed.length > 5000) setFileError(`The file has ${parsed.length.toLocaleString()} rows. Import at most 5,000 at a time.`);
    setRows(parsed.slice(0, 5000));
  }

  const result = done ?? preview;
  return (
    <Dialog title={`Import ${master}`} onClose={onClose} variant="wide" footer={
      <>
        <button type="button" className="btn" onClick={onClose}>{done ? 'Close' : 'Cancel'}</button>
        {!done && <button type="button" className="btn" disabled={!rows.length || run.isPending} onClick={() => run.mutate(true)}>Check file</button>}
        {!done && <button type="button" className="btn primary" disabled={!preview || preview.problems.length > 0 || run.isPending} onClick={() => run.mutate(false)}>Import {rows.length.toLocaleString()} rows</button>}
      </>
    }>
      <p className="note">CSV with a header row: Code, Name, ParentCode{master === 'locations' && ', LocationType, Address'}. Parents can be in the same file. Existing codes are updated. Nothing is saved if any row has a problem.</p>
      <div className="import-steps">
        <div>
          <span className="label">1. Get the template</span>
          <button type="button" className="btn" onClick={() => downloadCsv(`${master}-import-template.csv`, toCsvText(IMPORT_TEMPLATES[master]))}>Download CSV template</button>
          <span className="help">Header row and example rows. Replace the examples with your own data.</span>
        </div>
        <div>
          <span className="label">2. Choose your filled-in file</span>
          <input type="file" accept=".csv,text/csv" onChange={(e) => void onFile(e)} aria-label="CSV file" />
        </div>
      </div>
      {master === 'locations' && <p className="help">LocationType: {LOCATION_TYPES.join(', ')}. Leave ParentCode empty for a top-level location.</p>}
      {fileError && <div className="alert">{fileError}</div>}
      <ErrorAlert error={run.error} />
      {rows.length > 0 && !result && <p className="help">{rows.length.toLocaleString()} rows read. Press "Check file" first.</p>}
      {result && (
        result.problems.length ? (
          <>
            <div className="alert">{result.problems.length} problem{result.problems.length === 1 ? '' : 's'} found. Fix the file and choose it again.</div>
            <div className="table-wrap" style={{ maxHeight: 300, overflowY: 'auto' }}>
              <table className="t"><thead><tr><th>Row</th><th>Code</th><th>Problem</th></tr></thead>
                <tbody>{result.problems.slice(0, 500).map((p, i) => <tr key={i}><td>{p.rowNo}</td><td className="num">{p.code}</td><td>{p.message}</td></tr>)}</tbody>
              </table>
            </div>
          </>
        ) : (
          <div className="success">{done ? 'Imported' : 'Ready to import'}: {result.inserted.toLocaleString()} new, {result.updated.toLocaleString()} updated.</div>
        )
      )}
    </Dialog>
  );
}

function OrganizationsScreen() {
  const { can } = useAuth();
  const canManage = can('Platform.Organization.Manage');
  const queryClient = useQueryClient();
  const list = useQuery({ queryKey: ['organizations'], queryFn: () => api.get<OrganizationItem[]>('/platform/organizations') });
  const [edit, setEdit] = useState<{ code: string; name: string; isActive: boolean; rowVersion: string | null; isNew: boolean } | null>(null);
  const save = useMutation({
    mutationFn: () => api.put(`/platform/organizations/${encodeURIComponent(edit!.code)}`, { name: edit!.name.trim(), isActive: edit!.isActive, extraFields: null, rowVersion: edit!.rowVersion }),
    onSuccess: async () => {
      setEdit(null);
      await queryClient.invalidateQueries({ queryKey: ['organizations'] });
      await queryClient.invalidateQueries({ queryKey: ['master-history'] });
    },
  });
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [sort, setSort] = useState<SortState>(null);
  const rows = sortRows(filterByText(list.data ?? [], search), sort, (o, by) => ({ code: o.code, name: o.name, departments: o.departmentCount, locations: o.locationCount, active: o.isActive })[by]);
  return (
    <>
      <MasterToolbar plural="companies" singular="company" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}>
        {canManage && <button type="button" className="btn primary" onClick={() => setEdit({ code: '', name: '', isActive: true, rowVersion: null, isNew: true })}>New company</button>}
      </MasterToolbar>
      <ErrorAlert error={list.error} />
      {view === 'history' && <MasterHistory module="Platform" entityType="Organization" noun="companies" />}
      {view === 'table' && <div className="table-wrap">
        <table className="t">
          <thead><tr>
            <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
            <SortTh label="Name" by="name" sort={sort} onSort={setSort} />
            <SortTh label="Departments" by="departments" sort={sort} onSort={setSort} />
            <SortTh label="Locations" by="locations" sort={sort} onSort={setSort} />
            <SortTh label="Status" by="active" sort={sort} onSort={setSort} />
          </tr></thead>
          <tbody>
            {rows.map((o) => (
              <tr key={o.code} className="clickable" onClick={() => setEdit({ code: o.code, name: o.name, isActive: o.isActive, rowVersion: o.rowVersion, isNew: false })}>
                <td className="num">{o.code}</td><td>{o.name}</td><td>{o.departmentCount}</td><td>{o.locationCount}</td>
                <td>{o.isActive ? <span className="chip published">Active</span> : <span className="chip neutral">Inactive</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.length === 0 && <div className="empty">No companies yet. Most organisations need just one.</div>}
        {!!list.data?.length && rows.length === 0 && <div className="empty">No company matches "{search.trim()}".</div>}
      </div>}
      {edit && (
        <Dialog title={edit.isNew ? 'New company' : edit.name} onClose={() => setEdit(null)} footer={canManage ? <><button type="button" className="btn" onClick={() => setEdit(null)}>Cancel</button><button type="button" className="btn primary" disabled={!edit.code || !edit.name.trim() || save.isPending} onClick={() => save.mutate()}>Save</button></> : undefined}>
          <ErrorAlert error={save.error} />
          <label className="field"><span className="label">Code</span><input className="input mono" value={edit.code} disabled={!edit.isNew} onChange={(e) => setEdit({ ...edit, code: e.target.value.toUpperCase() })} /></label>
          <label className="field"><span className="label">Name</span><input className="input" value={edit.name} disabled={!canManage} onChange={(e) => setEdit({ ...edit, name: e.target.value })} /></label>
          <label className="check"><input type="checkbox" checked={edit.isActive} disabled={!canManage} onChange={(e) => setEdit({ ...edit, isActive: e.target.checked })} /> Active</label>
          {!edit.isNew && <><h3 className="panel-title">History</h3><HistoryPanel module="Platform" entityType="Organization" entityId={edit.code} /></>}
        </Dialog>
      )}
    </>
  );
}

function MasterFormsScreen() {
  const { can } = useAuth();
  const canManage = can('Platform.Organization.Manage');
  const queryClient = useQueryClient();
  const links = useQuery({ queryKey: ['master-forms'], queryFn: () => api.get<MasterFormLink[]>('/platform/master-forms') });
  const forms = useQuery({ queryKey: ['forms-published'], queryFn: () => api.get<PagedList<FormSummary>>('/configuration/forms?page=1&pageSize=100'), enabled: can('Configuration.Forms.View') });
  const save = useMutation({
    mutationFn: ({ type, formCode }: { type: string; formCode: string | null }) => api.put(`/platform/master-forms/${type}`, { formCode }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['master-forms'] }),
  });
  const published = (forms.data?.items ?? []).filter((f) => f.publishedVersionNo);
  return (
    <div className="panel stack">
      <p className="sub">Link a published Form Builder form to a master to add your own fields to it (for example GST number on locations). The fields appear on the edit screen.</p>
      <ErrorAlert error={links.error ?? forms.error ?? save.error} />
      {(['Organization', 'Department', 'Location'] as const).map((type) => {
        const link = links.data?.find((l) => l.masterType === type);
        return (
          <label key={type} className="field" style={{ maxWidth: 420 }}>
            <span className="label">{type === 'Organization' ? 'Companies' : `${type}s`}</span>
            <select className="select" value={link?.formCode ?? ''} disabled={!canManage || save.isPending} onChange={(e) => save.mutate({ type, formCode: e.target.value || null })}>
              <option value="">No extra fields</option>
              {link && !published.some((f) => f.code === link.formCode) && <option value={link.formCode}>{link.formName ?? link.formCode}</option>}
              {published.map((f) => <option key={f.code} value={f.code}>{f.name}</option>)}
            </select>
          </label>
        );
      })}
    </div>
  );
}
