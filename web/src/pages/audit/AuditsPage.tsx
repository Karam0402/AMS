import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api } from '../../api/client';
import type { CategoryItem } from '../../api/asset';
import {
  CAMPAIGN_STEPS, CampaignChip, ProgressBar, SCOPE_TYPES, auditLabel, parseList, progress,
  type AuditDashboard, type CampaignDetails, type CampaignListItem,
} from '../../api/audit';
import { qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { CodePicker } from '../../components/CodePicker';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';

type View = 'open' | 'mine' | 'all';

export function AuditsPage() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const seesAll = can('Audit.Campaigns.Read') || can('Audit.Campaigns.Manage') || can('Audit.Campaigns.Approve');
  const [view, setView] = useState<View>(seesAll ? 'open' : 'mine');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const term = useDebounced(search.trim());
  const board = useQuery({ queryKey: ['audit-dashboard'], queryFn: () => api.get<AuditDashboard>('/audit/dashboard'), enabled: seesAll });
  const filters = { search: term, status: view === 'all' ? '' : 'Open', mine: view === 'mine' };
  const list = useQuery({
    queryKey: ['campaigns', filters, page],
    queryFn: () => api.get<PagedList<CampaignListItem>>(`/audit/campaigns${qs({ ...filters, page, pageSize: 25 })}`),
    placeholderData: keepPreviousData,
  });
  const t = board.data?.totals;
  const open = (code: string) => navigate(`/audits/${encodeURIComponent(code)}`);

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Asset audit</p>
          <h1 className="page-title">Audit campaigns</h1>
          <p className="sub">Plan a physical count, scan assets on site, review what does not match, and approve the result.</p>
        </div>
        {can('Audit.Campaigns.Manage') && <div className="actions"><button type="button" className="btn primary" onClick={() => setCreating(true)}>Plan an audit</button></div>}
      </div>

      {t && (
        <>
          <div className="kpis">
            <div className="kpi"><div className="kpi-label">In progress</div><div className="kpi-value">{t.inProgressCount}</div></div>
            <div className="kpi"><div className="kpi-label">Awaiting review or approval</div><div className="kpi-value">{t.awaitingReviewCount}</div></div>
            <div className="kpi"><div className="kpi-label">Planned</div><div className="kpi-value">{t.plannedCount}</div></div>
            <div className={t.overdueCount ? 'kpi alert-kpi' : 'kpi'}><div className="kpi-label">Past planned end</div><div className="kpi-value">{t.overdueCount}</div></div>
            <div className="kpi"><div className="kpi-label">Accuracy (12 months)</div><div className="kpi-value">{t.accuracyPercent != null ? `${t.accuracyPercent}%` : '–'}</div></div>
            <div className="kpi"><div className="kpi-label">Not verified in 12 months</div><div className="kpi-value">{t.notVerifiedIn12Months}<span className="help"> of {t.activeAssets}</span></div></div>
          </div>
          {board.data && board.data.discrepancies.some((d) => d.items > 0) && (
            <section className="panel">
              <h2 className="panel-title">Discrepancies in approved audits, last 12 months</h2>
              <div className="bars">
                {board.data.discrepancies.map((d) => {
                  const max = Math.max(...board.data!.discrepancies.map((x) => x.items), 1);
                  return (
                    <div key={d.kind} className="bar-row">
                      <span>{auditLabel(d.kind)}</span>
                      <div className="bar-track"><div className="bar-fill" style={{ width: `${(100 * d.items) / max}%` }} /></div>
                      <span className="num">{d.items}</span>
                    </div>
                  );
                })}
              </div>
            </section>
          )}
        </>
      )}

      <Tabs
        tabs={seesAll ? [{ id: 'open', label: 'Open' }, { id: 'mine', label: 'I am auditing' }, { id: 'all', label: 'All' }] : [{ id: 'mine', label: 'I am auditing' }, { id: 'all', label: 'All mine' }]}
        value={view} onChange={(v) => { setView(v); setPage(1); }} label="Campaign views" />
      <div className="toolbar"><SearchBox busy={list.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search code or name" label="Search campaigns" /></div>
      <ErrorAlert error={list.error ?? board.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Campaign</th><th>Scope</th><th>Dates</th><th>Status</th><th style={{ width: 220 }}>Progress</th><th>Discrepancies</th></tr></thead>
          <tbody>
            {list.data?.items.map((c) => (
              <tr key={c.code} tabIndex={0} onClick={() => open(c.code)} onKeyDown={(e) => e.key === 'Enter' && open(c.code)}>
                <td><div>{c.name}</div><div className="num help">{c.code}</div></td>
                <td>{SCOPE_TYPES.find((s) => s.code === c.scopeType)?.label}{c.scopeCode && <div className="help">{c.scopeCode}</div>}</td>
                <td className={c.isOverdue ? 'late' : undefined}>{c.plannedStart.slice(0, 10)} to {c.plannedEnd.slice(0, 10)}{c.isOverdue && <div className="help">Past planned end</div>}</td>
                <td><CampaignChip status={c.status} />{c.isAuditor && <div className="help">You are an auditor</div>}</td>
                <td>{c.status === 'Planned' ? <span className="help">Not started</span> : <><ProgressBar counted={c.countedItems} total={c.totalItems} /><div className="help">{c.countedItems} of {c.totalItems} · {progress(c.countedItems, c.totalItems)}%</div></>}</td>
                <td>{c.discrepancies || <span className="help">0</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.items.length === 0 && <div className="empty">{view === 'mine' ? 'You are not an auditor of any open campaign.' : 'No audit campaigns yet.'}</div>}
      </div>
      {list.data && <Pager busy={list.isFetching} page={page} pageSize={25} total={list.data.total} onPage={setPage} />}
      {creating && <CampaignDialog onClose={() => setCreating(false)} onSaved={(c) => open(c.code)} />}
    </>
  );
}

/** Plan or change a campaign. Scope and checklist are fixed once counting starts. */
export function CampaignDialog({ campaign, onClose, onSaved }: { campaign?: CampaignDetails; onClose: () => void; onSaved: (c: CampaignDetails) => void }) {
  const queryClient = useQueryClient();
  const categories = useQuery({ queryKey: ['asset-categories'], queryFn: () => api.get<CategoryItem[]>('/asset/categories') });
  const today = new Date().toISOString().slice(0, 10);
  const planned = !campaign || campaign.status === 'Planned';
  const [f, setF] = useState({
    code: campaign?.code ?? '',
    name: campaign?.name ?? '',
    scopeType: campaign?.scopeType ?? 'Location',
    scopeCode: campaign?.scopeCode ?? '',
    tags: parseList(campaign?.scopeTagsJson).join('\n'),
    plannedStart: campaign?.plannedStart.slice(0, 10) ?? today,
    plannedEnd: campaign?.plannedEnd.slice(0, 10) ?? new Date(Date.now() + 7 * 86_400_000).toISOString().slice(0, 10),
    instructions: campaign?.instructions ?? '',
    checklist: campaign ? parseList(campaign.checklistJson) : ['Asset label is present and readable', 'Asset is clean and in use'],
    auditors: campaign?.auditors.map((a) => a.userName) ?? [],
  });
  const [newAuditor, setNewAuditor] = useState('');
  const save = useMutation({
    mutationFn: () => api.put<CampaignDetails>(`/audit/campaigns/${encodeURIComponent(f.code.trim().toUpperCase())}`, {
      name: f.name.trim(),
      scopeType: f.scopeType,
      scopeCode: f.scopeCode.trim() || null,
      scopeTags: f.scopeType === 'Assets' ? f.tags.split(/[\s,;]+/).map((t) => t.trim()).filter(Boolean) : null,
      plannedStart: f.plannedStart,
      plannedEnd: f.plannedEnd,
      instructions: f.instructions.trim() || null,
      checklist: f.checklist.map((c) => c.trim()).filter(Boolean),
      auditors: f.auditors,
      rowVersion: campaign?.rowVersion ?? null,
    }),
    onSuccess: async (c) => { await queryClient.invalidateQueries({ queryKey: ['campaigns'] }); onSaved(c); },
  });
  const addAuditor = () => {
    const u = newAuditor.trim();
    if (u && !f.auditors.some((a) => a.toLowerCase() === u.toLowerCase())) setF({ ...f, auditors: [...f.auditors, u] });
    setNewAuditor('');
  };
  const scopeOk = f.scopeType === 'All' || (f.scopeType === 'Assets' ? f.tags.trim() !== '' : f.scopeCode.trim() !== '');

  return (
    <Dialog title={campaign ? `Change ${campaign.code}` : 'Plan an audit'} onClose={onClose} variant="drawer"
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !f.code.trim() || !f.name.trim() || !scopeOk} onClick={() => save.mutate()}>Save</button></>}>
      <ErrorAlert error={save.error ?? categories.error} />
      <div className="row2">
        <label className="field"><span className="label">Code<span className="req">*</span></span><input className="input mono" value={f.code} disabled={!!campaign} maxLength={50} placeholder="FY26-HQ" onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} /></label>
        <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} maxLength={200} placeholder="Year-end count, head office" onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
      </div>
      <label className="field">
        <span className="label">What to audit</span>
        <select className="select" value={f.scopeType} disabled={!planned} onChange={(e) => setF({ ...f, scopeType: e.target.value, scopeCode: '' })}>
          {SCOPE_TYPES.map((s) => <option key={s.code} value={s.code}>{s.label}</option>)}
        </select>
        {!planned && <span className="help">The scope is fixed once counting has started.</span>}
      </label>
      {f.scopeType === 'Location' && <CodePicker master="locations" label="Location (includes everything inside it)" value={f.scopeCode} disabled={!planned} onChange={(v) => setF({ ...f, scopeCode: v })} />}
      {f.scopeType === 'Department' && <CodePicker master="departments" label="Department (includes sub-departments)" value={f.scopeCode} disabled={!planned} onChange={(v) => setF({ ...f, scopeCode: v })} />}
      {f.scopeType === 'Category' && (
        <label className="field">
          <span className="label">Category (includes sub-categories)</span>
          <select className="select" value={f.scopeCode} disabled={!planned} onChange={(e) => setF({ ...f, scopeCode: e.target.value })}>
            <option value="">Choose…</option>
            {categories.data?.map((c) => <option key={c.code} value={c.code}>{'· '.repeat(c.depth - 1)}{c.name}</option>)}
          </select>
        </label>
      )}
      {f.scopeType === 'Employee' && (planned ? <UserPicker label="Employee" value={f.scopeCode} onChange={(v) => setF({ ...f, scopeCode: v })} /> : <p className="help">Employee {f.scopeCode}</p>)}
      {f.scopeType === 'Assets' && (
        <label className="field"><span className="label">Asset tags</span><textarea className="textarea mono" rows={5} value={f.tags} disabled={!planned} placeholder="One tag per line, or separated by commas" onChange={(e) => setF({ ...f, tags: e.target.value })} /></label>
      )}
      <div className="row2">
        <label className="field"><span className="label">Planned start</span><input className="input" type="date" value={f.plannedStart} disabled={!planned} onChange={(e) => setF({ ...f, plannedStart: e.target.value })} /></label>
        <label className="field"><span className="label">Planned end</span><input className="input" type="date" value={f.plannedEnd} onChange={(e) => setF({ ...f, plannedEnd: e.target.value })} /></label>
      </div>
      <div className="field">
        <span className="label">Auditors</span>
        <div className="tags">
          {f.auditors.map((a) => (
            <span key={a} className="chip neutral">{a} <button type="button" className="link" aria-label={`Remove ${a}`} onClick={() => setF({ ...f, auditors: f.auditors.filter((x) => x !== a) })}>✕</button></span>
          ))}
          {f.auditors.length === 0 && <span className="help">Add at least one auditor before starting.</span>}
        </div>
        <div className="row-inline">
          <UserPicker label="Add an auditor" value={newAuditor} onChange={setNewAuditor} />
          <button type="button" className="btn" disabled={!newAuditor.trim()} onClick={addAuditor}>Add</button>
        </div>
      </div>
      <label className="field"><span className="label">Instructions for auditors</span><textarea className="textarea" value={f.instructions} maxLength={2000} onChange={(e) => setF({ ...f, instructions: e.target.value })} /></label>
      <div className="field">
        <span className="label">Checklist for each asset</span>
        <div className="list-editor">
          {f.checklist.map((item, i) => (
            <div key={i} className="row">
              <input className="input" value={item} disabled={!planned} maxLength={200} aria-label={`Checklist question ${i + 1}`} onChange={(e) => setF({ ...f, checklist: f.checklist.map((x, j) => (j === i ? e.target.value : x)) })} />
              {planned && <button type="button" className="icon-btn" aria-label="Remove question" onClick={() => setF({ ...f, checklist: f.checklist.filter((_, j) => j !== i) })}>✕</button>}
            </div>
          ))}
          {planned && <button type="button" className="btn small" style={{ alignSelf: 'flex-start' }} onClick={() => setF({ ...f, checklist: [...f.checklist, ''] })}>Add question</button>}
        </div>
      </div>
      <p className="help">Workflow: {CAMPAIGN_STEPS.map(auditLabel).join(' → ')}</p>
    </Dialog>
  );
}
