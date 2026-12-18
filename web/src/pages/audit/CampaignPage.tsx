import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { api } from '../../api/client';
import {
  CampaignChip, IssueTags, ProgressBar, SCOPE_TYPES, auditLabel, parseList, stepLabel,
  type AuditItem, type CampaignDetails,
} from '../../api/audit';
import { localTime, qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { MasterSelect } from '../../components/SearchSelect';
import { useConditions } from '../../forms/masters';
import { DocumentsPanel } from '../../components/Documents';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';
import { CampaignDialog } from './AuditsPage';

const STAGES = [
  { label: 'Planned', statuses: ['Planned'] },
  { label: 'Counting', statuses: ['InProgress'] },
  { label: 'Counted', statuses: ['Verified', 'DiscrepancyFound'] },
  { label: 'Under review', statuses: ['UnderReview'] },
  { label: 'Approved', statuses: ['Approved'] },
  { label: 'Closed', statuses: ['Closed'] },
];

type ItemFilter = 'All' | 'Pending' | 'Found' | 'Missing' | 'Unregistered' | 'Discrepancy' | 'Unresolved';

export function CampaignPage() {
  const { code = '' } = useParams();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<'items' | 'details' | 'files' | 'history'>('items');
  const [step, setStep] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const key = ['campaign', code];
  const campaign = useQuery({ queryKey: key, queryFn: () => api.get<CampaignDetails>(`/audit/campaigns/${encodeURIComponent(code)}`) });
  const c = campaign.data;

  if (campaign.isLoading) return <div className="empty">Loading campaign…</div>;
  if (!c) return <><ErrorAlert error={campaign.error} /><p><Link to="/audits">Back to audits</Link></p></>;

  const stage = STAGES.findIndex((s) => s.statuses.includes(c.status));
  const saved = async (next?: CampaignDetails) => {
    if (next) queryClient.setQueryData(key, next); else await queryClient.invalidateQueries({ queryKey: key });
    await queryClient.invalidateQueries({ queryKey: ['audit-items', code] });
    await queryClient.invalidateQueries({ queryKey: ['campaigns'] });
  };
  const counted = c.totalItems - c.pendingItems;

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/audits">Audit campaigns</Link></p>
          <div className="title-row"><h1 className="page-title">{c.name}</h1><CampaignChip status={c.status} /></div>
          <p className="sub">
            <span className="num">{c.code}</span> · {SCOPE_TYPES.find((s) => s.code === c.scopeType)?.label}{c.scopeName || c.scopeCode ? `: ${c.scopeName ?? c.scopeCode}` : ''}
            {' · '}{c.plannedStart.slice(0, 10)} to {c.plannedEnd.slice(0, 10)}
          </p>
        </div>
        <div className="actions">
          {c.canEdit && <button type="button" className="btn" onClick={() => setEditing(true)}>Change</button>}
          {c.canCount && <Link className="btn primary" to={`/audits/${encodeURIComponent(c.code)}/scan`}>Open scanner</Link>}
          {c.nextSteps.map((s) => (
            <button key={s} type="button" className={s === 'Cancel' || s === 'Recount' ? 'btn' : 'btn primary'} onClick={() => setStep(s)}>{stepLabel(s)}</button>
          ))}
        </div>
      </div>

      {c.status !== 'Cancelled' && (
        <ol className="stepper" aria-label="Campaign progress">
          {STAGES.map((s, i) => (
            <li key={s.label} className={i < stage ? 'done' : i === stage ? 'current' : undefined}>
              <span className="dot">{i < stage ? '✓' : i + 1}</span>
              <span>{i === 2 && stage === 2 ? auditLabel(c.status) : s.label}</span>
            </li>
          ))}
        </ol>
      )}
      {c.lastRemarks && <div className="note">Latest remarks: {c.lastRemarks}</div>}

      {c.status !== 'Planned' && (
        <div className="kpis">
          <div className="kpi"><div className="kpi-label">Counted</div><div className="kpi-value">{counted}<span className="help"> of {c.totalItems}</span></div><ProgressBar counted={counted} total={c.totalItems} /></div>
          <div className="kpi"><div className="kpi-label">Found</div><div className="kpi-value">{c.foundItems}</div></div>
          <div className={c.missingItems ? 'kpi alert-kpi' : 'kpi'}><div className="kpi-label">{c.status === 'InProgress' ? 'Not yet found' : 'Missing'}</div><div className="kpi-value">{c.status === 'InProgress' ? c.pendingItems : c.missingItems}</div></div>
          <div className="kpi"><div className="kpi-label">Unregistered</div><div className="kpi-value">{c.unregisteredItems}</div></div>
          <div className="kpi"><div className="kpi-label">Wrong location / owner</div><div className="kpi-value">{c.locationMismatches} / {c.ownerMismatches}</div></div>
          <div className="kpi"><div className="kpi-label">Damaged</div><div className="kpi-value">{c.damagedItems}</div></div>
          <div className="kpi"><div className="kpi-label">Not expected / duplicate</div><div className="kpi-value">{c.outOfScopeItems} / {c.duplicateItems}</div></div>
          <div className={c.unresolvedDiscrepancies ? 'kpi alert-kpi' : 'kpi'}><div className="kpi-label">Discrepancies to reconcile</div><div className="kpi-value">{c.unresolvedDiscrepancies}<span className="help"> of {c.discrepancies}</span></div></div>
        </div>
      )}

      <Tabs tabs={[{ id: 'items', label: 'Assets' }, { id: 'details', label: 'Plan and auditors' }, { id: 'files', label: 'Evidence' }, { id: 'history', label: 'History' }]} value={tab} onChange={setTab} label="Campaign sections" />
      {tab === 'items' && (c.status === 'Planned'
        ? <div className="empty">The asset list is taken when counting starts, so it reflects the register on that day.</div>
        : <Items key={c.status} c={c} onChanged={() => void saved()} />)}
      {tab === 'details' && (
        <div className="split">
          <section className="panel stack">
            <h2 className="panel-title">Instructions</h2>
            <p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{c.instructions || <span className="help">None.</span>}</p>
            <h2 className="panel-title">Checklist for each asset</h2>
            {parseList(c.checklistJson).length ? <ul>{parseList(c.checklistJson).map((q) => <li key={q}>{q}</li>)}</ul> : <p className="help">No checklist.</p>}
            {c.scopeType === 'Assets' && <><h2 className="panel-title">Assets in scope</h2><p className="mono">{parseList(c.scopeTagsJson).join(', ')}</p></>}
          </section>
          <section className="panel">
            <h2 className="panel-title">Auditors</h2>
            <table className="t"><thead><tr><th>Auditor</th><th>Scanned</th></tr></thead>
              <tbody>{c.auditors.map((a) => <tr key={a.userName}><td>{a.displayName}<div className="help">{a.userName}</div></td><td>{a.scannedItems}</td></tr>)}</tbody></table>
            <dl className="kv" style={{ marginTop: 16 }}>
              <dt>Planned by</dt><dd>{c.createdByName ?? '–'}<div className="help">{localTime(c.createdAt)}</div></dd>
              {c.startedAt && <><dt>Counting started</dt><dd>{localTime(c.startedAt)}</dd></>}
              {c.submittedAt && <><dt>Count submitted</dt><dd>{localTime(c.submittedAt)}</dd></>}
              {c.approvedAt && <><dt>Approved</dt><dd>{localTime(c.approvedAt)}{c.approvedByName && <div className="help">by {c.approvedByName}</div>}</dd></>}
              {c.closedAt && <><dt>{c.status === 'Cancelled' ? 'Cancelled' : 'Closed'}</dt><dd>{localTime(c.closedAt)}</dd></>}
            </dl>
          </section>
        </div>
      )}
      {tab === 'files' && <div className="panel"><DocumentsPanel basePath={`/audit/campaigns/${encodeURIComponent(c.code)}`} canManage={c.canCount || c.canEdit} defaultCategory="Photo" /></div>}
      {tab === 'history' && <div className="panel"><HistoryPanel module="Audit" entityType="Campaign" entityId={c.code} /></div>}

      {step && <StepDialog c={c} step={step} onClose={() => setStep(null)} onDone={(next) => { setStep(null); void saved(next); }} />}
      {editing && <CampaignDialog campaign={c} onClose={() => setEditing(false)} onSaved={(next) => { setEditing(false); void saved(next); }} />}
    </>
  );
}

function StepDialog({ c, step, onClose, onDone }: { c: CampaignDetails; step: string; onClose: () => void; onDone: (c: CampaignDetails) => void }) {
  const [remarks, setRemarks] = useState('');
  const needsReason = step === 'Recount' || step === 'Cancel';
  const run = useMutation({
    mutationFn: () => api.post<CampaignDetails>(`/audit/campaigns/${encodeURIComponent(c.code)}/${step.toLowerCase()}`, { remarks: remarks.trim() || null, rowVersion: c.rowVersion }),
    onSuccess: onDone,
  });
  const explain: Record<string, string> = {
    Start: 'The list of expected assets is taken from the register now. Auditors can then scan.',
    Submit: `${c.pendingItems} asset${c.pendingItems === 1 ? '' : 's'} not yet found will be recorded as missing.`,
    Review: 'Each discrepancy can then be reconciled: accepted, applied to the asset record, sent to repair or marked lost.',
    Approve: 'The count and its reconciliation become final.',
    Recount: 'Counting reopens. Missing assets that have not been reconciled go back to "not yet found".',
    Close: 'The campaign is archived.',
    Cancel: 'The campaign stops and cannot be restarted.',
  };
  return (
    <Dialog title={`${stepLabel(step)} · ${c.code}`} onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>Back</button><button type="button" className={step === 'Cancel' ? 'btn danger' : 'btn primary'} disabled={run.isPending || (needsReason && !remarks.trim())} onClick={() => run.mutate()}>{stepLabel(step)}</button></>}>
      <ErrorAlert error={run.error} />
      <p>{explain[step]}</p>
      <label className="field"><span className="label">{needsReason ? 'Reason' : 'Remarks'}{needsReason && <span className="req">*</span>}</span><textarea className="textarea" value={remarks} maxLength={1000} onChange={(e) => setRemarks(e.target.value)} /></label>
    </Dialog>
  );
}

function Items({ c, onChanged }: { c: CampaignDetails; onChanged: () => void }) {
  const counting = c.status === 'InProgress';
  const { label: conditionLabel } = useConditions();
  const [filter, setFilter] = useState<ItemFilter>(c.status === 'UnderReview' || c.status === 'DiscrepancyFound' ? 'Unresolved' : counting ? 'Pending' : 'All');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<AuditItem | null>(null);
  const term = useDebounced(search.trim());
  const items = useQuery({
    queryKey: ['audit-items', c.code, filter, term, page],
    queryFn: () => api.get<PagedList<AuditItem>>(`/audit/campaigns/${encodeURIComponent(c.code)}/items${qs({ filter, search: term, page, pageSize: 50 })}`),
    placeholderData: keepPreviousData,
  });
  const filters: { id: ItemFilter; label: string }[] = [
    ...(counting ? [{ id: 'Pending' as ItemFilter, label: `Not yet found (${c.pendingItems})` }] : []),
    { id: 'Found', label: 'Found' },
    ...(!counting ? [{ id: 'Missing' as ItemFilter, label: `Missing (${c.missingItems})` }] : []),
    { id: 'Unregistered', label: `Unregistered (${c.unregisteredItems})` },
    { id: 'Discrepancy', label: `Discrepancies (${c.discrepancies})` },
    ...(!counting ? [{ id: 'Unresolved' as ItemFilter, label: `To reconcile (${c.unresolvedDiscrepancies})` }] : []),
    { id: 'All', label: 'All' },
  ];
  return (
    <>
      <Tabs tabs={filters} value={filter} onChange={(v) => { setFilter(v); setPage(1); }} label="Asset filters" />
      <div className="toolbar"><SearchBox busy={items.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search tag, serial or name" label="Search assets in this audit" /></div>
      <ErrorAlert error={items.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Asset</th><th>Expected</th><th>Found</th><th>Result</th><th>Scanned</th><th>Reconciliation</th></tr></thead>
          <tbody>
            {items.data?.items.map((i) => (
              <tr key={i.itemId} tabIndex={0} onClick={() => setOpen(i)} onKeyDown={(e) => e.key === 'Enter' && setOpen(i)}>
                <td>{i.assetTag ? <><div className="num">{i.assetTag}</div><div>{i.assetName}</div>{i.serialNumber && <div className="help">SN {i.serialNumber}</div>}</> : <><div className="num">{i.scannedCode}</div><div className="help">{i.description ?? 'Not in the register'}</div></>}</td>
                <td>{i.expectedLocationName ?? <span className="help">–</span>}{i.expectedUserName && <div className="help">{i.expectedUserName}</div>}</td>
                <td>
                  {i.result === 'Pending' || i.result === 'Missing' ? <span className="help">–</span> : <>
                    <span className={i.locationMismatch ? 'late' : undefined}>{i.foundLocationName ?? <span className="help">Location not recorded</span>}</span>
                    {i.foundUserDisplayName && <div className={i.ownerMismatch ? 'late' : 'help'}>{i.foundUserDisplayName}</div>}
                    {i.condition && <div className={i.isDamaged ? 'late' : 'help'}>{conditionLabel(i.condition)}</div>}
                  </>}
                </td>
                <td>{i.result === 'Pending' ? <span className="help">Not yet found</span> : <IssueTags item={i} />}</td>
                <td>{i.scannedByName ? <>{i.scannedByName}<div className="help">{localTime(i.scannedAt)}</div></> : <span className="help">–</span>}</td>
                <td>{i.resolution ? <>{auditLabel(i.resolution)}{i.resolvedByName && <div className="help">by {i.resolvedByName}</div>}</> : i.hasDiscrepancy && i.result !== 'Pending' ? <span className="help">Open</span> : null}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {items.data?.items.length === 0 && <div className="empty">Nothing here.</div>}
      </div>
      {items.data && <Pager busy={items.isFetching} page={page} pageSize={50} total={items.data.total} onPage={setPage} />}
      {open && <ItemDialog c={c} item={open} onClose={() => setOpen(null)} onSaved={() => { setOpen(null); onChanged(); }} />}
    </>
  );
}

function ItemDialog({ c, item, onClose, onSaved }: { c: CampaignDetails; item: AuditItem; onClose: () => void; onSaved: () => void }) {
  const canSet = c.canCount;
  const conditions = useConditions();
  const canResolve = c.canReconcile && item.hasDiscrepancy && !item.resolution && item.result !== 'Pending';
  const questions = parseList(c.checklistJson);
  const answers = (() => {
    try { return item.checklistJson ? (JSON.parse(item.checklistJson) as { item: string; done: boolean }[]) : []; } catch { return []; }
  })();
  const [f, setF] = useState({
    result: item.result === 'Unregistered' ? 'Found' : item.result === 'Missing' ? 'Missing' : 'Found',
    condition: item.condition ?? 'GOOD',
    locationCode: item.foundLocationCode ?? item.expectedLocationCode ?? '',
    foundUserName: item.foundUserName ?? '',
    notes: item.notes ?? '',
    checks: questions.map((q) => answers.find((a) => a.item === q)?.done ?? false),
  });
  const options = [
    { code: 'Accepted', label: 'Accept as it is (no change to the asset record)', show: true },
    { code: 'AssetUpdated', label: 'Update the asset record to where and with whom it was found', show: item.locationMismatch || item.ownerMismatch },
    { code: 'SentToRepair', label: 'Send to repair', show: item.isDamaged && !!item.assetTag },
    { code: 'MarkedLost', label: 'Mark the asset lost', show: item.result === 'Missing' },
    { code: 'Registered', label: 'I registered it as a new asset', show: item.result === 'Unregistered' },
  ].filter((o) => o.show);
  const [r, setR] = useState({ resolution: options[0]?.code ?? 'Accepted', notes: '', assetTag: '' });
  const set = useMutation({
    mutationFn: () => api.put(`/audit/campaigns/${encodeURIComponent(c.code)}/items/${item.itemId}`, {
      result: f.result,
      condition: f.result === 'Found' ? f.condition : null,
      locationCode: f.result === 'Found' ? f.locationCode.trim() || null : null,
      foundUserName: f.result === 'Found' ? f.foundUserName.trim() || null : null,
      notes: f.notes.trim() || null,
      checklist: questions.length ? questions.map((q, i) => ({ item: q, done: f.checks[i] ?? false })) : null,
    }),
    onSuccess: onSaved,
  });
  const resolve = useMutation({
    mutationFn: () => api.post(`/audit/campaigns/${encodeURIComponent(c.code)}/items/${item.itemId}/resolve`, { resolution: r.resolution, notes: r.notes.trim() || null, assetTag: r.assetTag.trim() || null }),
    onSuccess: onSaved,
  });
  const title = item.assetTag ? `${item.assetTag} · ${item.assetName}` : `Unregistered: ${item.scannedCode}`;
  return (
    <Dialog title={title} onClose={onClose} variant="drawer"
      footer={<>
        <button type="button" className="btn" onClick={onClose}>Close</button>
        {canSet && <button type="button" className="btn primary" disabled={set.isPending} onClick={() => set.mutate()}>Save result</button>}
        {canResolve && <button type="button" className="btn primary" disabled={resolve.isPending || (r.resolution === 'Registered' && !r.assetTag.trim())} onClick={() => resolve.mutate()}>Reconcile</button>}
      </>}>
      <ErrorAlert error={set.error ?? resolve.error} />
      <dl className="kv">
        <dt>Result</dt><dd>{item.result === 'Pending' ? 'Not yet found' : <IssueTags item={item} />}</dd>
        <dt>Expected at</dt><dd>{item.expectedLocationName ?? '–'}{item.expectedDepartmentName && <div className="help">{item.expectedDepartmentName}</div>}</dd>
        <dt>Expected with</dt><dd>{item.expectedUserName ?? '–'}</dd>
        {item.result !== 'Pending' && item.result !== 'Missing' && <><dt>Found at</dt><dd>{item.foundLocationName ?? '–'}</dd><dt>Found with</dt><dd>{item.foundUserDisplayName ?? '–'}</dd><dt>Condition</dt><dd>{item.condition ? conditions.label(item.condition) : '–'}</dd></>}
        {item.scanCount > 1 && <><dt>Scanned</dt><dd>{item.scanCount} times (more than one item carries this tag)</dd></>}
        {item.notes && <><dt>Notes</dt><dd>{item.notes}</dd></>}
        {item.resolution && <><dt>Reconciled</dt><dd>{auditLabel(item.resolution)}{item.resolutionNotes && <div className="help">{item.resolutionNotes}</div>}<div className="help">{item.resolvedByName} · {localTime(item.resolvedAt)}</div></dd></>}
      </dl>
      {item.assetTag && <p><Link to={`/assets/${encodeURIComponent(item.assetTag)}`}>Open the asset</Link></p>}

      {canSet && (
        <section className="stack">
          <h3 className="panel-title">Record the result</h3>
          {item.result !== 'Unregistered' && (
            <div className="segmented" role="radiogroup" aria-label="Result">
              {['Found', 'Missing', 'Pending'].map((x) => <button key={x} type="button" role="radio" aria-checked={f.result === x} className={f.result === x ? 'on' : undefined} onClick={() => setF({ ...f, result: x })}>{x === 'Pending' ? 'Not yet found' : x}</button>)}
            </div>
          )}
          {f.result === 'Found' && (
            <>
              <div className="segmented" role="radiogroup" aria-label="Condition">
                {conditions.items.filter((x) => x.isActive || x.code === f.condition).map((x) => <button key={x.code} type="button" role="radio" aria-checked={f.condition === x.code} className={f.condition === x.code ? 'on' : undefined} onClick={() => setF({ ...f, condition: x.code })}>{x.label}</button>)}
              </div>
              <MasterSelect canAdd master="locations" label="Found at" value={f.locationCode} onChange={(v) => setF({ ...f, locationCode: v })} />
              <UserPicker label="Found with (optional)" value={f.foundUserName} onChange={(v) => setF({ ...f, foundUserName: v })} />
              {questions.map((q, i) => (
                <label key={q} className="check"><input type="checkbox" checked={f.checks[i] ?? false} onChange={(e) => setF({ ...f, checks: f.checks.map((x, j) => (j === i ? e.target.checked : x)) })} /> {q}</label>
              ))}
            </>
          )}
          <label className="field"><span className="label">Notes</span><textarea className="textarea" value={f.notes} maxLength={1000} onChange={(e) => setF({ ...f, notes: e.target.value })} /></label>
        </section>
      )}

      {canResolve && (
        <section className="stack">
          <h3 className="panel-title">Reconcile</h3>
          {options.map((o) => (
            <label key={o.code} className="check"><input type="radio" name="resolution" checked={r.resolution === o.code} onChange={() => setR({ ...r, resolution: o.code })} /> {o.label}</label>
          ))}
          {r.resolution === 'Registered' && (
            <label className="field"><span className="label">Tag of the new asset<span className="req">*</span></span><input className="input mono" value={r.assetTag} onChange={(e) => setR({ ...r, assetTag: e.target.value.toUpperCase() })} />
              <span className="help">Register it first in the <Link to="/assets">asset register</Link>, then enter its tag here.</span></label>
          )}
          <label className="field"><span className="label">Notes</span><textarea className="textarea" value={r.notes} maxLength={1000} onChange={(e) => setR({ ...r, notes: e.target.value })} /></label>
        </section>
      )}
    </Dialog>
  );
}
